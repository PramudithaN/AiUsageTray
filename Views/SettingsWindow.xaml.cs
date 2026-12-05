using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using AiUsageTray.Models;
using AiUsageTray.Services;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace AiUsageTray.Views;

public partial class SettingsWindow : FluentWindow
{
    private const string RepoUrl = "https://github.com/PramudithaN/AiUsageTray";
    private const string SponsorUrl = "https://github.com/sponsors/PramudithaN";
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/PramudithaN/AiUsageTray/releases/latest";

    private readonly AppSettings _settings;
    public event Action<AppSettings>? SettingsSaved;

    public SettingsWindow(AppSettings settings)
    {
        InitializeComponent();
        ApplicationThemeManager.ApplySystemTheme();
        _settings = settings;

        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = ver is not null ? $"Release v{ver.Major}.{ver.Minor}.{ver.Build}" : "Release v1.0.0";

        BarStyleRadio.IsChecked = settings.ShowTaskbarPill;
        RingStyleRadio.IsChecked = !settings.ShowTaskbarPill;
        ShowRemainingCheck.IsChecked = settings.ShowRemainingPercentage;
        RunAtStartupCheck.IsChecked = StartupService.IsEnabled();
        EnableToastsCheck.IsChecked = settings.EnableToastAlerts;
        UseBrowserCookiesCheck.IsChecked = settings.UseBrowserCookies;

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

        _settings.ShowTaskbarPill = BarStyleRadio.IsChecked == true;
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

    private void OpenRepo_Click(object sender, RoutedEventArgs e) => OpenUrl(RepoUrl);

    private void OpenSponsor_Click(object sender, RoutedEventArgs e) => OpenUrl(SponsorUrl);

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        CheckUpdatesBtn.IsEnabled = false;
        UpdateStatusText.Text = "Checking GitHub releases...";
        UpdateStatusText.Visibility = Visibility.Visible;

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AiUsageTray/1.0");
            using var resp = await client.GetAsync(LatestReleaseApiUrl);

            if (!resp.IsSuccessStatusCode)
            {
                UpdateStatusText.Text = resp.StatusCode == System.Net.HttpStatusCode.NotFound
                    ? "No releases published yet. You are on the latest build."
                    : $"Could not check updates (HTTP {(int)resp.StatusCode}).";
                return;
            }

            using var doc = JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
            string? tag = doc.RootElement.TryGetProperty("tag_name", out var t) ? t.GetString() : null;
            string? htmlUrl = doc.RootElement.TryGetProperty("html_url", out var u) ? u.GetString() : RepoUrl;

            var currentVer = Assembly.GetExecutingAssembly().GetName().Version;
            if (!string.IsNullOrWhiteSpace(tag) &&
                Version.TryParse(tag.TrimStart('v', 'V'), out var latestVer) &&
                currentVer is not null &&
                latestVer > currentVer)
            {
                UpdateStatusText.Text = $"New release {tag} available — opening browser...";
                OpenUrl(htmlUrl ?? RepoUrl);
            }
            else
            {
                UpdateStatusText.Text = $"You're up to date ({VersionText.Text}).";
            }
        }
        catch
        {
            UpdateStatusText.Text = "Unable to reach GitHub. Check your connection.";
        }
        finally
        {
            CheckUpdatesBtn.IsEnabled = true;
        }
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch
        {
        }
    }
}
