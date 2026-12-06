using System.IO;
using AiUsageTray.Models;
using AiUsageTray.Services.Providers;

namespace AiUsageTray.Services;

public sealed class PollingCoordinator : IDisposable
{
    private readonly IReadOnlyList<IUsageProvider> _providers;
    private readonly Func<AppSettings> _getSettings;
    private readonly INotificationService _notifications;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly HashSet<string> _watcherPaths = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _watcherLock = new();
    private readonly HashSet<string> _sentAlerts = [];
    private readonly Dictionary<string, ProviderUsage> _lastGood = [];
    private readonly Dictionary<string, HashSet<string>> _providerResultIds = [];
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private CancellationTokenSource? _cts;
    private DateTime _lastWatcherTrigger = DateTime.MinValue;
    private int _consecutiveFailedPolls;

    public event Action<IReadOnlyList<ProviderUsage>>? UsagesUpdated;
    public event Action<bool>? RefreshStateChanged;

    public PollingCoordinator(
        IReadOnlyList<IUsageProvider> providers,
        Func<AppSettings> getSettings,
        INotificationService? notifications = null)
    {
        _providers = providers;
        _getSettings = getSettings;
        _notifications = notifications ?? NullNotificationService.Instance;
        SetupLocalLogWatchers();
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _ = RunLoopAsync(_cts.Token);
    }

