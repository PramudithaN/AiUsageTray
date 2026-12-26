using System.Diagnostics;
using System.Net.Http;
using System.Reflection;
using System.Runtime.InteropServices;
using AiUsageTray.Models;
using AiUsageTray.Services;

namespace AiUsageTray.Views;

public sealed class NativeSettingsWindow
{
    private const string RepoUrl = "https://github.com/PramudithaN/AiUsageTray";
    private const string SponsorUrl = "https://github.com/sponsors/PramudithaN";

    private const int IdBarStyle = 101;
    private const int IdRingStyle = 102;
    private const int IdUsedPct = 103;
    private const int IdRemainingPct = 104;
    private const int IdRunAtStartup = 105;
    private const int IdEnableToasts = 106;

    private const int IdGeminiCheck = 201;
    private const int IdClaudeCheck = 202;
    private const int IdCursorCheck = 203;
    private const int IdCopilotCheck = 204;
    private const int IdCodexCheck = 205;

    private const int IdGitHubSignIn = 301;
    private const int IdGitHubSignOut = 302;
    private const int IdCopyCode = 303;
    private const int IdOpenDevice = 304;
    private const int IdGitHubPat = 305;
    private const int IdGeminiKey = 306;

    private const int IdCheckUpdates = 401;
    private const int IdInstallUpdate = 402;
    private const int IdOpenRepo = 403;
    private const int IdOpenSponsor = 404;

    private const int IdOk = 501;
    private const int IdApply = 502;
    private const int IdCancel = 503;

    private readonly AppSettings _settings;
    private readonly Win32TrayHost _trayHost;
    private readonly Win32Interop.WndProcDelegate _wndProc;

    private nint _hwnd;
    private nint _font;
    private nint _boldFont;
    private nint _bgBrush;
    private nint _editBrush;

    private nint _barStyleRadio, _ringStyleRadio;
    private nint _usedPctRadio, _remainingPctRadio;
    private nint _runAtStartupCheck, _enableToastsCheck;
    private nint _geminiCheck, _claudeCheck, _cursorCheck, _copilotCheck, _codexCheck;
    private nint _githubStatusLabel, _githubSignInBtn, _githubSignOutBtn, _githubCodeLabel, _copyCodeBtn, _openDeviceBtn;
    private nint _githubPatBox, _geminiKeyBox;
    private nint _updateStatusLabel, _checkUpdatesBtn, _installUpdateBtn;

    private UpdateInfo? _availableUpdate;
    private CancellationTokenSource? _githubAuthCts;
    private string? _activeDeviceCode;
    private string? _activeDeviceUri;
    private static bool _classRegistered;

    public bool IsOpen => _hwnd != 0;
    public event Action<AppSettings>? SettingsSaved;
    public event Action? Closed;

    public NativeSettingsWindow(AppSettings settings, Win32TrayHost trayHost, UpdateInfo? pendingUpdate = null)
    {
        _settings = settings;
        _trayHost = trayHost;
        _availableUpdate = pendingUpdate;
        _wndProc = WndProc;
    }

