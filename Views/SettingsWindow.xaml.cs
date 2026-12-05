using System.Windows;
using System.Windows.Input;
using AiUsageTray.Models;
using AiUsageTray.Services;

namespace AiUsageTray.Views;

public partial class SettingsWindow : Window
{
    private readonly AppSettings _settings;
    public event Action<AppSettings>? SettingsSaved;

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        _settings = settings;

        RunAtStartupCheck.IsChecked = StartupService.IsEnabled();
        ShowPillCheck.IsChecked = settings.ShowTaskbarPill;
        ShowRemainingCheck.IsChecked = settings.ShowRemainingPercentage;
        UseBrowserCookiesCheck.IsChecked = settings.UseBrowserCookies;
        EnableToastsCheck.IsChecked = settings.EnableToastAlerts;

        ClaudeCheck.IsChecked = settings.EnableClaude;
        CopilotCheck.IsChecked = settings.EnableCopilot;
        CursorCheck.IsChecked = settings.EnableCursor;
        CodexCheck.IsChecked = settings.EnableCodex;
        GeminiCheck.IsChecked = settings.EnableGemini;

        GitHubPatBox.Password = settings.GitHubPat ?? string.Empty;
        GeminiKeyBox.Password = settings.GeminiApiKey ?? string.Empty;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        bool startup = RunAtStartupCheck.IsChecked == true;
        _settings.RunAtStartup = startup;
        StartupService.SetEnabled(startup);

        _settings.ShowTaskbarPill = ShowPillCheck.IsChecked == true;
        _settings.ShowRemainingPercentage = ShowRemainingCheck.IsChecked == true;
        _settings.UseBrowserCookies = UseBrowserCookiesCheck.IsChecked == true;
        _settings.EnableToastAlerts = EnableToastsCheck.IsChecked == true;

        _settings.EnableClaude = ClaudeCheck.IsChecked == true;
        _settings.EnableCopilot = CopilotCheck.IsChecked == true;
        _settings.EnableCursor = CursorCheck.IsChecked == true;
        _settings.EnableCodex = CodexCheck.IsChecked == true;
        _settings.EnableGemini = GeminiCheck.IsChecked == true;

        _settings.GitHubPat = string.IsNullOrWhiteSpace(GitHubPatBox.Password) ? null : GitHubPatBox.Password.Trim();
        _settings.GeminiApiKey = string.IsNullOrWhiteSpace(GeminiKeyBox.Password) ? null : GeminiKeyBox.Password.Trim();

        _settings.Save();
        SettingsSaved?.Invoke(_settings);
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }
}
