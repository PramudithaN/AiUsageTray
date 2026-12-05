using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace AiUsageTray.Views;

public partial class TaskbarPillWindow : Window
{
    private const int GwlExStyle = -20;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExNoActivate = 0x08000000;
    private const uint SwpNoMove = 0x0002;
    private const uint SwpNoSize = 0x0001;
    private const uint SwpNoActivate = 0x0010;
    private const uint GwHwndPrev = 3;
    private static readonly nint HwndTopMost = new(-1);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string lpClassName, string? lpWindowName);

    [DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(nint hwndParent, nint hwndChildAfter, string lpszClass, string? lpszWindow);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint hWnd, out RECT lpRect);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint hWnd, nint hWndInsertAfter, int x, int y, int cx, int cy, uint uFlags);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern nint GetWindow(nint hWnd, uint uCmd);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int GetWindowLong(nint hWnd, int nIndex);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern int SetWindowLong(nint hWnd, int nIndex, int dwNewLong);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    private Point _dragStart;
    private bool _isDragging;
    private readonly DispatcherTimer _zOrderTimer;

    public event Action? PillClicked;
    public event Action<double, double>? PillMoved;

    public TaskbarPillWindow()
    {
        InitializeComponent();
        SourceInitialized += (_, _) => ApplyToolWindowStyle();
        _zOrderTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        _zOrderTimer.Tick += (_, _) =>
        {
            if (IsVisible && IsBelowTaskbar()) EnsureAboveTaskbar();
        };
        _zOrderTimer.Start();
    }

    private bool IsBelowTaskbar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        nint shellTray = FindWindow("Shell_TrayWnd", null);
        if (hwnd == 0 || shellTray == 0) return false;

        // Walk upward in Z-order from our window; if we encounter Shell_TrayWnd above us, we are buried.
        nint cur = GetWindow(hwnd, GwHwndPrev);
        while (cur != 0)
        {
            if (cur == shellTray) return true;
            cur = GetWindow(cur, GwHwndPrev);
        }
        return false;
    }

    private void ApplyToolWindowStyle()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == 0) return;
        int exStyle = GetWindowLong(hwnd, GwlExStyle);
        SetWindowLong(hwnd, GwlExStyle, exStyle | WsExToolWindow | WsExNoActivate);
    }

    private void EnsureAboveTaskbar()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0)
        {
            SetWindowPos(hwnd, HwndTopMost, 0, 0, 0, 0, SwpNoMove | SwpNoSize | SwpNoActivate);
        }
    }

    public void PositionOnTaskbar(double? savedLeft, double? savedTop)
    {
        UpdateLayout();
        double width = ActualWidth > 0 ? ActualWidth : 64;
        double height = ActualHeight > 0 ? ActualHeight : 26;
        double screenW = SystemParameters.PrimaryScreenWidth;
        double screenH = SystemParameters.PrimaryScreenHeight;

        if (savedLeft.HasValue && savedTop.HasValue &&
            savedLeft.Value >= 0 && savedLeft.Value + width <= screenW &&
            savedTop.Value >= 0 && savedTop.Value + height <= screenH)
        {
            Left = savedLeft.Value;
            Top = savedTop.Value;
        }
        else if (TryGetTrayNotifyDipRect(out var trayRect))
        {
            Left = Math.Max(0, trayRect.Left - width - 6);
            Top = trayRect.Top + (trayRect.Height - height) / 2.0;
        }
        else
        {
            var workArea = SystemParameters.WorkArea;
            double taskbarHeight = Math.Max(36, screenH - workArea.Bottom);

            Left = Math.Max(0, workArea.Right - width - 340);
            Top = workArea.Bottom + (taskbarHeight - height) / 2.0;
        }

        EnsureAboveTaskbar();
    }

    private bool TryGetTrayNotifyDipRect(out Rect dipRect)
    {
        dipRect = Rect.Empty;
        nint shellTray = FindWindow("Shell_TrayWnd", null);
        if (shellTray == 0) return false;

        nint trayNotify = FindWindowEx(shellTray, 0, "TrayNotifyWnd", null);
        nint target = trayNotify != 0 ? trayNotify : shellTray;
        if (!GetWindowRect(target, out RECT raw)) return false;

        var source = PresentationSource.FromVisual(this);
        Matrix transform = source?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        Point tl = transform.Transform(new Point(raw.Left, raw.Top));
        Point br = transform.Transform(new Point(raw.Right, raw.Bottom));

        dipRect = new Rect(tl, br);
        return dipRect.Width > 0 && dipRect.Height > 0;
    }

    public void UpdateDisplay(string? providerId, string? providerName, double? usedPercent)
    {
        PercentText.Text = usedPercent.HasValue
            ? $"{Math.Clamp(usedPercent.Value, 0, 100):0}%"
            : "--";

        ToolTip = string.IsNullOrWhiteSpace(providerName)
            ? "AI Usage (click to open, drag to move)"
            : $"{providerName}: {PercentText.Text} (click to open, drag to move)";

        var (data, colorHex) = providerId switch
        {
            "claude" or "antigravity-claude" => ("M12 1.5L13.4 8.2L17.9 2.9L14.9 9.1L21.6 6.7L15.8 10.9L22.5 12L15.8 13.1L21.6 17.3L14.9 14.9L17.9 21.1L13.4 15.8L12 22.5L10.6 15.8L6.1 21.1L9.1 14.9L2.4 17.3L8.2 13.1L1.5 12L8.2 10.9L2.4 6.7L9.1 9.1L6.1 2.9L10.6 8.2Z", "#D97757"),
            "cursor" => ("M12 2L20.66 7V17L12 22L3.34 17V7L12 2Z", "#A78BFA"),
            "copilot" => ("M12 3C7 3 3 6.5 3 11C3 14.5 5.5 17.5 9 18.5V21L12 19L15 21V18.5C18.5 17.5 21 14.5 21 11C21 6.5 17 3 12 3Z", "#38BDF8"),
            "codex" => ("M12 2A10 10 0 1 0 22 12A10 10 0 0 0 12 2ZM12 6A6 6 0 1 1 6 12A6 6 0 0 1 12 6Z", "#22C55E"),
            _ => ("M12 2L14.8 9.2L22 12L14.8 14.8L12 22L9.2 14.8L2 12L9.2 9.2Z", "#60A5FA")
        };

        ProviderLogoPath.Data = Geometry.Parse(data);

        if (usedPercent >= 90) colorHex = "#EF4444";
        else if (usedPercent >= 70) colorHex = "#F59E0B";

        ProviderLogoPath.Fill = (Brush)new BrushConverter().ConvertFromString(colorHex)!;
        if (IsVisible) EnsureAboveTaskbar();
    }

    private void Pill_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragStart = e.GetPosition(this);
        _isDragging = false;
        CaptureMouse();
    }

    private void Pill_MouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed || !IsMouseCaptured) return;

        Point current = e.GetPosition(this);
        if (!_isDragging && (Math.Abs(current.X - _dragStart.X) > 4 || Math.Abs(current.Y - _dragStart.Y) > 4))
        {
            _isDragging = true;
            ReleaseMouseCapture();
            DragMove();
            PillMoved?.Invoke(Left, Top);
        }
    }

    private void Pill_MouseLeftButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (IsMouseCaptured) ReleaseMouseCapture();
        if (!_isDragging)
        {
            PillClicked?.Invoke();
        }
        _isDragging = false;
    }

    protected override void OnClosed(EventArgs e)
    {
        _zOrderTimer.Stop();
        base.OnClosed(e);
    }
}