    public void Show()
    {
        if (_hwnd != 0)
        {
            Win32Interop.ShowWindow(_hwnd, Win32Interop.SwShow);
            Win32Interop.SetForegroundWindow(_hwnd);
            return;
        }

        nint hInstance = Win32Interop.GetModuleHandleW(null);
        const string className = "AiUsageTray_SettingsWindow";

        if (!_classRegistered)
        {
            unsafe
            {
                fixed (char* cls = className)
                {
                    var wc = new Win32Interop.WNDCLASSEXW
                    {
                        cbSize = (uint)Marshal.SizeOf<Win32Interop.WNDCLASSEXW>(),
                        lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                        hInstance = hInstance,
                        hCursor = Win32Interop.LoadCursorW(0, Win32Interop.IdcArrow),
                        hbrBackground = Win32Interop.CreateSolidBrush(0x00202020),
                        lpszClassName = cls
                    };
                    Win32Interop.RegisterClassExW(wc);
                }
            }
            _classRegistered = true;
        }

        _bgBrush = Win32Interop.CreateSolidBrush(0x00202020);
        _editBrush = Win32Interop.CreateSolidBrush(0x002D2D2D);
        _font = Win32Interop.CreateFontW(-14, 0, 0, 0, 400, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");
        _boldFont = Win32Interop.CreateFontW(-15, 0, 0, 0, 600, 0, 0, 0, 1, 0, 0, 5, 0, "Segoe UI");

        Win32Interop.SystemParametersInfoW(Win32Interop.SpiGetWorkArea, 0, out var wa, 0);
        int width = 540;
        int height = 650;
        int x = wa.Left + Math.Max(0, (wa.Right - wa.Left - width) / 2);
        int y = wa.Top + Math.Max(0, (wa.Bottom - wa.Top - height) / 2);

        _hwnd = Win32Interop.CreateWindowExW(
            0,
            className,
            "AI Usage Tray Settings",
            Win32Interop.WsOverlapped | Win32Interop.WsCaption | Win32Interop.WsSysMenu,
            x, y, width, height,
            0, 0, hInstance, 0);

        int dark = 1;
        Win32Interop.DwmSetWindowAttribute(_hwnd, Win32Interop.DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));

        BuildControls(hInstance);
        LoadValues();

        Win32Interop.ShowWindow(_hwnd, Win32Interop.SwShow);
        Win32Interop.SetForegroundWindow(_hwnd);

        _ = RefreshStartupCheckAsync();
    }

    private async Task RefreshStartupCheckAsync()
    {
        bool enabled = await StartupService.IsEnabledAsync();
        _trayHost.BeginInvoke(() =>
        {
            if (_runAtStartupCheck != 0)
            {
                SetCheck(_runAtStartupCheck, enabled);
            }
        });
    }

