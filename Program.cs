using System.Drawing;
using System.Net.Http;
using AiUsageTray.Models;
using AiUsageTray.Services;
using AiUsageTray.Services.Providers;
using AiUsageTray.ViewModels;
using AiUsageTray.Views;

namespace AiUsageTray;

internal static class Program
{
    private static Mutex? _singleInstanceMutex;
    private static Win32TrayHost? _trayHost;
    private static HttpClient? _httpClient;
    private static HttpClient? _antigravityHttpClient;
    private static PollingCoordinator? _coordinator;
    private static FlyoutViewModel? _viewModel;
    private static NativeFlyoutWindow? _flyout;
    private static NativeSettingsWindow? _settingsWindow;
    private static IReadOnlyList<ProviderUsage> _lastUsages = [];
    private static string? _lastTopId;
    private static double? _lastMaxPct;
    private static AppSettings _settings = new();
    private static UpdateInfo? _pendingUpdate;

    [STAThread]
    private static void Main()
    {
        _singleInstanceMutex = new Mutex(true, "AiUsageTray_SingleInstance_Mutex", out bool isNew);
        if (!isNew)
        {
            return;
        }

        try
        {
            AppSettings.DefaultSecretStore = new WindowsSecretStore();
            _settings = AppSettings.Load();

            if (!UpdateService.IsPackagedApp && _settings.RunAtStartup)
            {
                StartupService.EnsureUnpackagedPathSynced();
            }

            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            _antigravityHttpClient = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false
            }) { Timeout = TimeSpan.FromSeconds(8) };

            var providers = new IUsageProvider[]
            {
                new ClaudeUsageProvider(_httpClient),
                new CopilotUsageProvider(_httpClient),
                new CursorUsageProvider(_httpClient),
                new CodexUsageProvider(_httpClient),
                new GeminiUsageProvider(_httpClient, _antigravityHttpClient)
            };

            _viewModel = new FlyoutViewModel();
            _trayHost = new Win32TrayHost(RenderTrayIcon(null, null), "AI Usage Monitor (loading...)");
            _trayHost.LeftClicked += ToggleFlyout;
            _trayHost.RefreshRequested += () => _ = _coordinator?.RefreshNowAsync();
            _trayHost.SettingsRequested += OpenSettings;
            _trayHost.ExitRequested += () => _trayHost.Quit();

            _coordinator = new PollingCoordinator(providers, () => _settings, new WindowsNotificationService());
            _coordinator.RefreshStateChanged += refreshing => _trayHost?.BeginInvoke(() =>
            {
                if (_viewModel is null) return;
                _viewModel.IsRefreshing = refreshing;
                if (refreshing)
                {
                    _viewModel.LastUpdatedText = "Refreshing...";
                }
            });
            _coordinator.UsagesUpdated += OnUsagesUpdated;
            _coordinator.Start();

            _ = CheckForUpdatesInBackgroundAsync();

            _trayHost.RunMessageLoop();
        }
        finally
        {
            _flyout?.Dispose();
            _coordinator?.Dispose();
            _trayHost?.Dispose();
            TrayIconRenderer.DisposeLastHandle();
            _httpClient?.Dispose();
            _antigravityHttpClient?.Dispose();
            _singleInstanceMutex?.Dispose();
        }
    }

    private static async Task CheckForUpdatesInBackgroundAsync()
    {
        if (UpdateService.IsPackagedApp) return;

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            if (_httpClient is null) return;

            var result = await UpdateService.CheckForUpdateAsync(_httpClient);
            if (result.AvailableUpdate is not { } update) return;

            _pendingUpdate = update;
            WindowsNotificationService.ShowToast(
                $"AI Usage Tray {update.Tag} is available",
                "Open Settings → About to download and install the update.");
        }
        catch
        {
            // Background update check is best-effort
        }
    }

    private static void OnUsagesUpdated(IReadOnlyList<ProviderUsage> usages)
    {
        _trayHost?.BeginInvoke(() =>
        {
            _lastUsages = usages;
            _viewModel?.UpdateProviders(usages, _settings.ShowRemainingPercentage);

            var topProvider = usages
                .Where(u => u.UsedPercentage.HasValue && u.UsedPercentage.Value < 100)
                .OrderByDescending(u => u.UsedPercentage!.Value)
                .FirstOrDefault()
                ?? usages
                    .Where(u => u.UsedPercentage.HasValue)
                    .OrderByDescending(u => u.UsedPercentage!.Value)
                    .FirstOrDefault()
                ?? usages.FirstOrDefault(u => u.Status == ProviderStatus.Ok);

            _lastMaxPct = topProvider?.UsedPercentage;
            _lastTopId = topProvider?.Id;

            var activeUsages = usages.Where(u => u.Status != ProviderStatus.NotConfigured).ToList();
            string tooltip = activeUsages.Count > 0
                ? string.Join(Environment.NewLine, activeUsages.Select(u => $"{u.DisplayName}: {u.PercentageDisplay} ({u.SummaryDisplay})"))
                : "AI Usage Monitor: No AI tools detected";
            string clippedTooltip = tooltip.Length > 127 ? tooltip[..124] + "..." : tooltip;

            _trayHost?.UpdateTray(RenderTrayIcon(_lastTopId, _lastMaxPct), clippedTooltip);
        });
    }

    private static Icon RenderTrayIcon(string? topId, double? maxPct)
    {
        double? displayPct = maxPct.HasValue && _settings.ShowRemainingPercentage
            ? Math.Clamp(100.0 - maxPct.Value, 0, 100)
            : maxPct;

        return _settings.ShowTaskbarPill
            ? TrayIconRenderer.CreateLogoWithBarIcon(topId, displayPct, maxPct)
            : TrayIconRenderer.CreateRingIcon(topId, displayPct, maxPct);
    }

    private static void ApplyDisplayMode()
    {
        _viewModel?.UpdateProviders(_lastUsages, _settings.ShowRemainingPercentage);
        _trayHost?.UpdateTray(RenderTrayIcon(_lastTopId, _lastMaxPct),
            _lastUsages.Count > 0
                ? string.Join(Environment.NewLine, _lastUsages.Where(u => u.Status != ProviderStatus.NotConfigured)
                    .Select(u => $"{u.DisplayName}: {u.PercentageDisplay} ({u.SummaryDisplay})"))
                : "AI Usage Monitor: No AI tools detected");
    }

    private static NativeFlyoutWindow? GetOrCreateFlyout()
    {
        if (_flyout is not null) return _flyout;
        if (_viewModel is null) return null;

        _flyout = new NativeFlyoutWindow(_viewModel);
        _flyout.RefreshRequested += () => _ = _coordinator?.RefreshNowAsync();
        _flyout.SettingsRequested += OpenSettings;
        return _flyout;
    }

    private static void ToggleFlyout()
    {
        var flyout = GetOrCreateFlyout();
        if (flyout is null) return;
        if (flyout.IsVisible)
        {
            flyout.Hide();
        }
        else if (!flyout.WasRecentlyDeactivated)
        {
            flyout.ShowNearTray();
        }
    }

    private static void OpenSettings()
    {
        if (_trayHost is null) return;

        if (_settingsWindow is { IsOpen: true })
        {
            _settingsWindow.Show();
            return;
        }

        _settingsWindow = new NativeSettingsWindow(_settings, _trayHost, _pendingUpdate);
        _settingsWindow.SettingsSaved += updated =>
        {
            _settings = updated;
            ApplyDisplayMode();
            _ = _coordinator?.RefreshNowAsync();
        };
        _settingsWindow.Closed += () => _settingsWindow = null;
        _settingsWindow.Show();
    }
}
