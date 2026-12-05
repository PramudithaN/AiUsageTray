using System.Windows;
using System.Windows.Controls;
using AiUsageTray.Models;
using AiUsageTray.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace AiUsageTray.Views;

public partial class SettingsWindow : FluentWindow
{
    private readonly AppSettings _settings;
    public event Action<AppSettings>? SettingsSaved;

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        ApplicationThemeManager.ApplySystemTheme();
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

    private void NavList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GeneralPage is null || NavList.SelectedItem is not ListBoxItem item) return;

        string? tag = item.Tag?.ToString();
        GeneralPage.Visibility = tag == "General" ? Visibility.Visible : Visibility.Collapsed;
        ProvidersPage.Visibility = tag == "Providers" ? Visibility.Visible : Visibility.Collapsed;
        KeysPage.Visibility = tag == "Keys" ? Visibility.Visible : Visibility.Collapsed;
        AboutPage.Visibility = tag == "About" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SaveCurrentSettings()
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
    }

    private void Ok_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentSettings();
        Close();
    }

    private void Apply_Click(object sender, RoutedEventArgs e)
    {
        SaveCurrentSettings();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
