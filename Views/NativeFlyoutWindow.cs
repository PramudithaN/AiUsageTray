using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using AiUsageTray.Models;
using AiUsageTray.Services;
using AiUsageTray.ViewModels;

namespace AiUsageTray.Views;

public sealed class NativeFlyoutWindow : IDisposable
{
    private const int LogicalWidth = 356;
    private const int MaxLogicalHeight = 560;

    private readonly FlyoutViewModel _viewModel;
    private readonly Win32Interop.WndProcDelegate _wndProc;
    private readonly nint _hwnd;

    private Rectangle _refreshBtnRect;
    private Rectangle _settingsBtnRect;
    private bool _hoverRefresh;
    private bool _hoverSettings;
    private bool _trackingMouse;
    private long _lastShownTicks;
    private long _lastDeactivatedTicks;
    private bool _disposed;

    public bool IsVisible => _hwnd != 0 && Win32Interop.IsWindowVisible(_hwnd);
    public bool WasRecentlyDeactivated => Environment.TickCount64 - _lastDeactivatedTicks < 250;

    public event Action? RefreshRequested;
    public event Action? SettingsRequested;

    public NativeFlyoutWindow(FlyoutViewModel viewModel)
    {
        _viewModel = viewModel;
        _wndProc = WndProc;
        _viewModel.PropertyChanged += (_, _) => Invalidate();
        _viewModel.Providers.CollectionChanged += (_, _) =>
        {
            if (IsVisible)
            {
                ResizeAndPosition();
            }
            Invalidate();
        };

        nint hInstance = Win32Interop.GetModuleHandleW(null);
        const string className = "AiUsageTray_FlyoutWindow";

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
                    lpszClassName = cls
                };
                Win32Interop.RegisterClassExW(wc);
            }
        }

        _hwnd = Win32Interop.CreateWindowExW(
            Win32Interop.WsExTopMost | Win32Interop.WsExToolWindow,
            className,
            "AI Usage",
            Win32Interop.WsPopup,
            0, 0, LogicalWidth, 200,
            0, 0, hInstance, 0);

        if (_hwnd != 0)
        {
            int dark = 1;
            int corner = Win32Interop.DwmwcpRound;
            uint border = 0x002B2724;
            Win32Interop.DwmSetWindowAttribute(_hwnd, Win32Interop.DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
            Win32Interop.DwmSetWindowAttribute(_hwnd, Win32Interop.DwmwaWindowCornerPreference, ref corner, sizeof(int));
            Win32Interop.DwmSetWindowAttribute(_hwnd, Win32Interop.DwmwaBorderColor, ref border, sizeof(uint));
        }
    }

    public void ShowNearTray()
    {
        if (_hwnd == 0) return;
        _lastShownTicks = Environment.TickCount64;
        ResizeAndPosition();
        Win32Interop.ShowWindow(_hwnd, Win32Interop.SwShow);
        Win32Interop.SetForegroundWindow(_hwnd);
        Invalidate();
    }

    public void Hide()
    {
        if (_hwnd == 0) return;
        Win32Interop.ShowWindow(_hwnd, Win32Interop.SwHide);
    }

    private void Invalidate()
    {
        if (_hwnd != 0 && IsVisible)
        {
            Win32Interop.InvalidateRect(_hwnd, 0, false);
        }
    }

    private float GetScale()
    {
        uint dpi = _hwnd != 0 ? Win32Interop.GetDpiForWindow(_hwnd) : 96;
        return dpi > 0 ? dpi / 96f : 1f;
    }

    private void ResizeAndPosition()
    {
        if (_hwnd == 0) return;
        float scale = GetScale();
        int width = (int)Math.Round(LogicalWidth * scale);
        int logicalH = MeasureLogicalHeight();
        int height = (int)Math.Round(Math.Min(MaxLogicalHeight, logicalH) * scale);

        Win32Interop.SystemParametersInfoW(Win32Interop.SpiGetWorkArea, 0, out var workArea, 0);
        int margin = (int)Math.Round(10 * scale);
        int x = Math.Max(workArea.Left + margin, workArea.Right - width - margin);
        int y = Math.Max(workArea.Top + margin, workArea.Bottom - height - margin);

        Win32Interop.SetWindowPos(_hwnd, 0, x, y, width, height, Win32Interop.SwpNoZOrder);
    }

    private int MeasureLogicalHeight()
    {
        int h = 44; // Header
        var providers = _viewModel.Providers;
        if (providers.Count == 0)
        {
            return h + 76;
        }

        for (int i = 0; i < providers.Count; i++)
        {
            var p = providers[i];
            h += 14; // top pad + title row
            if (p.UsedPercentage.HasValue) h += 10; // bar
            h += 18; // summary + reset
            if (p.Buckets.Count > 1) h += p.Buckets.Count * 15;
            if (!string.IsNullOrWhiteSpace(p.ErrorMessage)) h += 16;
            h += 10; // bottom pad
        }
        return h + 8;
    }

    private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
    {
        switch (msg)
        {
            case Win32Interop.WmEraseBkgnd:
                return 1;

            case Win32Interop.WmPaint:
                OnPaint(hWnd);
                return 0;

            case Win32Interop.WmMouseMove:
            {
                if (!_trackingMouse)
                {
                    var tme = new Win32Interop.TRACKMOUSEEVENT
                    {
                        cbSize = (uint)Marshal.SizeOf<Win32Interop.TRACKMOUSEEVENT>(),
                        dwFlags = Win32Interop.TmeLeave,
                        hwndTrack = hWnd
                    };
                    Win32Interop.TrackMouseEvent(ref tme);
                    _trackingMouse = true;
                }

                var pt = ExtractPoint(lParam);
                bool hr = _refreshBtnRect.Contains(pt);
                bool hs = _settingsBtnRect.Contains(pt);
                if (hr != _hoverRefresh || hs != _hoverSettings)
                {
                    _hoverRefresh = hr;
                    _hoverSettings = hs;
                    Invalidate();
                }
                Win32Interop.SetCursor(Win32Interop.LoadCursorW(0, (hr || hs) ? Win32Interop.IdcHand : Win32Interop.IdcArrow));
                return 0;
            }

            case Win32Interop.WmMouseLeave:
                _trackingMouse = false;
                if (_hoverRefresh || _hoverSettings)
                {
                    _hoverRefresh = false;
                    _hoverSettings = false;
                    Invalidate();
                }
                return 0;

            case Win32Interop.WmLButtonUp:
            {
                var pt = ExtractPoint(lParam);
                if (_refreshBtnRect.Contains(pt))
                {
                    RefreshRequested?.Invoke();
                }
                else if (_settingsBtnRect.Contains(pt))
                {
                    Hide();
                    SettingsRequested?.Invoke();
                }
                return 0;
            }

            case Win32Interop.WmActivate:
            {
                int state = (int)(wParam.ToInt64() & 0xFFFF);
                if (state == Win32Interop.WaInactive && Environment.TickCount64 - _lastShownTicks >= 300)
                {
                    _lastDeactivatedTicks = Environment.TickCount64;
                    Hide();
                }
                return 0;
            }
        }

        return Win32Interop.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private static Point ExtractPoint(nint lParam)
    {
        long v = lParam.ToInt64();
        int x = (short)(v & 0xFFFF);
        int y = (short)((v >> 16) & 0xFFFF);
        return new Point(x, y);
    }

    private void OnPaint(nint hWnd)
    {
        nint hdc = Win32Interop.BeginPaint(hWnd, out var ps);
        try
        {
            Win32Interop.GetClientRect(hWnd, out var rc);
            int w = Math.Max(1, rc.Right - rc.Left);
            int h = Math.Max(1, rc.Bottom - rc.Top);
            float scale = GetScale();

            using var buffer = new Bitmap(w, h);
            using var g = Graphics.FromImage(buffer);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.Clear(Color.FromArgb(255, 11, 12, 15));

            using (var borderPen = new Pen(Color.FromArgb(40, 255, 255, 255), 1f))
            {
                g.DrawRectangle(borderPen, 0, 0, w - 1, h - 1);
            }

            using var titleFont = new Font("Segoe UI", 10.5f, FontStyle.Bold);
            using var nameFont = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            using var smallFont = new Font("Segoe UI", 8.2f, FontStyle.Regular);
            using var iconFont = new Font("Segoe UI Symbol", 9.5f, FontStyle.Regular);

            using var primaryBrush = new SolidBrush(Color.FromArgb(245, 255, 255, 255));
            using var mutedBrush = new SolidBrush(Color.FromArgb(145, 255, 255, 255));
            using var subtleBrush = new SolidBrush(Color.FromArgb(110, 255, 255, 255));
            using var dividerPen = new Pen(Color.FromArgb(22, 255, 255, 255), 1f);

            int padX = (int)Math.Round(16 * scale);
            int y = (int)Math.Round(12 * scale);

            // Header
            g.DrawString("AI usage", titleFont, primaryBrush, padX, y);

            int btnSize = (int)Math.Round(22 * scale);
            int settingsX = w - padX - btnSize;
            int refreshX = settingsX - btnSize - (int)Math.Round(4 * scale);
            int btnY = y - (int)Math.Round(1 * scale);

            _refreshBtnRect = new Rectangle(refreshX, btnY, btnSize, btnSize);
            _settingsBtnRect = new Rectangle(settingsX, btnY, btnSize, btnSize);

            DrawIconButton(g, _refreshBtnRect, "↻", iconFont, _hoverRefresh, scale);
            DrawIconButton(g, _settingsBtnRect, "⚙", iconFont, _hoverSettings, scale);

            string statusText = _viewModel.IsRefreshing ? "Refreshing..." : _viewModel.LastUpdatedText;
            var statusSize = g.MeasureString(statusText, smallFont);
            g.DrawString(statusText, smallFont, mutedBrush, refreshX - statusSize.Width - (int)Math.Round(6 * scale), y + (int)Math.Round(2 * scale));

            y += (int)Math.Round(28 * scale);
            g.DrawLine(dividerPen, padX, y, w - padX, y);
            y += (int)Math.Round(10 * scale);

            var providers = _viewModel.Providers;
            if (providers.Count == 0)
            {
                var emptyRect = new RectangleF(padX, y + 4 * scale, w - padX * 2, 56 * scale);
                g.DrawString(
                    "No active AI usage detected yet.\nClick ⚙ Settings to sign in to Copilot or run Claude / Codex / Gemini.",
                    smallFont, mutedBrush, emptyRect);
            }
            else
            {
                for (int i = 0; i < providers.Count; i++)
                {
                    var p = providers[i];
                    Color accent = GetProviderAccent(p);

                    // Dot + DisplayName (+ PlanName)
                    float dotSize = 7f * scale;
                    using (var dotBrush = new SolidBrush(accent))
                    {
                        g.FillEllipse(dotBrush, padX, y + 5f * scale, dotSize, dotSize);
                    }

                    string headerLeft = string.IsNullOrWhiteSpace(p.PlanName)
                        ? p.DisplayName
                        : $"{p.DisplayName} · {p.PlanName}";
                    g.DrawString(headerLeft, nameFont, primaryBrush, padX + dotSize + 7f * scale, y);

                    string pctText = p.PercentageDisplay;
                    var pctSize = g.MeasureString(pctText, nameFont);
                    g.DrawString(pctText, nameFont, primaryBrush, w - padX - pctSize.Width, y);

                    y += (int)Math.Round(20 * scale);

                    // Progress bar
                    if (p.UsedPercentage.HasValue)
                    {
                        int barW = w - padX * 2;
                        int barH = Math.Max(3, (int)Math.Round(4 * scale));
                        using (var trackBrush = new SolidBrush(Color.FromArgb(38, 255, 255, 255)))
                        {
                            FillRoundedRect(g, trackBrush, padX, y, barW, barH, barH / 2f);
                        }

                        double displayPct = p.ShowRemaining
                            ? Math.Clamp(100.0 - p.UsedPercentage.Value, 0, 100)
                            : Math.Clamp(p.UsedPercentage.Value, 0, 100);
                        int fillW = Math.Max(displayPct > 0 ? barH : 0, (int)Math.Round(barW * (displayPct / 100.0)));
                        if (fillW > 0)
                        {
                            using var fillBrush = new SolidBrush(accent);
                            FillRoundedRect(g, fillBrush, padX, y, fillW, barH, barH / 2f);
                        }
                        y += barH + (int)Math.Round(6 * scale);
                    }

                    // Summary + Reset
                    string summary = p.SummaryDisplay;
                    g.DrawString(summary, smallFont, mutedBrush, padX, y);
                    if (!string.IsNullOrWhiteSpace(p.ResetDisplay))
                    {
                        var resetSize = g.MeasureString(p.ResetDisplay, smallFont);
                        g.DrawString(p.ResetDisplay, smallFont, subtleBrush, w - padX - resetSize.Width, y);
                    }
                    y += (int)Math.Round(16 * scale);

                    if (p.Buckets.Count > 1)
                    {
                        foreach (var b in p.Buckets)
                        {
                            double bPct = p.ShowRemaining ? Math.Clamp(100.0 - b.UsedPercentage, 0, 100) : b.UsedPercentage;
                            string line = $"  {b.Label}: {bPct:0}%";
                            g.DrawString(line, smallFont, subtleBrush, padX, y);
                            y += (int)Math.Round(14 * scale);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(p.ErrorMessage))
                    {
                        using var errBrush = new SolidBrush(Color.FromArgb(255, 255, 90, 78));
                        g.DrawString(p.ErrorMessage, smallFont, errBrush, new RectangleF(padX, y, w - padX * 2, 16 * scale));
                        y += (int)Math.Round(15 * scale);
                    }

                    if (i < providers.Count - 1)
                    {
                        y += (int)Math.Round(4 * scale);
                        g.DrawLine(dividerPen, padX, y, w - padX, y);
                        y += (int)Math.Round(8 * scale);
                    }
                }
            }

            using var screenG = Graphics.FromHdc(hdc);
            screenG.DrawImageUnscaled(buffer, 0, 0);
        }
        finally
        {
            Win32Interop.EndPaint(hWnd, ps);
        }
    }

    private static void DrawIconButton(Graphics g, Rectangle rect, string glyph, Font font, bool hovered, float scale)
    {
        if (hovered)
        {
            using var hoverBrush = new SolidBrush(Color.FromArgb(28, 255, 255, 255));
            FillRoundedRect(g, hoverBrush, rect.X, rect.Y, rect.Width, rect.Height, 5f * scale);
        }

        using var brush = new SolidBrush(hovered ? Color.White : Color.FromArgb(140, 255, 255, 255));
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(glyph, font, brush, rect, sf);
    }

    private static void FillRoundedRect(Graphics g, Brush brush, float x, float y, float w, float h, float r)
    {
        float d = Math.Min(r * 2, Math.Min(w, h));
        if (d <= 0.5f)
        {
            g.FillRectangle(brush, x, y, w, h);
            return;
        }
        using var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        g.FillPath(brush, path);
    }

    private static Color GetProviderAccent(ProviderUsage p)
    {
        if (p.Status is ProviderStatus.Critical or ProviderStatus.Error) return Color.FromArgb(255, 255, 90, 78);
        if (p.Status == ProviderStatus.Warning) return Color.FromArgb(255, 245, 158, 11);
        return p.Id switch
        {
            "claude" or "antigravity-claude" => Color.FromArgb(255, 217, 119, 87),
            "cursor" => Color.FromArgb(255, 167, 139, 250),
            "copilot" => Color.FromArgb(255, 56, 189, 248),
            "codex" => Color.FromArgb(255, 34, 197, 94),
            _ => Color.FromArgb(255, 108, 182, 255)
        };
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_hwnd != 0)
        {
            Win32Interop.DestroyWindow(_hwnd);
        }
    }
}
