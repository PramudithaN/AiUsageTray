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
            var (primaryBucket, secondaryBuckets) = SplitBuckets(p);
            bool hasBar = primaryBucket is not null || p.UsedPercentage.HasValue;

            h += 20; // title row
            if (hasBar) h += 10; // bar
            h += 18; // summary + reset
            h += secondaryBuckets.Count * 24; // clean pill per secondary/weekly bucket
            if (!string.IsNullOrWhiteSpace(p.ErrorMessage)) h += 16;
            h += i < providers.Count - 1 ? 14 : 6; // divider / bottom pad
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
                    var (primaryBucket, secondaryBuckets) = SplitBuckets(p);
                    double? barUsedPct = primaryBucket?.UsedPercentage ?? p.UsedPercentage;
                    bool isPrimaryExhausted = barUsedPct is >= 100;
                    bool isAnyExhausted = isPrimaryExhausted
                        || p.UsedPercentage is >= 100
                        || p.Buckets.Any(b => b.UsedPercentage >= 100);

                    Color dotColor = isAnyExhausted
                        ? Color.FromArgb(90, 255, 255, 255)
                        : GetProviderBaseColor(p.Id);
                    Color barColor = isAnyExhausted
                        ? Color.FromArgb(64, 255, 255, 255)
                        : GetSeverityColor(barUsedPct, dotColor);

                    // Dot + DisplayName (+ PlanName)
                    float dotSize = 7f * scale;
                    using (var dotBrush = new SolidBrush(dotColor))
                    {
                        g.FillEllipse(dotBrush, padX, y + 5f * scale, dotSize, dotSize);
                    }

                    string headerLeft = string.IsNullOrWhiteSpace(p.PlanName)
                        ? p.DisplayName
                        : $"{p.DisplayName} · {p.PlanName}";
                    Color titleColor = isAnyExhausted
                        ? Color.FromArgb(115, 255, 255, 255)
                        : Color.FromArgb(245, 255, 255, 255);
                    using (var titleBrush = new SolidBrush(titleColor))
                    {
                        g.DrawString(headerLeft, nameFont, titleBrush, padX + dotSize + 7f * scale, y);
                    }

                    string pctText = FormatPercentage(barUsedPct, p.ShowRemaining, primaryBucket is not null ? primaryBucket.Label : null, p.Status);
                    Color pctColor = isPrimaryExhausted
                        ? Color.FromArgb(255, 255, 90, 78)
                        : isAnyExhausted
                            ? Color.FromArgb(115, 255, 255, 255)
                            : GetSeverityTextColor(barUsedPct, Color.FromArgb(245, 255, 255, 255));
                    using (var pctBrush = new SolidBrush(pctColor))
                    {
                        var pctSize = g.MeasureString(pctText, nameFont);
                        g.DrawString(pctText, nameFont, pctBrush, w - padX - pctSize.Width, y);
                    }

                    y += (int)Math.Round(20 * scale);

                    // Main Progress bar (always 5h when available; grayed when quota is finished)
                    if (barUsedPct.HasValue)
                    {
                        int barW = w - padX * 2;
                        int barH = Math.Max(4, (int)Math.Round(4 * scale));
                        double displayPct = p.ShowRemaining
                            ? Math.Clamp(100.0 - barUsedPct.Value, 0, 100)
                            : Math.Clamp(barUsedPct.Value, 0, 100);

                        Color trackColor = isAnyExhausted
                            ? Color.FromArgb(22, 255, 255, 255)
                            : Color.FromArgb(34, 255, 255, 255);
                        using (var trackBrush = new SolidBrush(trackColor))
                        {
                            FillRoundedRect(g, trackBrush, padX, y, barW, barH, barH / 2f);
                        }

                        int fillW = displayPct > 0 ? Math.Max(barH, (int)Math.Round(barW * (displayPct / 100.0))) : 0;
                        if (fillW > 0)
                        {
                            using var fillBrush = new SolidBrush(barColor);
                            FillRoundedRect(g, fillBrush, padX, y, fillW, barH, barH / 2f);
                        }
                        y += barH + (int)Math.Round(6 * scale);
                    }

                    // Primary Summary + Reset
                    string leftSummary;
                    string rightReset;
                    if (primaryBucket is not null)
                    {
                        leftSummary = isPrimaryExhausted
                            ? $"{primaryBucket.Label} limit reached"
                            : $"{primaryBucket.Label} window";
                        rightReset = FormatResetText(primaryBucket.ResetsAt) is { Length: > 0 } r ? r : "Ready";
                    }
                    else
                    {
                        leftSummary = p.SummaryDisplay;
                        rightReset = p.ResetDisplay;
                    }

                    Color subLeftColor = isPrimaryExhausted || barUsedPct is >= 90
                        ? Color.FromArgb(255, 255, 90, 78)
                        : isAnyExhausted
                            ? Color.FromArgb(100, 255, 255, 255)
                            : Color.FromArgb(155, 255, 255, 255);
                    Color subRightColor = isPrimaryExhausted || barUsedPct is >= 90
                        ? Color.FromArgb(255, 255, 90, 78)
                        : isAnyExhausted
                            ? Color.FromArgb(100, 255, 255, 255)
                            : Color.FromArgb(130, 255, 255, 255);

                    using (var leftBrush = new SolidBrush(subLeftColor))
                    {
                        g.DrawString(leftSummary, smallFont, leftBrush, padX, y);
                    }
                    if (!string.IsNullOrWhiteSpace(rightReset))
                    {
                        using var rightBrush = new SolidBrush(subRightColor);
                        var resetSize = g.MeasureString(rightReset, smallFont);
                        g.DrawString(rightReset, smallFont, rightBrush, w - padX - resetSize.Width, y);
                    }
                    y += (int)Math.Round(17 * scale);

                    // Secondary / Weekly limits in clean rounded pills
                    foreach (var b in secondaryBuckets)
                    {
                        int pillH = (int)Math.Round(21 * scale);
                        int pillW = w - padX * 2;
                        double bUsed = b.UsedPercentage;
                        double bVal = p.ShowRemaining ? Math.Clamp(100.0 - bUsed, 0, 100) : Math.Clamp(bUsed, 0, 100);

                        Color pillBg = bUsed >= 100
                            ? Color.FromArgb(10, 255, 255, 255)
                            : bUsed >= 70
                                ? Color.FromArgb(24, 245, 158, 11)
                                : Color.FromArgb(12, 255, 255, 255);
                        Color pillText = bUsed >= 90
                            ? Color.FromArgb(255, 255, 107, 96)
                            : bUsed >= 70
                                ? Color.FromArgb(255, 251, 191, 36)
                                : isAnyExhausted
                                    ? Color.FromArgb(135, 255, 255, 255)
                                    : Color.FromArgb(185, 255, 255, 255);

                        using (var pillBrush = new SolidBrush(pillBg))
                        {
                            FillRoundedRect(g, pillBrush, padX, y, pillW, pillH, 6f * scale);
                        }

                        string labelTitle = FormatBucketTitle(b.Label);
                        string valText = p.ShowRemaining
                            ? (bUsed >= 100 ? $"{labelTitle}: 0% left (limit reached)" : $"{labelTitle}: {bVal:0}% left")
                            : (bUsed >= 100 ? $"{labelTitle}: 100% used (limit reached)" : $"{labelTitle}: {bVal:0}% used");
                        string bReset = FormatResetText(b.ResetsAt);

                        using (var textBrush = new SolidBrush(pillText))
                        {
                            float textY = y + (pillH - smallFont.Height) / 2f;
                            g.DrawString(valText, smallFont, textBrush, padX + 8f * scale, textY);
                            if (!string.IsNullOrWhiteSpace(bReset))
                            {
                                var rSize = g.MeasureString(bReset, smallFont);
                                g.DrawString(bReset, smallFont, textBrush, w - padX - 8f * scale - rSize.Width, textY);
                            }
                        }

                        y += pillH + (int)Math.Round(4 * scale);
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
                        y += (int)Math.Round(9 * scale);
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

    private static (QuotaBucket? Primary, List<QuotaBucket> Secondary) SplitBuckets(ProviderUsage p)
    {
        if (p.Buckets.Count <= 1) return (null, []);

        var primary = p.Buckets.FirstOrDefault(b => b.Label.Equals("5h", StringComparison.OrdinalIgnoreCase))
            ?? p.Buckets[0];
        var secondary = p.Buckets.Where(b => !ReferenceEquals(b, primary)).ToList();
        return (primary, secondary);
    }

    private static string FormatPercentage(double? usedPct, bool showRemaining, string? bucketLabel, ProviderStatus status)
    {
        if (!usedPct.HasValue)
        {
            return status == ProviderStatus.NotConfigured ? "—" : "Active";
        }
        double val = showRemaining ? Math.Clamp(100.0 - usedPct.Value, 0, 100) : Math.Clamp(usedPct.Value, 0, 100);
        string suffix = showRemaining ? "% left" : "%";
        return string.IsNullOrWhiteSpace(bucketLabel) ? $"{val:0}{suffix}" : $"{val:0}{suffix} ({bucketLabel})";
    }

    private static string FormatBucketTitle(string label) => label.Equals("weekly", StringComparison.OrdinalIgnoreCase)
        ? "Weekly"
        : label;

    private static string FormatResetText(DateTimeOffset? resetsAt)
    {
        if (resetsAt is null) return string.Empty;
        var diff = resetsAt.Value - DateTimeOffset.Now;
        if (diff <= TimeSpan.Zero) return "Resets soon";
        if (diff.TotalHours < 1) return $"Resets in {Math.Max(1, (int)diff.TotalMinutes)}m";
        if (diff.TotalDays < 1) return $"Resets in {(int)diff.TotalHours}h {diff.Minutes}m";
        return $"Resets {resetsAt.Value.LocalDateTime:MMM d}";
    }

    private static void DrawRoundedRect(Graphics g, Pen pen, float x, float y, float w, float h, float r)
    {
        float d = Math.Min(r * 2, Math.Min(w, h));
        if (d <= 0.5f)
        {
            g.DrawRectangle(pen, x, y, w, h);
            return;
        }
        using var path = new GraphicsPath();
        path.AddArc(x, y, d, d, 180, 90);
        path.AddArc(x + w - d, y, d, d, 270, 90);
        path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        path.AddArc(x, y + h - d, d, d, 90, 90);
        path.CloseFigure();
        g.DrawPath(pen, path);
    }

    private static Color GetProviderBaseColor(string id) => id switch
    {
        "claude" or "antigravity-claude" => Color.FromArgb(255, 217, 119, 87),
        "cursor" => Color.FromArgb(255, 167, 139, 250),
        "copilot" => Color.FromArgb(255, 56, 189, 248),
        "codex" => Color.FromArgb(255, 34, 197, 94),
        _ => Color.FromArgb(255, 108, 182, 255)
    };

    private static Color GetSeverityColor(double? usedPct, Color baseColor) => usedPct switch
    {
        >= 90 => Color.FromArgb(255, 255, 90, 78),
        >= 70 => Color.FromArgb(255, 245, 158, 11),
        _ => baseColor
    };

    private static Color GetSeverityTextColor(double? usedPct, Color normalColor) => usedPct switch
    {
        >= 90 => Color.FromArgb(255, 255, 90, 78),
        >= 70 => Color.FromArgb(255, 245, 158, 11),
        _ => normalColor
    };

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