    private void BuildControls(nint hInstance)
    {
        int lx = 20;
        int y = 14;

        CreateLabel(hInstance, "General", lx, y, 220, 22, bold: true);
        y += 26;

        CreateLabel(hInstance, "Taskbar icon:", lx, y + 2, 100, 20);
        _barStyleRadio = CreateRadio(hInstance, "Logo + Bar", IdBarStyle, lx + 110, y, 120, 22, groupStart: true);
        _ringStyleRadio = CreateRadio(hInstance, "Circular Ring", IdRingStyle, lx + 240, y, 130, 22);
        y += 26;

        CreateLabel(hInstance, "Quota display:", lx, y + 2, 100, 20);
        _usedPctRadio = CreateRadio(hInstance, "Used %", IdUsedPct, lx + 110, y, 100, 22, groupStart: true);
        _remainingPctRadio = CreateRadio(hInstance, "Remaining %", IdRemainingPct, lx + 240, y, 130, 22);
        y += 28;

        _runAtStartupCheck = CreateCheckbox(hInstance, "Run at Windows startup", IdRunAtStartup, lx, y, 230, 22);
        _enableToastsCheck = CreateCheckbox(hInstance, "Quota alerts (80% & 95%)", IdEnableToasts, lx + 240, y, 220, 22);
        y += 34;

        CreateLabel(hInstance, "AI Providers", lx, y, 220, 22, bold: true);
        y += 26;

        _geminiCheck = CreateCheckbox(hInstance, "Antigravity / Gemini", IdGeminiCheck, lx, y, 170, 22);
        _claudeCheck = CreateCheckbox(hInstance, "Claude Code / Pro", IdClaudeCheck, lx + 175, y, 165, 22);
        _cursorCheck = CreateCheckbox(hInstance, "Cursor", IdCursorCheck, lx + 350, y, 120, 22);
        y += 26;
        _copilotCheck = CreateCheckbox(hInstance, "GitHub Copilot", IdCopilotCheck, lx, y, 170, 22);
        _codexCheck = CreateCheckbox(hInstance, "Codex / ChatGPT", IdCodexCheck, lx + 175, y, 170, 22);
        y += 34;

        CreateLabel(hInstance, "API & Keys", lx, y, 220, 22, bold: true);
        y += 26;

        _githubStatusLabel = CreateLabel(hInstance, "Sign in with GitHub to show Copilot usage", lx, y + 3, 270, 20);
        _githubSignInBtn = CreateButton(hInstance, "Sign in with GitHub", IdGitHubSignIn, lx + 280, y, 130, 26);
        _githubSignOutBtn = CreateButton(hInstance, "Sign out", IdGitHubSignOut, lx + 416, y, 76, 26);
        y += 32;

        _githubCodeLabel = CreateLabel(hInstance, string.Empty, lx, y + 3, 270, 20);
        _copyCodeBtn = CreateButton(hInstance, "Copy code", IdCopyCode, lx + 280, y, 100, 24);
        _openDeviceBtn = CreateButton(hInstance, "Open GitHub", IdOpenDevice, lx + 386, y, 106, 24);
        Win32Interop.ShowWindow(_githubCodeLabel, Win32Interop.SwHide);
        Win32Interop.ShowWindow(_copyCodeBtn, Win32Interop.SwHide);
        Win32Interop.ShowWindow(_openDeviceBtn, Win32Interop.SwHide);
        y += 30;

        CreateLabel(hInstance, "GitHub PAT (optional):", lx, y + 3, 150, 20);
        _githubPatBox = CreatePasswordBox(hInstance, IdGitHubPat, lx + 160, y, 332, 24);
        y += 30;

        CreateLabel(hInstance, "Gemini API Key (optional):", lx, y + 3, 150, 20);
        _geminiKeyBox = CreatePasswordBox(hInstance, IdGeminiKey, lx + 160, y, 332, 24);
        y += 38;

        CreateLabel(hInstance, "About", lx, y, 220, 22, bold: true);
        y += 24;

        var ver = Assembly.GetExecutingAssembly().GetName().Version;
        string verText = ver is not null ? $"AI Usage Tray — Release v{ver.Major}.{ver.Minor}.{ver.Build}" : "AI Usage Tray";
        CreateLabel(hInstance, verText, lx, y + 3, 270, 20);
        CreateButton(hInstance, "GitHub", IdOpenRepo, lx + 330, y, 78, 25);
        CreateButton(hInstance, "Sponsor", IdOpenSponsor, lx + 414, y, 78, 25);
        y += 30;

        _updateStatusLabel = CreateLabel(hInstance,
            UpdateService.IsPackagedApp ? "Updates are managed by the Microsoft Store." : string.Empty,
            lx, y + 3, 290, 20);
        _checkUpdatesBtn = CreateButton(hInstance, "Check updates", IdCheckUpdates, lx + 296, y, 104, 25);
        _installUpdateBtn = CreateButton(hInstance, "Install", IdInstallUpdate, lx + 406, y, 86, 25);
        if (UpdateService.IsPackagedApp)
        {
            Win32Interop.ShowWindow(_checkUpdatesBtn, Win32Interop.SwHide);
            Win32Interop.ShowWindow(_installUpdateBtn, Win32Interop.SwHide);
        }
        else
        {
            Win32Interop.ShowWindow(_installUpdateBtn, Win32Interop.SwHide);
        }
        y += 42;

        CreateButton(hInstance, "OK", IdOk, 256, y, 78, 28, isDefault: true);
        CreateButton(hInstance, "Apply", IdApply, 342, y, 78, 28);
        CreateButton(hInstance, "Cancel", IdCancel, 428, y, 78, 28);
    }

