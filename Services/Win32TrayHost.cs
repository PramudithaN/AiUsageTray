using System.Collections.Concurrent;
using System.Drawing;
using System.Runtime.InteropServices;

namespace AiUsageTray.Services;

public sealed class Win32TrayHost : IDisposable
{
    private const uint CmdRefresh = 1001;
    private const uint CmdSettings = 1002;
    private const uint CmdExit = 1003;

    private readonly Win32Interop.WndProcDelegate _wndProc;
    private readonly nint _hInstance;
    private readonly nint _hwnd;
    private readonly uint _taskbarCreatedMsg;
    private readonly ConcurrentQueue<Action> _uiQueue = new();

    private Icon _currentIcon;
    private string _currentTooltip;
    private bool _disposed;

    public event Action? LeftClicked;
    public event Action? RefreshRequested;
    public event Action? SettingsRequested;
    public event Action? ExitRequested;

    public nint Handle => _hwnd;

    public Win32TrayHost(Icon initialIcon, string initialTooltip)
    {
        _currentIcon = initialIcon;
        _currentTooltip = initialTooltip;
        _wndProc = WndProc;
        _hInstance = Win32Interop.GetModuleHandleW(null);
        _taskbarCreatedMsg = Win32Interop.RegisterWindowMessageW("TaskbarCreated");

        const string className = "AiUsageTray_MessageWindow";
        unsafe
        {
            fixed (char* cls = className)
            {
                var wc = new Win32Interop.WNDCLASSEXW
                {
                    cbSize = (uint)Marshal.SizeOf<Win32Interop.WNDCLASSEXW>(),
                    lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
                    hInstance = _hInstance,
                    lpszClassName = cls
                };
                Win32Interop.RegisterClassExW(wc);
            }
        }

        _hwnd = Win32Interop.CreateWindowExW(
            0, className, "AiUsageTray", 0,
            0, 0, 0, 0,
            0, 0, _hInstance, 0);

        AddTrayIcon();
    }

    public void BeginInvoke(Action action)
    {
        if (_disposed) return;
        _uiQueue.Enqueue(action);
        Win32Interop.PostMessageW(_hwnd, Win32Interop.WmAppInvoke, 0, 0);
    }

    public void UpdateTray(Icon icon, string tooltip)
    {
        bool iconChanged = !ReferenceEquals(_currentIcon, icon);
        bool tipChanged = !string.Equals(_currentTooltip, tooltip, StringComparison.Ordinal);
        if (!iconChanged && !tipChanged) return;

        _currentIcon = icon;
        _currentTooltip = tooltip;

        var nid = CreateNotifyIconData();
        nid.uFlags = (iconChanged ? Win32Interop.NifIcon : 0) | (tipChanged ? Win32Interop.NifTip : 0);
        Win32Interop.Shell_NotifyIconW(Win32Interop.NimModify, nid);
    }

    public void RunMessageLoop()
    {
        while (Win32Interop.GetMessageW(out var msg, 0, 0, 0) > 0)
        {
            Win32Interop.TranslateMessage(msg);
            Win32Interop.DispatchMessageW(msg);
        }
    }

    public void Quit()
    {
        Win32Interop.PostQuitMessage(0);
    }

    private void AddTrayIcon()
    {
        var nid = CreateNotifyIconData();
        nid.uFlags = Win32Interop.NifMessage | Win32Interop.NifIcon | Win32Interop.NifTip;
        Win32Interop.Shell_NotifyIconW(Win32Interop.NimAdd, nid);
    }

    private Win32Interop.NOTIFYICONDATAW CreateNotifyIconData()
    {
        var nid = new Win32Interop.NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1,
            uCallbackMessage = Win32Interop.WmTrayCallback,
            hIcon = _currentIcon.Handle
        };

        string tip = _currentTooltip.Length > 127 ? _currentTooltip[..124] + "..." : _currentTooltip;
        unsafe
        {
            int len = Math.Min(tip.Length, 127);
            for (int i = 0; i < len; i++)
            {
                nid.szTip[i] = tip[i];
            }
            nid.szTip[len] = '\0';
        }
        return nid;
    }

    private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        if (msg == _taskbarCreatedMsg && _taskbarCreatedMsg != 0)
        {
            AddTrayIcon();
            return 0;
        }

        switch (msg)
        {
            case Win32Interop.WmAppInvoke:
                while (_uiQueue.TryDequeue(out var action))
                {
                    try { action(); } catch { }
                }
                return 0;

            case Win32Interop.WmTrayCallback:
            {
                uint mouseMsg = (uint)(lParam.ToInt64() & 0xFFFF);
                if (mouseMsg == Win32Interop.WmLButtonUp)
                {
                    LeftClicked?.Invoke();
                }
                else if (mouseMsg == Win32Interop.WmRButtonUp)
                {
                    ShowContextMenu();
                }
                return 0;
            }

            case Win32Interop.WmDestroy:
                Win32Interop.PostQuitMessage(0);
                return 0;
        }

        return Win32Interop.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private void ShowContextMenu()
    {
        nint menu = Win32Interop.CreatePopupMenu();
        if (menu == 0) return;

        try
        {
            Win32Interop.AppendMenuW(menu, Win32Interop.MfString, CmdRefresh, "Refresh Now");
            Win32Interop.AppendMenuW(menu, Win32Interop.MfString, CmdSettings, "Settings...");
            Win32Interop.AppendMenuW(menu, Win32Interop.MfSeparator, 0, null);
            Win32Interop.AppendMenuW(menu, Win32Interop.MfString, CmdExit, "Exit");

            Win32Interop.GetCursorPos(out var pt);
            Win32Interop.SetForegroundWindow(_hwnd);
            uint cmd = Win32Interop.TrackPopupMenuEx(
                menu,
                Win32Interop.TpmReturnCmd | Win32Interop.TpmRightButton,
                pt.X, pt.Y, _hwnd, 0);

            switch (cmd)
            {
                case CmdRefresh:
                    RefreshRequested?.Invoke();
                    break;
                case CmdSettings:
                    SettingsRequested?.Invoke();
                    break;
                case CmdExit:
                    ExitRequested?.Invoke();
                    break;
            }
        }
        finally
        {
            Win32Interop.DestroyMenu(menu);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        var nid = new Win32Interop.NOTIFYICONDATAW
        {
            cbSize = (uint)Marshal.SizeOf<Win32Interop.NOTIFYICONDATAW>(),
            hWnd = _hwnd,
            uID = 1
        };
        Win32Interop.Shell_NotifyIconW(Win32Interop.NimDelete, nid);
        if (_hwnd != 0)
        {
            Win32Interop.DestroyWindow(_hwnd);
        }
    }
}
