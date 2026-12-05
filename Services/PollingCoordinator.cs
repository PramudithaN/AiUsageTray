using System.IO;
using AiUsageTray.Models;
using AiUsageTray.Services.Providers;
using Microsoft.Toolkit.Uwp.Notifications;

namespace AiUsageTray.Services;

public sealed class PollingCoordinator : IDisposable
{
    private readonly IReadOnlyList<IUsageProvider> _providers;
    private readonly Func<AppSettings> _getSettings;
    private readonly List<FileSystemWatcher> _watchers = [];
    private readonly HashSet<string> _sentAlerts = [];
    private readonly SemaphoreSlim _refreshLock = new(1, 1);

    private CancellationTokenSource? _cts;
    private DateTime _lastWatcherTrigger = DateTime.MinValue;

    public event Action<IReadOnlyList<ProviderUsage>>? UsagesUpdated;
    public event Action<bool>? RefreshStateChanged;

    public PollingCoordinator(IReadOnlyList<IUsageProvider> providers, Func<AppSettings> getSettings)
    {
        _providers = providers;
        _getSettings = getSettings;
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
            var tasks = _providers.Select(p => SafeFetchAsync(p, settings, ct));
            var results = (await Task.WhenAll(tasks)).SelectMany(usages => usages).ToArray();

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
            int minutes = Math.Clamp(_getSettings().PollIntervalMinutes, 1, 60);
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

    private static async Task<IReadOnlyList<ProviderUsage>> SafeFetchAsync(IUsageProvider provider, AppSettings settings, CancellationToken ct)
    {
        try
        {
            return await provider.FetchManyAsync(settings, ct);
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

    private void SetupLocalLogWatchers()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string[] dirs =
        [
            Path.Combine(home, ".claude", "projects"),
            Path.Combine(home, ".codex", "sessions")
        ];

        foreach (var dir in dirs)
        {
            if (!Directory.Exists(dir)) continue;
            var watcher = new FileSystemWatcher(dir, "*.jsonl")
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size
            };
            watcher.Changed += (_, _) => OnLocalLogChanged();
            watcher.EnableRaisingEvents = true;
            _watchers.Add(watcher);
        }

        string agyDaemonDir = Path.Combine(home, ".gemini", "antigravity", "daemon");
        if (Directory.Exists(agyDaemonDir))
        {
            var agyWatcher = new FileSystemWatcher(agyDaemonDir, "*.json")
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime
            };
            agyWatcher.Created += (_, _) => OnAntigravityDaemonChanged();
            agyWatcher.Changed += (_, _) => OnAntigravityDaemonChanged();
            agyWatcher.EnableRaisingEvents = true;
            _watchers.Add(agyWatcher);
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
            if (usage.UsedPercentage is null) continue;
            double pct = usage.UsedPercentage.Value;

            int? level = pct >= settings.CriticalThresholdPercent ? settings.CriticalThresholdPercent
                : pct >= settings.WarningThresholdPercent ? settings.WarningThresholdPercent
                : null;

            if (level is null) continue;

            string key = $"{usage.Id}:{level}:{usage.ResetsAt?.UtcDateTime:yyyyMMddHH}";
            if (!_sentAlerts.Add(key)) continue;

            try
            {
                new ToastContentBuilder()
                    .AddText($"{usage.DisplayName} at {pct:0}% quota")
                    .AddText($"{usage.UsageSummary} ({usage.ResetDisplay})")
                    .Show();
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
