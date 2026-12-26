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

    private readonly AppSettings _settings;
    private UpdateInfo? _availableUpdate;
    private CancellationTokenSource? _githubAuthCts;
    private string? _activeDeviceCode;
    private string? _activeDeviceUri;
    public event Action<AppSettings>? SettingsSaved;

    public SettingsWindow(AppSettings settings, UpdateInfo? pendingUpdate = null)
    {
        InitializeComponent();
        ApplicationThemeManager.ApplySystemTheme();
        _settings = settings;
        Closed += (_, _) => _githubAuthCts?.Cancel();

        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        VersionText.Text = ver is not null ? $"Release v{ver.Major}.{ver.Minor}.{ver.Build}" : "Release v1.0.0";

        if (UpdateService.IsPackagedApp)
        {
            CheckUpdatesBtn.Visibility = Visibility.Collapsed;
            InstallUpdateBtn.Visibility = Visibility.Collapsed;
            UpdateStatusText.Text = "Updates are managed by the Microsoft Store.";
            UpdateStatusText.Visibility = Visibility.Visible;
        }
        else if (pendingUpdate is not null)
        {
            ShowAvailableUpdate(pendingUpdate);
        }

        BarStyleRadio.IsChecked = settings.ShowTaskbarPill;
        RingStyleRadio.IsChecked = !settings.ShowTaskbarPill;
        RemainingPctRadio.IsChecked = settings.ShowRemainingPercentage;
        UsedPctRadio.IsChecked = !settings.ShowRemainingPercentage;
        RunAtStartupCheck.IsChecked = settings.RunAtStartup;
        _ = LoadStartupStateAsync();
        EnableToastsCheck.IsChecked = settings.EnableToastAlerts;

        ClaudeCheck.IsChecked = settings.EnableClaude;
        CopilotCheck.IsChecked = settings.EnableCopilot;
        CursorCheck.IsChecked = settings.EnableCursor;
        CodexCheck.IsChecked = settings.EnableCodex;
        GeminiCheck.IsChecked = settings.EnableGemini;

        GitHubPatBox.Password = settings.GitHubPat ?? string.Empty;
        GeminiKeyBox.Password = settings.GeminiApiKey ?? string.Empty;
        UpdateGitHubAuthUi();
    }

    private async Task LoadStartupStateAsync()
    {
        bool enabled = await StartupService.IsEnabledAsync();
        RunAtStartupCheck.IsChecked = enabled;
    }

    private void UpdateGitHubAuthUi()
    {
        bool hasToken = !string.IsNullOrWhiteSpace(_settings.GitHubPat);
        GitHubSignOutBtn.Visibility = hasToken ? Visibility.Visible : Visibility.Collapsed;
        GitHubSignInBtn.Content = hasToken ? "Reconnect GitHub" : "Sign in with GitHub";
        if (hasToken)
        {
            GitHubAuthStatusText.Text = "Connected to GitHub for Copilot usage";
        }
        else
        {
            GitHubAuthStatusText.Text = "Sign in with GitHub to show Copilot usage";
        }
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

    private async Task ApplyStartupSettingAsync(bool requested)
    {
        bool actual = await StartupService.SetEnabledAsync(requested);
        if (_settings.RunAtStartup != actual)
        {
            _settings.RunAtStartup = actual;
            _settings.Save();
        }
        if (RunAtStartupCheck.IsChecked != actual)
        {
            RunAtStartupCheck.IsChecked = actual;
        }
    }

    private void SaveCurrentSettings()
    {
        bool startup = RunAtStartupCheck.IsChecked == true;
        _settings.RunAtStartup = startup;
        _ = ApplyStartupSettingAsync(startup);

        _settings.ShowTaskbarPill = BarStyleRadio.IsChecked == true;
        _settings.ShowRemainingPercentage = RemainingPctRadio.IsChecked == true;
        _settings.UseBrowserCookies = false;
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

    private async void GitHubSignIn_Click(object sender, RoutedEventArgs e)
    {
        _githubAuthCts?.Cancel();
        _githubAuthCts?.Dispose();
        _githubAuthCts = new CancellationTokenSource();
        var ct = _githubAuthCts.Token;

        GitHubSignInBtn.IsEnabled = false;
        GitHubAuthStatusText.Text = "Requesting sign-in code from GitHub...";

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var device = await GitHubDeviceAuthService.StartDeviceFlowAsync(client, ct);

            _activeDeviceCode = device.UserCode;
            _activeDeviceUri = device.VerificationUri;
            GitHubDeviceCodeText.Text = device.UserCode;
            GitHubCodePanel.Visibility = Visibility.Visible;

            try
            {
                Clipboard.SetText(device.UserCode);
            }
            catch
            {
                // Ignore clipboard lock errors
            }

            GitHubAuthStatusText.Text = "Waiting for authorization in your browser...";
            OpenUrl(device.VerificationUri);

            string token = await GitHubDeviceAuthService.PollForTokenAsync(client, device, ct);
            _settings.GitHubPat = token;
            GitHubPatBox.Password = token;
            _settings.Save();
            SettingsSaved?.Invoke(_settings);
            GitHubCodePanel.Visibility = Visibility.Collapsed;
            UpdateGitHubAuthUi();
        }
        catch (OperationCanceledException)
        {
            GitHubCodePanel.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            GitHubCodePanel.Visibility = Visibility.Collapsed;
            GitHubAuthStatusText.Text = $"Sign-in failed: {ex.Message}";
        }
        finally
        {
            GitHubSignInBtn.IsEnabled = true;
        }
    }

    private void CopyGitHubCode_Click(object sender, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(_activeDeviceCode)) return;
        try
        {
            Clipboard.SetText(_activeDeviceCode);
        }
        catch
        {
            // Ignore clipboard lock errors
        }
    }

    private void OpenGitHubDevice_Click(object sender, RoutedEventArgs e)
    {
        OpenUrl(_activeDeviceUri ?? "https://github.com/login/device");
    }

    private void GitHubSignOut_Click(object sender, RoutedEventArgs e)
    {
        _githubAuthCts?.Cancel();
        GitHubCodePanel.Visibility = Visibility.Collapsed;
        _settings.GitHubPat = null;
        GitHubPatBox.Password = string.Empty;
        _settings.Save();
        SettingsSaved?.Invoke(_settings);
        UpdateGitHubAuthUi();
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

    private void ShowAvailableUpdate(UpdateInfo update)
    {
        _availableUpdate = update;
        UpdateStatusText.Text = $"New release {update.Tag} is available.";
        UpdateStatusText.Visibility = Visibility.Visible;
        if (!string.IsNullOrWhiteSpace(update.AssetUrl) && !string.IsNullOrWhiteSpace(update.ChecksumsUrl))
        {
            InstallUpdateBtn.Content = $"Install {update.Tag}";
            InstallUpdateBtn.Visibility = Visibility.Visible;
        }
    }

    private async void CheckUpdates_Click(object sender, RoutedEventArgs e)
    {
        if (UpdateService.IsPackagedApp) return;

        CheckUpdatesBtn.IsEnabled = false;
        InstallUpdateBtn.Visibility = Visibility.Collapsed;
        UpdateStatusText.Text = "Checking GitHub releases...";
        UpdateStatusText.Visibility = Visibility.Visible;

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var result = await UpdateService.CheckForUpdateAsync(client);

            if (!result.IsSuccess)
            {
                UpdateStatusText.Text = result.HasNoReleases
                    ? "No releases published yet. You are on the latest build."
                    : result.ErrorMessage is { Length: > 0 } msg && msg.StartsWith("HTTP ", StringComparison.Ordinal)
                        ? $"Could not check updates ({msg})."
                        : "Unable to reach GitHub. Check your connection.";
                return;
            }

            if (result.AvailableUpdate is { } update)
            {
                ShowAvailableUpdate(update);
                if (InstallUpdateBtn.Visibility != Visibility.Visible)
                {
                    UpdateStatusText.Text = $"New release {update.Tag} available — opening browser...";
                    OpenUrl(update.ReleaseUrl);
                }
            }
            else
            {
                UpdateStatusText.Text = $"You're up to date ({VersionText.Text}).";
            }
        }
        finally
        {
            CheckUpdatesBtn.IsEnabled = true;
        }
    }

    private async void InstallUpdate_Click(object sender, RoutedEventArgs e)
    {
        if (_availableUpdate is null) return;

        var targetUpdate = _availableUpdate;
        CheckUpdatesBtn.IsEnabled = false;
        InstallUpdateBtn.IsEnabled = false;
        UpdateProgressBar.IsIndeterminate = true;
        UpdateProgressBar.Value = 0;
        UpdateProgressBar.Visibility = Visibility.Visible;
        UpdateStatusText.Text = $"Downloading {targetUpdate.Tag}...";
        UpdateStatusText.Visibility = Visibility.Visible;

        var progress = new Progress<DownloadProgress>(p =>
        {
            if (p.Stage == "Fetching checksums")
            {
                UpdateProgressBar.IsIndeterminate = true;
                UpdateStatusText.Text = $"Preparing {targetUpdate.Tag} download...";
            }
            else if (p.Stage == "Downloading")
            {
                if (p.TotalBytes is > 0)
                {
                    UpdateProgressBar.IsIndeterminate = false;
                    double pct = Math.Clamp(p.BytesReceived * 100.0 / p.TotalBytes.Value, 0, 100);
                    UpdateProgressBar.Value = pct;
                    double recvMb = p.BytesReceived / (1024.0 * 1024.0);
                    double totalMb = p.TotalBytes.Value / (1024.0 * 1024.0);
                    UpdateStatusText.Text = $"Downloading {targetUpdate.Tag}... {pct:0}% ({recvMb:0.0} / {totalMb:0.0} MB)";
                }
                else
                {
                    UpdateProgressBar.IsIndeterminate = true;
                    double recvMb = p.BytesReceived / (1024.0 * 1024.0);
                    UpdateStatusText.Text = $"Downloading {targetUpdate.Tag}... ({recvMb:0.0} MB)";
                }
            }
            else if (p.Stage == "Verifying")
            {
                UpdateProgressBar.IsIndeterminate = false;
                UpdateProgressBar.Value = 100;
                UpdateStatusText.Text = $"Verifying SHA-256 checksum for {targetUpdate.Tag}...";
            }
        });

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            await UpdateService.DownloadAndInstallAsync(client, targetUpdate, progress);
            UpdateStatusText.Text = "Restarting to apply update...";
            Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            UpdateProgressBar.Visibility = Visibility.Collapsed;
            UpdateStatusText.Text = $"Update failed: {ex.Message}";
            CheckUpdatesBtn.IsEnabled = true;
            InstallUpdateBtn.IsEnabled = true;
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
