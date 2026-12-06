using AiUsageTray.Models;
using AiUsageTray.Services;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace AiUsageTray.Mac.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    private readonly IStartupService _startupService;

    public event Action<AppSettings>? SettingsSaved;

    public SettingsWindow(AppSettings settings, IStartupService startupService, HttpClient _)
    {
        InitializeComponent();
        _settings = settings;
        _startupService = startupService;

        ClaudeCheck.IsChecked = settings.EnableClaude;
        CopilotCheck.IsChecked = settings.EnableCopilot;
        CursorCheck.IsChecked = settings.EnableCursor;
        CodexCheck.IsChecked = settings.EnableCodex;
        GeminiCheck.IsChecked = settings.EnableGemini;

        BrowserCookiesCheck.IsChecked = settings.UseBrowserCookies;
        ToastAlertsCheck.IsChecked = settings.EnableToastAlerts;
        RemainingCheck.IsChecked = settings.ShowRemainingPercentage;
        StartupCheck.IsChecked = startupService.IsEnabled();

        PollIntervalBox.Value = settings.PollIntervalMinutes;
        WarningThresholdBox.Value = settings.WarningThresholdPercent;
        CriticalThresholdBox.Value = settings.CriticalThresholdPercent;

        GitHubPatBox.Text = settings.GitHubPat ?? string.Empty;
        GeminiKeyBox.Text = settings.GeminiApiKey ?? string.Empty;
        CursorTokenBox.Text = settings.CursorSessionToken ?? string.Empty;
        ClaudeSessionBox.Text = settings.ClaudeSessionKey ?? string.Empty;
        ChatGptSessionBox.Text = settings.ChatGptSessionToken ?? string.Empty;
    }

    private void Cancel_Click(object? sender, RoutedEventArgs e) => Close();

    private void Save_Click(object? sender, RoutedEventArgs e)
    {
        _settings.EnableClaude = ClaudeCheck.IsChecked ?? true;
        _settings.EnableCopilot = CopilotCheck.IsChecked ?? true;
        _settings.EnableCursor = CursorCheck.IsChecked ?? true;
        _settings.EnableCodex = CodexCheck.IsChecked ?? true;
        _settings.EnableGemini = GeminiCheck.IsChecked ?? true;

        _settings.UseBrowserCookies = BrowserCookiesCheck.IsChecked ?? true;
        _settings.EnableToastAlerts = ToastAlertsCheck.IsChecked ?? true;
        _settings.ShowRemainingPercentage = RemainingCheck.IsChecked ?? false;

        bool startup = StartupCheck.IsChecked ?? false;
        _settings.RunAtStartup = startup;
        _startupService.SetEnabled(startup);

        _settings.PollIntervalMinutes = (int)(PollIntervalBox.Value ?? 5);
        _settings.WarningThresholdPercent = (int)(WarningThresholdBox.Value ?? 80);
        _settings.CriticalThresholdPercent = (int)(CriticalThresholdBox.Value ?? 95);

        _settings.GitHubPat = NullIfBlank(GitHubPatBox.Text);
        _settings.GeminiApiKey = NullIfBlank(GeminiKeyBox.Text);
        _settings.CursorSessionToken = NullIfBlank(CursorTokenBox.Text);
        _settings.ClaudeSessionKey = NullIfBlank(ClaudeSessionBox.Text);
        _settings.ChatGptSessionToken = NullIfBlank(ChatGptSessionBox.Text);

        _settings.Save();
        SettingsSaved?.Invoke(_settings);
        Close();
    }

    private static string? NullIfBlank(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