    private void LoadValues()
    {
        SetCheck(_barStyleRadio, _settings.ShowTaskbarPill);
        SetCheck(_ringStyleRadio, !_settings.ShowTaskbarPill);
        SetCheck(_usedPctRadio, !_settings.ShowRemainingPercentage);
        SetCheck(_remainingPctRadio, _settings.ShowRemainingPercentage);
        SetCheck(_runAtStartupCheck, _settings.RunAtStartup);
        SetCheck(_enableToastsCheck, _settings.EnableToastAlerts);

        SetCheck(_geminiCheck, _settings.EnableGemini);
        SetCheck(_claudeCheck, _settings.EnableClaude);
        SetCheck(_cursorCheck, _settings.EnableCursor);
        SetCheck(_copilotCheck, _settings.EnableCopilot);
        SetCheck(_codexCheck, _settings.EnableCodex);

        Win32Interop.SetWindowTextW(_githubPatBox, _settings.GitHubPat ?? string.Empty);
        Win32Interop.SetWindowTextW(_geminiKeyBox, _settings.GeminiApiKey ?? string.Empty);
        UpdateGitHubAuthUi();

        if (!UpdateService.IsPackagedApp && _availableUpdate is not null)
        {
            ShowAvailableUpdate(_availableUpdate);
        }
    }

    private void UpdateGitHubAuthUi()
    {
        bool hasToken = !string.IsNullOrWhiteSpace(_settings.GitHubPat);
        Win32Interop.ShowWindow(_githubSignOutBtn, hasToken ? Win32Interop.SwShow : Win32Interop.SwHide);
        Win32Interop.SetWindowTextW(_githubSignInBtn, hasToken ? "Reconnect GitHub" : "Sign in with GitHub");
        Win32Interop.SetWindowTextW(_githubStatusLabel,
            hasToken ? "Connected to GitHub for Copilot usage" : "Sign in with GitHub to show Copilot usage");
    }

    private async Task SaveCurrentSettingsAsync()
    {
        bool startup = GetCheck(_runAtStartupCheck);
        bool actualStartup = await StartupService.SetEnabledAsync(startup);
        _settings.RunAtStartup = actualStartup;
        _trayHost.BeginInvoke(() =>
        {
            if (_runAtStartupCheck != 0) SetCheck(_runAtStartupCheck, actualStartup);
        });

        _settings.ShowTaskbarPill = GetCheck(_barStyleRadio);
        _settings.ShowRemainingPercentage = GetCheck(_remainingPctRadio);
        _settings.UseBrowserCookies = false;
        _settings.EnableToastAlerts = GetCheck(_enableToastsCheck);

        _settings.EnableGemini = GetCheck(_geminiCheck);
        _settings.EnableClaude = GetCheck(_claudeCheck);
        _settings.EnableCursor = GetCheck(_cursorCheck);
        _settings.EnableCopilot = GetCheck(_copilotCheck);
        _settings.EnableCodex = GetCheck(_codexCheck);

        string pat = Win32Interop.GetWindowText(_githubPatBox).Trim();
        string gemKey = Win32Interop.GetWindowText(_geminiKeyBox).Trim();
        _settings.GitHubPat = string.IsNullOrWhiteSpace(pat) ? null : pat;
        _settings.GeminiApiKey = string.IsNullOrWhiteSpace(gemKey) ? null : gemKey;

        _settings.Save();
        SettingsSaved?.Invoke(_settings);
    }

    private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case Win32Interop.WmCtlColorStatic:
            {
                nint hdc = wParam;
                Win32Interop.SetTextColor(hdc, 0x00F0F0F0);
                Win32Interop.SetBkColor(hdc, 0x00202020);
                return _bgBrush;
            }

            case Win32Interop.WmCtlColorEdit:
            {
                nint hdc = wParam;
                Win32Interop.SetTextColor(hdc, 0x00FFFFFF);
                Win32Interop.SetBkColor(hdc, 0x002D2D2D);
                return _editBrush;
            }

            case Win32Interop.WmCommand:
            {
                int id = (int)(wParam.ToInt64() & 0xFFFF);
                HandleCommand(id);
                return 0;
            }

            case Win32Interop.WmClose:
                Win32Interop.DestroyWindow(hWnd);
                return 0;