    public async Task RefreshNowAsync(CancellationToken ct = default)
    {
        if (!await _refreshLock.WaitAsync(0, ct)) return;
        RefreshStateChanged?.Invoke(true);
        try
        {
            var settings = _getSettings();
            var current = _lastGood.ToDictionary(pair => pair.Key, pair => pair.Value);
            var pending = _providers.Select(provider => (Provider: provider, Task: SafeFetchAsync(provider, settings, ct))).ToList();
            while (pending.Count > 0)
            {
                var completed = await Task.WhenAny(pending.Select(item => item.Task));
                var item = pending.First(entry => entry.Task == completed);
                pending.Remove(item);
                var fetched = await completed;
                bool failed = fetched.Any(u => u.Status == ProviderStatus.Error);

                if (failed && _providerResultIds.TryGetValue(item.Provider.Id, out var previousIds))
                {
                    string message = fetched.First(u => u.Status == ProviderStatus.Error).ErrorMessage ?? "Provider refresh failed.";
                    foreach (string id in previousIds)
                        if (_lastGood.TryGetValue(id, out var previous))
                            current[id] = WithRefreshError(previous, message);
                }
                else
                {
                    var newIds = fetched.Select(u => u.Id).ToHashSet(StringComparer.Ordinal);
                    if (_providerResultIds.TryGetValue(item.Provider.Id, out var oldIds))
                        foreach (string id in oldIds.Where(id => !newIds.Contains(id))) current.Remove(id);
                    _providerResultIds[item.Provider.Id] = newIds;

                    foreach (var usage in fetched)
                    {
                        var displayed = usage.Status == ProviderStatus.Error && _lastGood.TryGetValue(usage.Id, out var previous)
                            ? WithRefreshError(previous, usage.ErrorMessage ?? usage.UsageSummary)
                            : usage;
                        current[usage.Id] = displayed;
                        if (displayed.Status is ProviderStatus.Ok or ProviderStatus.Warning or ProviderStatus.Critical)
                            _lastGood[displayed.Id] = displayed;
                    }
                }

                UsagesUpdated?.Invoke(current.Values.ToArray());
            }

            var results = current.Values.ToArray();

            if (results.Any(u => u.Status is ProviderStatus.Ok or ProviderStatus.Warning or ProviderStatus.Critical))
                _consecutiveFailedPolls = 0;
            else if (results.Any(u => u.Status == ProviderStatus.Error))
                _consecutiveFailedPolls = Math.Min(_consecutiveFailedPolls + 1, 6);

            if (settings.EnableToastAlerts)
            {
                CheckAndSendAlerts(results, settings);
            }

            UsagesUpdated?.Invoke(results);
        }
        finally
        {
            _refreshLock.Release();
            RefreshStateChanged?.Invoke(false);
        }
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        await RefreshNowAsync(ct);

        while (!ct.IsCancellationRequested)
        {
            int baseMinutes = Math.Clamp(_getSettings().PollIntervalMinutes, 1, 60);
            int minutes = _consecutiveFailedPolls == 0
                ? baseMinutes
                : Math.Min(60, baseMinutes * (1 << Math.Min(_consecutiveFailedPolls, 5)));
            try
            {
                await Task.Delay(TimeSpan.FromMinutes(minutes), ct);
                await RefreshNowAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task<IReadOnlyList<ProviderUsage>> SafeFetchAsync(IUsageProvider provider, AppSettings settings, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        try
        {
            return await provider.FetchManyAsync(settings, timeout.Token);
        }
        catch (Exception ex)
        {
            return [new ProviderUsage
            {
                Id = provider.Id,
                DisplayName = provider.DisplayName,
                UsageSummary = "Unexpected error",
                Status = ProviderStatus.Error,
                ErrorMessage = ex.Message
            }];
        }
    }

    private static ProviderUsage WithRefreshError(ProviderUsage previous, string message) => new()
    {
        Id = previous.Id, DisplayName = previous.DisplayName, PlanName = previous.PlanName,
        UsedPercentage = previous.UsedPercentage, Buckets = previous.Buckets,
        UsageSummary = previous.UsageSummary, Source = previous.Source,
        ResetsAt = previous.ResetsAt, UpdatedAt = previous.UpdatedAt,
        Status = ProviderStatus.Error, SetupHint = previous.SetupHint,
        ErrorMessage = $"Refresh failed; showing last result. {message}"
    };

    private void SetupLocalLogWatchers()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] directoryRoots =
        [
            home,
            Path.Combine(home, ".claude"),
            Path.Combine(home, ".codex"),
            Path.Combine(home, ".gemini"),
            Path.Combine(home, ".gemini", "antigravity")
        ];
        foreach (var dir in directoryRoots)
        {
            if (!Directory.Exists(dir)) continue;
            AddWatcher(dir, "|dirs", SetupLocalLogWatchers, true);
        }

        string[] dirs =
        [
            Path.Combine(home, ".claude", "projects"),
            Path.Combine(home, ".codex", "sessions")
        ];

        foreach (var dir in dirs)
        {
            AddWatcher(dir, "|jsonl", OnLocalLogChanged, false, "*.jsonl", true);
        }

        string agyDaemonDir = Path.Combine(home, ".gemini", "antigravity", "daemon");
        AddWatcher(agyDaemonDir, "|daemon", OnAntigravityDaemonChanged, false, "*.json");
    }

    private void AddWatcher(string dir, string keySuffix, Action onChange, bool directoryChanges,
        string filter = "*", bool includeSubdirectories = false)
    {
        if (!Directory.Exists(dir)) return;
        string key = dir + keySuffix;
        lock (_watcherLock)
        {
            if (!_watcherPaths.Add(key)) return;
            try
            {
                var watcher = new FileSystemWatcher(dir, filter)
                {
                    IncludeSubdirectories = includeSubdirectories,
                    NotifyFilter = directoryChanges
                        ? NotifyFilters.DirectoryName
                        : NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName
                };
                if (directoryChanges)
                {
                    watcher.Created += (_, e) => { if (Directory.Exists(e.FullPath)) onChange(); };
                    watcher.Renamed += (_, e) => { if (Directory.Exists(e.FullPath)) onChange(); };
                }
                else
                {
                    watcher.Created += (_, _) => onChange();
                    watcher.Changed += (_, _) => onChange();
                }
                watcher.EnableRaisingEvents = true;
                _watchers.Add(watcher);
            }
            catch
            {
                _watcherPaths.Remove(key);
            }
        }
    }

    private void OnAntigravityDaemonChanged()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastWatcherTrigger).TotalSeconds < 5) return;
        _lastWatcherTrigger = now;
        _ = Task.Run(async () =>
        {
            await Task.Delay(3500);
            await RefreshNowAsync();
        });
    }

    private void OnLocalLogChanged()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastWatcherTrigger).TotalSeconds < 3) return;
        _lastWatcherTrigger = now;
        _ = Task.Run(() => RefreshNowAsync());
    }

    private void CheckAndSendAlerts(IEnumerable<ProviderUsage> usages, AppSettings settings)
    {
        foreach (var usage in usages)
        {
            if (usage.UsedPercentage is null || usage.ErrorMessage is not null) continue;
            double pct = usage.UsedPercentage.Value;

            if (pct < settings.WarningThresholdPercent)
            {
                _sentAlerts.RemoveWhere(key => key.StartsWith($"{usage.Id}:", StringComparison.Ordinal));
                continue;
            }

            int? level = pct >= settings.CriticalThresholdPercent ? settings.CriticalThresholdPercent
                : pct >= settings.WarningThresholdPercent ? settings.WarningThresholdPercent
                : null;

            if (level is null) continue;

            string key = $"{usage.Id}:{level}:{usage.ResetsAt?.UtcDateTime:yyyyMMddHH}";
            if (!_sentAlerts.Add(key)) continue;

            try
            {
                _notifications.ShowAlert(
                    $"{usage.DisplayName} at {pct:0}% quota",
                    $"{usage.UsageSummary} ({usage.ResetDisplay})");
            }
            catch
            {
                // Ignore toast failures on systems with notifications disabled
            }
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        foreach (var w in _watchers) w.Dispose();
        _refreshLock.Dispose();
    }
}
