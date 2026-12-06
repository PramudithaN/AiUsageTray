using AiUsageTray.Mac.Services;
using AiUsageTray.Mac.Views;
using AiUsageTray.Models;
using AiUsageTray.Services;
using AiUsageTray.Services.Providers;
using AiUsageTray.ViewModels;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;

namespace AiUsageTray.Mac;

public sealed class App : Application
{
    private Mutex? _singleInstanceMutex;
    private TrayIcon? _trayIcon;
    private HttpClient? _httpClient;
    private HttpClient? _antigravityHttpClient;
    private PollingCoordinator? _coordinator;
    private FlyoutViewModel? _viewModel;
    private UsageFlyoutWindow? _flyout;
    private SettingsWindow? _settingsWindow;
    private AppSettings _settings = new();
    private readonly IStartupService _startupService = new MacStartupService();

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            _singleInstanceMutex = new Mutex(true, "AiUsageTray_SingleInstance_Mutex", out bool isNew);
            if (!isNew)
            {
                desktop.Shutdown();
                return;
            }

            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            AppSettings.DefaultSecretStore = new MacSecretStore();
            _settings = AppSettings.Load();

            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            _antigravityHttpClient = new HttpClient(new HttpClientHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false
            }) { Timeout = TimeSpan.FromSeconds(8) };

            var cookieReader = new MacBrowserCookieReader();
            var providers = new IUsageProvider[]
            {
                new ClaudeUsageProvider(_httpClient, cookieReader),
                new CopilotUsageProvider(_httpClient),
                new CursorUsageProvider(_httpClient, cookieReader),
                new CodexUsageProvider(_httpClient, cookieReader),
                new GeminiUsageProvider(_httpClient, _antigravityHttpClient)
            };

            _viewModel = new FlyoutViewModel();
            _flyout = new UsageFlyoutWindow(_viewModel);
            _flyout.RefreshRequested += () => _ = _coordinator?.RefreshNowAsync();
            _flyout.SettingsRequested += OpenSettings;

            _trayIcon = new TrayIcon
            {
                ToolTipText = "AI Usage Tray (loading...)",
                Icon = MacTrayIconRenderer.RenderIcon(null, null),
                Menu = BuildMenu(),
                IsVisible = true
            };
            _trayIcon.Clicked += (_, _) => ToggleFlyout();

            _coordinator = new PollingCoordinator(providers, () => _settings, new MacNotificationService());
            _coordinator.RefreshStateChanged += refreshing => Dispatcher.UIThread.Post(() =>
            {
                if (_viewModel is null) return;
                _viewModel.IsRefreshing = refreshing;
                if (refreshing) _viewModel.LastUpdatedText = "Refreshing...";
            });
            _coordinator.UsagesUpdated += OnUsagesUpdated;
            _coordinator.Start();

            desktop.Exit += (_, _) => DisposeResources();
        }

        base.OnFrameworkInitializationCompleted();
    }

    private NativeMenu BuildMenu()
    {
        var menu = new NativeMenu();

        var openItem = new NativeMenuItem("Show Usage");
        openItem.Click += (_, _) => ToggleFlyout();
        menu.Items.Add(openItem);

        var refreshItem = new NativeMenuItem("Refresh Now");
        refreshItem.Click += (_, _) => _ = _coordinator?.RefreshNowAsync();
        menu.Items.Add(refreshItem);

        var settingsItem = new NativeMenuItem("Settings...");
        settingsItem.Click += (_, _) => OpenSettings();
        menu.Items.Add(settingsItem);

        menu.Items.Add(new NativeMenuItemSeparator());

        var quitItem = new NativeMenuItem("Quit AI Usage Tray");
        quitItem.Click += (_, _) =>
        {
            if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.Shutdown();
            }
        };
        menu.Items.Add(quitItem);

        return menu;
    }

    private void OnUsagesUpdated(IReadOnlyList<ProviderUsage> usages)
    {
        Dispatcher.UIThread.Post(() =>
        {
            _viewModel?.UpdateProviders(usages, _settings.ShowRemainingPercentage);

            var top = usages
                .Where(u => u.Status != ProviderStatus.NotConfigured && u.UsedPercentage.HasValue)
                .OrderByDescending(u => u.UsedPercentage)
                .FirstOrDefault();

            if (_trayIcon is not null)
            {
                _trayIcon.Icon = MacTrayIconRenderer.RenderIcon(top?.UsedPercentage, top?.Status);
                _trayIcon.ToolTipText = top is not null
                    ? $"AI Usage Tray — {top.DisplayName}: {top.UsedPercentage:0}% used"
                    : "AI Usage Tray — Ready";
            }
        });
    }

    private void ToggleFlyout()
    {
        if (_flyout is null) return;
        if (_flyout.IsVisible)
        {
            _flyout.Hide();
            return;
        }

        _flyout.Show();
        _flyout.Activate();
    }

    private void OpenSettings()
    {
        if (_settingsWindow is { IsVisible: true })
        {
            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow(_settings, _startupService, _httpClient!);
        _settingsWindow.SettingsSaved += updated =>
        {
            _settings = updated;
            _ = _coordinator?.RefreshNowAsync();
        };
        _settingsWindow.Show();
        _settingsWindow.Activate();
    }

    private void DisposeResources()
    {
        _coordinator?.Dispose();
        _trayIcon?.Dispose();
        _httpClient?.Dispose();
        _antigravityHttpClient?.Dispose();
        _singleInstanceMutex?.Dispose();
    }
}