            case Win32Interop.WmDestroy:
                Cleanup();
                Closed?.Invoke();
                return 0;
        }

        return Win32Interop.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void HandleCommand(int id)
    {
        switch (id)
        {
            case IdOk:
                _ = SaveAndCloseAsync();
                break;
            case IdApply:
                _ = SaveCurrentSettingsAsync();
                break;
            case IdCancel:
                Win32Interop.DestroyWindow(_hwnd);
                break;
            case IdGitHubSignIn:
                _ = StartGitHubSignInAsync();
                break;
            case IdGitHubSignOut:
                _githubAuthCts?.Cancel();
                HideDeviceCodeUi();
                _settings.GitHubPat = null;
                Win32Interop.SetWindowTextW(_githubPatBox, string.Empty);
                _settings.Save();
                SettingsSaved?.Invoke(_settings);
                UpdateGitHubAuthUi();
                break;
            case IdCopyCode:
                if (!string.IsNullOrWhiteSpace(_activeDeviceCode))
                {
                    CopyTextToClipboard(_activeDeviceCode);
                }
                break;
            case IdOpenDevice:
                OpenUrl(_activeDeviceUri ?? "https://github.com/login/device");
                break;
            case IdOpenRepo:
                OpenUrl(RepoUrl);
                break;
            case IdOpenSponsor:
                OpenUrl(SponsorUrl);
                break;
            case IdCheckUpdates:
                _ = CheckUpdatesAsync();
                break;
            case IdInstallUpdate:
                _ = InstallUpdateAsync();
                break;
        }
    }

    private async Task SaveAndCloseAsync()
    {
        await SaveCurrentSettingsAsync();
        _trayHost.BeginInvoke(() =>
        {
            if (_hwnd != 0) Win32Interop.DestroyWindow(_hwnd);
        });
    }

    private async Task StartGitHubSignInAsync()
    {
        _githubAuthCts?.Cancel();
        _githubAuthCts?.Dispose();
        _githubAuthCts = new CancellationTokenSource();
        var ct = _githubAuthCts.Token;

        Win32Interop.EnableWindow(_githubSignInBtn, false);
        Win32Interop.SetWindowTextW(_githubStatusLabel, "Requesting sign-in code from GitHub...");

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
            var device = await GitHubDeviceAuthService.StartDeviceFlowAsync(client, ct);

            _activeDeviceCode = device.UserCode;
            _activeDeviceUri = device.VerificationUri;
            CopyTextToClipboard(device.UserCode);

            _trayHost.BeginInvoke(() =>
            {
                if (_hwnd == 0) return;
                Win32Interop.SetWindowTextW(_githubCodeLabel, $"Code: {device.UserCode} (copied to clipboard)");
                Win32Interop.ShowWindow(_githubCodeLabel, Win32Interop.SwShow);
                Win32Interop.ShowWindow(_copyCodeBtn, Win32Interop.SwShow);
                Win32Interop.ShowWindow(_openDeviceBtn, Win32Interop.SwShow);
                Win32Interop.SetWindowTextW(_githubStatusLabel, "Waiting for authorization in browser...");
            });

            OpenUrl(device.VerificationUri);

            string token = await GitHubDeviceAuthService.PollForTokenAsync(client, device, ct);
            _settings.GitHubPat = token;
            _settings.Save();
            SettingsSaved?.Invoke(_settings);

            _trayHost.BeginInvoke(() =>
            {
                if (_hwnd == 0) return;
                Win32Interop.SetWindowTextW(_githubPatBox, token);
                HideDeviceCodeUi();
                UpdateGitHubAuthUi();
            });
        }
        catch (OperationCanceledException)
        {
            _trayHost.BeginInvoke(HideDeviceCodeUi);
        }
        catch (Exception ex)
        {
            _trayHost.BeginInvoke(() =>
            {
                if (_hwnd == 0) return;
                HideDeviceCodeUi();
                Win32Interop.SetWindowTextW(_githubStatusLabel, $"Sign-in failed: {ex.Message}");
            });
        }
        finally
        {
            _trayHost.BeginInvoke(() =>
            {
                if (_githubSignInBtn != 0) Win32Interop.EnableWindow(_githubSignInBtn, true);
            });
        }
    }

    private void HideDeviceCodeUi()
    {
        if (_hwnd == 0) return;
        Win32Interop.ShowWindow(_githubCodeLabel, Win32Interop.SwHide);
        Win32Interop.ShowWindow(_copyCodeBtn, Win32Interop.SwHide);
        Win32Interop.ShowWindow(_openDeviceBtn, Win32Interop.SwHide);
    }

    private void ShowAvailableUpdate(UpdateInfo update)
    {
        _availableUpdate = update;
        Win32Interop.SetWindowTextW(_updateStatusLabel, $"New release {update.Tag} is available.");
        if (!string.IsNullOrWhiteSpace(update.AssetUrl) && !string.IsNullOrWhiteSpace(update.ChecksumsUrl))
        {
            Win32Interop.SetWindowTextW(_installUpdateBtn, $"Install {update.Tag}");
            Win32Interop.ShowWindow(_installUpdateBtn, Win32Interop.SwShow);
        }
    }

    private async Task CheckUpdatesAsync()
    {
        if (UpdateService.IsPackagedApp) return;

        Win32Interop.EnableWindow(_checkUpdatesBtn, false);
        Win32Interop.ShowWindow(_installUpdateBtn, Win32Interop.SwHide);
        Win32Interop.SetWindowTextW(_updateStatusLabel, "Checking GitHub releases...");

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            var result = await UpdateService.CheckForUpdateAsync(client);
            _trayHost.BeginInvoke(() =>
            {
                if (_hwnd == 0) return;
                if (!result.IsSuccess)
                {
                    Win32Interop.SetWindowTextW(_updateStatusLabel,
                        result.HasNoReleases ? "No releases published yet." : $"Update check failed ({result.ErrorMessage}).");
                    return;
                }
                if (result.AvailableUpdate is { } update)
                {
                    ShowAvailableUpdate(update);
                    if (!Win32Interop.IsWindowVisible(_installUpdateBtn))
                    {
                        OpenUrl(update.ReleaseUrl);
                    }
                }
                else
                {
                    Win32Interop.SetWindowTextW(_updateStatusLabel, "You're up to date.");
                }
            });
        }
        finally
        {
            _trayHost.BeginInvoke(() =>
            {
                if (_checkUpdatesBtn != 0) Win32Interop.EnableWindow(_checkUpdatesBtn, true);
            });
        }
    }

    private async Task InstallUpdateAsync()
    {
        if (_availableUpdate is null) return;
        Win32Interop.EnableWindow(_checkUpdatesBtn, false);
        Win32Interop.EnableWindow(_installUpdateBtn, false);
        Win32Interop.SetWindowTextW(_updateStatusLabel, $"Downloading {_availableUpdate.Tag}...");

        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(3) };
            await UpdateService.DownloadAndInstallAsync(client, _availableUpdate);
            _trayHost.BeginInvoke(_trayHost.Quit);
        }
        catch (Exception ex)
        {
            _trayHost.BeginInvoke(() =>
            {
                if (_hwnd == 0) return;
                Win32Interop.SetWindowTextW(_updateStatusLabel, $"Update failed: {ex.Message}");
                Win32Interop.EnableWindow(_checkUpdatesBtn, true);
                Win32Interop.EnableWindow(_installUpdateBtn, true);
            });
        }
    }

    private nint CreateLabel(nint hInstance, string text, int x, int y, int w, int h, bool bold = false) =>
        CreateChild(hInstance, "STATIC", text, Win32Interop.WsChild | Win32Interop.WsVisible | Win32Interop.SsLeft, 0, x, y, w, h, bold);

    private nint CreateButton(nint hInstance, string text, int id, int x, int y, int w, int h, bool isDefault = false) =>
        CreateChild(hInstance, "BUTTON", text,
            Win32Interop.WsChild | Win32Interop.WsVisible | Win32Interop.WsTabStop | (isDefault ? Win32Interop.BsDefPushButton : Win32Interop.BsPushButton),
            id, x, y, w, h);

    private nint CreateCheckbox(nint hInstance, string text, int id, int x, int y, int w, int h) =>
        CreateChild(hInstance, "BUTTON", text,
            Win32Interop.WsChild | Win32Interop.WsVisible | Win32Interop.WsTabStop | Win32Interop.BsAutoCheckBox,
            id, x, y, w, h);

    private nint CreateRadio(nint hInstance, string text, int id, int x, int y, int w, int h, bool groupStart = false) =>
        CreateChild(hInstance, "BUTTON", text,
            Win32Interop.WsChild | Win32Interop.WsVisible | Win32Interop.WsTabStop | Win32Interop.BsAutoRadioButton | (groupStart ? Win32Interop.WsGroup : 0),
            id, x, y, w, h);

    private nint CreatePasswordBox(nint hInstance, int id, int x, int y, int w, int h) =>
        CreateChild(hInstance, "EDIT", string.Empty,
            Win32Interop.WsChild | Win32Interop.WsVisible | Win32Interop.WsTabStop | Win32Interop.WsBorder | Win32Interop.EsLeft | Win32Interop.EsAutoHScroll | Win32Interop.EsPassword,
            id, x, y, w, h);

    private nint CreateChild(nint hInstance, string cls, string text, uint style, int id, int x, int y, int w, int h, bool bold = false)
    {
        nint ctrl = Win32Interop.CreateWindowExW(0, cls, text, style, x, y, w, h, _hwnd, id, hInstance, 0);
        if (ctrl != 0)
        {
            Win32Interop.SendMessageW(ctrl, Win32Interop.WmSetFont, bold ? _boldFont : _font, 1);
        }
        return ctrl;
    }

    private static bool GetCheck(nint hWnd) =>
        Win32Interop.SendMessageW(hWnd, Win32Interop.BmGetCheck, 0, 0).ToInt64() == Win32Interop.BstChecked;

    private static void SetCheck(nint hWnd, bool checkedState) =>
        Win32Interop.SendMessageW(hWnd, Win32Interop.BmSetCheck, checkedState ? Win32Interop.BstChecked : Win32Interop.BstUnchecked, 0);

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private static void CopyTextToClipboard(string text)
    {
        try
        {
            var sta = new Thread(() =>
            {
                if (!OpenClipboard(0)) return;
                try
                {
                    EmptyClipboard();
                    nint hGlobal = Marshal.StringToHGlobalUni(text);
                    if (SetClipboardData(13 /* CF_UNICODETEXT */, hGlobal) == 0)
                    {
                        Marshal.FreeHGlobal(hGlobal);
                    }
                }
                finally
                {
                    CloseClipboard();
                }
            });
            sta.SetApartmentState(ApartmentState.STA);
            sta.Start();
            sta.Join(500);
        }
        catch { }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool OpenClipboard(nint hWndNewOwner);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EmptyClipboard();

    [DllImport("user32.dll")]
    private static extern nint SetClipboardData(uint uFormat, nint hMem);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseClipboard();

    private void Cleanup()
    {
        _githubAuthCts?.Cancel();
        _githubAuthCts?.Dispose();
        _githubAuthCts = null;

        if (_font != 0) { Win32Interop.DeleteObject(_font); _font = 0; }
        if (_boldFont != 0) { Win32Interop.DeleteObject(_boldFont); _boldFont = 0; }
        if (_bgBrush != 0) { Win32Interop.DeleteObject(_bgBrush); _bgBrush = 0; }
        if (_editBrush != 0) { Win32Interop.DeleteObject(_editBrush); _editBrush = 0; }
        _hwnd = 0;
    }
}
