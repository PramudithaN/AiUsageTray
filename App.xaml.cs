using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using AiUsageTray.Models;
using AiUsageTray.Services;
using AiUsageTray.Services.Providers;
using AiUsageTray.ViewModels;
using AiUsageTray.Views;
using H.NotifyIcon;
using Microsoft.Toolkit.Uwp.Notifications;

namespace AiUsageTray;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private TaskbarIcon? _trayIcon;
    private HttpClient? _httpClient;
    private HttpClient? _antigravityHttpClient;
    private PollingCoordinator? _coordinator;
    private FlyoutViewModel? _viewModel;
    private UsageFlyoutWindow? _flyout;
    private SettingsWindow? _settingsWindow;
    private IReadOnlyList<ProviderUsage> _lastUsages = [];
    private string? _lastTopId;
    private double? _lastMaxPct;
    private AppSettings _settings = new();
    private UpdateInfo? _pendingUpdate;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "AiUsageTray_SingleInstance_Mutex", out bool isNew);
        if (!isNew)
        {
            Shutdown();
            return;
        }

        AppSettings.DefaultSecretStore = new WindowsSecretStore();
        _settings = AppSettings.Load();
        if (_settings.RunAtStartup)
        {
            StartupService.EnsureUnpackagedPathSynced();
        }
        Wpf.Ui.Appearance.ApplicationThemeManager.ApplySystemTheme();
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
        _flyout = new UsageFlyoutWindow(_viewModel);
        _flyout.RefreshRequested += () => _ = _coordinator?.RefreshNowAsync();
        _flyout.SettingsRequested += OpenSettings;

        _trayIcon = new TaskbarIcon
        {
            ToolTipText = "AI Usage Monitor (loading...)",
            Icon = RenderTrayIcon(null, null),
            ContextMenu = BuildContextMenu(),
            NoLeftClickDelay = true
        };
        _trayIcon.TrayLeftMouseUp += (_, _) => ToggleFlyout();
        _trayIcon.ForceCreate();

        _coordinator = new PollingCoordinator(providers, () => _settings, new WindowsNotificationService());
        _coordinator.RefreshStateChanged += refreshing => Dispatcher.Invoke(() =>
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
    }

    private async Task CheckForUpdatesInBackgroundAsync()
    {
        if (UpdateService.IsPackagedApp) return;

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(5));
            if (_httpClient is null) return;

            var result = await UpdateService.CheckForUpdateAsync(_httpClient);
            if (result.AvailableUpdate is not { } update) return;

            _pendingUpdate = update;
            try
            {
                new ToastContentBuilder()
                    .AddText($"AI Usage Tray {update.Tag} is available")
                    .AddText("Open Settings → About to download and install the update.")
                    .Show();
            }
            catch
            {
                // Ignore toast failures on systems with notifications disabled
            }
        }
        catch
        {
            // Background update check is best-effort
        }
    }

    private void OnUsagesUpdated(IReadOnlyList<ProviderUsage> usages)
    {
        Dispatcher.Invoke(() =>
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
            // Windows NotifyIcon tooltip max length is 127 chars
            string clippedTooltip = tooltip.Length > 127 ? tooltip[..124] + "..." : tooltip;

            if (_trayIcon is not null)
            {
                _trayIcon.Icon = RenderTrayIcon(_lastTopId, _lastMaxPct);
                _trayIcon.ToolTipText = clippedTooltip;
            }
        });
    }

    private System.Drawing.Icon RenderTrayIcon(string? topId, double? maxPct)
    {
        double? displayPct = maxPct.HasValue && _settings.ShowRemainingPercentage
            ? Math.Clamp(100.0 - maxPct.Value, 0, 100)
            : maxPct;

        return _settings.ShowTaskbarPill
            ? TrayIconRenderer.CreateLogoWithBarIcon(topId, displayPct, maxPct)
            : TrayIconRenderer.CreateRingIcon(topId, displayPct, maxPct);
    }

    private void ApplyDisplayMode()
    {
        _viewModel?.UpdateProviders(_lastUsages, _settings.ShowRemainingPercentage);
        if (_trayIcon is not null)
        {
            _trayIcon.Icon = RenderTrayIcon(_lastTopId, _lastMaxPct);
        }
    }

    private void ToggleFlyout()
    {
        if (_flyout is null) return;
        if (_flyout.IsVisible)
        {
            _flyout.Hide();
        }
        else if (!_flyout.WasRecentlyDeactivated)
        {
            _flyout.ShowNearTray();
        }
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();

        var refreshItem = new MenuItem { Header = "Refresh Now" };
        refreshItem.Click += (_, _) => _ = _coordinator?.RefreshNowAsync();

        var settingsItem = new MenuItem { Header = "Settings..." };
        settingsItem.Click += (_, _) => OpenSettings();

        var exitItem = new MenuItem { Header = "Exit" };
        exitItem.Click += (_, _) => Shutdown();

        menu.Items.Add(refreshItem);
        menu.Items.Add(settingsItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);
        return menu;
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null && _settingsWindow.IsLoaded)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }
            _settingsWindow.Activate();
            _settingsWindow.Focus();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, _pendingUpdate);
        _settingsWindow.SettingsSaved += updated =>
        {
            _settings = updated;
            ApplyDisplayMode();
            _ = _coordinator?.RefreshNowAsync();
        };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _coordinator?.Dispose();
        _trayIcon?.Dispose();
        TrayIconRenderer.DisposeLastHandle();
        _httpClient?.Dispose();
        _antigravityHttpClient?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
