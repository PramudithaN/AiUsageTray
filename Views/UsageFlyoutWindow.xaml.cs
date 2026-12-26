using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using AiUsageTray.ViewModels;

namespace AiUsageTray.Views;

public partial class UsageFlyoutWindow : Window
{
    private const int DwmwaWindowCornerPreference = 33;
    private const int DwmwaBorderColor = 34;
    private const int DwmwcpDoNotRound = 1;
    private const uint DwmwaColorNone = 0xFFFFFFFE;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref int attrValue, int attrSize);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(nint hwnd, int attr, ref uint attrValue, int attrSize);

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(nint hWnd);

    private long _lastShownTicks;
    private long _lastDeactivatedTicks;

    public bool WasRecentlyDeactivated => Environment.TickCount64 - _lastDeactivatedTicks < 250;

    public event Action? RefreshRequested;
    public event Action? SettingsRequested;

    public UsageFlyoutWindow(FlyoutViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        SizeChanged += (_, _) =>
        {
            if (IsVisible)
            {
                PositionNearTray();
            }
        };
        SourceInitialized += (_, _) =>
        {
            var hwnd = new WindowInteropHelper(this).Handle;
            if (hwnd == 0) return;
            int cornerPref = DwmwcpDoNotRound;
            uint borderNone = DwmwaColorNone;
            DwmSetWindowAttribute(hwnd, DwmwaWindowCornerPreference, ref cornerPref, sizeof(int));
            DwmSetWindowAttribute(hwnd, DwmwaBorderColor, ref borderNone, sizeof(uint));
        };
    }

    private void PositionNearTray()
    {
        var workArea = SystemParameters.WorkArea;
        double w = ActualWidth > 0 ? ActualWidth : (double.IsNaN(Width) ? DesiredSize.Width : Width);
        double h = ActualHeight > 0 ? ActualHeight : DesiredSize.Height;
        Left = Math.Max(workArea.Left + 8, workArea.Right - w - 8);
        Top = Math.Max(workArea.Top + 8, workArea.Bottom - h - 8);
    }

    public void ShowNearTray()
    {
        if (ActualHeight == 0)
        {
            Measure(new Size(double.IsNaN(Width) ? double.PositiveInfinity : Width, MaxHeight));
        }

        _lastShownTicks = Environment.TickCount64;
        PositionNearTray();
        Show();
        UpdateLayout();
        PositionNearTray();
        BringToForeground();

        // When opened from the Windows 11 overflow tray ("Show hidden icons"),
        // Explorer closes the overflow popup after MouseUp and can briefly steal focus.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ApplicationIdle, () =>
        {
            if (IsVisible)
            {
                BringToForeground();
            }
        });
    }

    private void BringToForeground()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != 0)
        {
            SetForegroundWindow(hwnd);
        }
        Activate();
    }

    private void Window_Deactivated(object? sender, EventArgs e)
    {
        if (Environment.TickCount64 - _lastShownTicks < 300)
        {
            return;
        }

        _lastDeactivatedTicks = Environment.TickCount64;
        Hide();
    }

    private void Refresh_Click(object sender, RoutedEventArgs e)
    {
        RefreshRequested?.Invoke();
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        Hide();
        SettingsRequested?.Invoke();
    }
}
