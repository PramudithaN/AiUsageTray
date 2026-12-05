using System.Net.Http;
using System.Windows;
using System.Windows.Controls;
using AiUsageTray.Models;
using AiUsageTray.Services;
using AiUsageTray.Services.Providers;
using AiUsageTray.ViewModels;
using AiUsageTray.Views;
using H.NotifyIcon;

namespace AiUsageTray;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private TaskbarIcon? _trayIcon;
    private TaskbarIcon? _percentTrayIcon;
    private HttpClient? _httpClient;
    private HttpClient? _antigravityHttpClient;
    private PollingCoordinator? _coordinator;
    private FlyoutViewModel? _viewModel;
    private UsageFlyoutWindow? _flyout;
    private AppSettings _settings = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "AiUsageTray_SingleInstance_Mutex", out bool isNew);
        if (!isNew)
        {
            Shutdown();
            return;
        }

        _settings = AppSettings.Load();
        _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        _antigravityHttpClient = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            ServerCertificateCustomValidationCallback = (request, _, _, errors) =>
                request.RequestUri?.IsLoopback == true ||
                errors == System.Net.Security.SslPolicyErrors.None
        }) { Timeout = TimeSpan.FromMilliseconds(700) };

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
            Icon = TrayIconRenderer.CreateRingIcon(null, null),
            ContextMenu = BuildContextMenu()
        };
        _trayIcon.TrayLeftMouseUp += (_, _) => ToggleFlyout();
        _trayIcon.ForceCreate();

        _percentTrayIcon = new TaskbarIcon
        {
            ToolTipText = "AI Usage Monitor (loading...)",
            Icon = TrayIconRenderer.CreatePercentIcon(null),
            ContextMenu = BuildContextMenu()
        };
        _percentTrayIcon.TrayLeftMouseUp += (_, _) => ToggleFlyout();
        _percentTrayIcon.ForceCreate();

        ApplyDisplayMode();

        _coordinator = new PollingCoordinator(providers, () => _settings);
        _coordinator.UsagesUpdated += OnUsagesUpdated;
        _coordinator.Start();
    }

    private void OnUsagesUpdated(IReadOnlyList<ProviderUsage> usages)
    {
        Dispatcher.Invoke(() =>
        {
            _viewModel?.UpdateProviders(usages);

            var topProvider = usages
                .Where(u => u.UsedPercentage.HasValue && u.UsedPercentage.Value < 100)
                .OrderByDescending(u => u.UsedPercentage!.Value)
                .FirstOrDefault()
                ?? usages
                    .Where(u => u.UsedPercentage.HasValue)
                    .OrderByDescending(u => u.UsedPercentage!.Value)
                    .FirstOrDefault()
                ?? usages.FirstOrDefault(u => u.Status == ProviderStatus.Ok);

            double? maxPct = topProvider?.UsedPercentage;
            string? topId = topProvider?.Id;

            var activeUsages = usages.Where(u => u.Status != ProviderStatus.NotConfigured).ToList();
            string tooltip = activeUsages.Count > 0
                ? string.Join(Environment.NewLine, activeUsages.Select(u => $"{u.DisplayName}: {u.PercentageDisplay} ({u.UsageSummary})"))
                : "AI Usage Monitor: No AI tools detected";
            // Windows NotifyIcon tooltip max length is 127 chars
            string clippedTooltip = tooltip.Length > 127 ? tooltip[..124] + "..." : tooltip;

            if (_trayIcon is not null)
            {
                _trayIcon.Icon = TrayIconRenderer.CreateRingIcon(topId, maxPct);
                _trayIcon.ToolTipText = clippedTooltip;
            }

            if (_percentTrayIcon is not null)
            {
                _percentTrayIcon.Icon = TrayIconRenderer.CreatePercentIcon(maxPct);
                _percentTrayIcon.ToolTipText = clippedTooltip;
            }
        });
    }

    private void ApplyDisplayMode()
    {
        if (_trayIcon is not null) _trayIcon.Visibility = Visibility.Visible;
        if (_percentTrayIcon is not null)
        {
            _percentTrayIcon.Visibility = _settings.ShowTaskbarPill
                ? Visibility.Visible
                : Visibility.Collapsed;
        }
    }

    private void ToggleFlyout()
    {
        if (_flyout is null) return;
        if (_flyout.IsVisible)
        {
            _flyout.Hide();
        }
        else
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
        var win = new SettingsWindow(_settings);
        win.SettingsSaved += updated =>
        {
            _settings = updated;
            ApplyDisplayMode();
            _ = _coordinator?.RefreshNowAsync();
        };
        win.ShowDialog();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _coordinator?.Dispose();
        _percentTrayIcon?.Dispose();
        _trayIcon?.Dispose();
        TrayIconRenderer.DisposeLastHandle();
        _httpClient?.Dispose();
        _antigravityHttpClient?.Dispose();
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }
}
