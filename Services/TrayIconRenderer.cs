using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace AiUsageTray.Services;

public static partial class TrayIconRenderer
{
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int nIndex);

    private const int SmCxSmIcon = 49;
    private static nint _lastIconHandle;
    private static Icon? _lastIcon;
    private static (bool IsBar, int Size, string? ProviderId, int? RoundedPct, int SeverityTier) _lastIconKey;

    private static int GetSeverityTier(double? severity) => severity switch
    {
        >= 90 => 2,
        >= 70 => 1,
        _ => 0
    };

    private static Icon CacheIcon(Bitmap bitmap, (bool IsBar, int Size, string? ProviderId, int? RoundedPct, int SeverityTier) key)
    {
        nint hIcon = bitmap.GetHicon();
        if (_lastIconHandle != 0)
        {
            _lastIcon?.Dispose();
            DestroyIcon(_lastIconHandle);
        }
        _lastIconHandle = hIcon;
        _lastIcon = Icon.FromHandle(hIcon);
        _lastIconKey = key;
        return _lastIcon;
    }

    public static Icon CreateLogoWithBarIcon(string? providerId, double? displayPercent, double? usedPercentForColor = null)
    {
        usedPercentForColor ??= displayPercent;
        int size = Math.Clamp(GetSystemMetrics(SmCxSmIcon), 16, 64);
        int? roundedPct = displayPercent.HasValue ? (int)Math.Round(Math.Clamp(displayPercent.Value, 0, 100)) : null;
        var key = (true, size, providerId, roundedPct, GetSeverityTier(usedPercentForColor ?? displayPercent));
        if (_lastIcon is not null && _lastIconKey == key)
        {
            return _lastIcon;
        }

        int scale = Math.Max(1, size / 16);

        using var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);

        int barH = Math.Max(2, 2 * scale);
        int barY = size - barH - scale;
        int barX = scale;
        int barW = size - scale * 2;

        // Upper area: crisp centered provider logo (larger, with 1-2px breathing room above bar)
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color accentColor = GetProviderColor(providerId);
        float logoCenterY = (barY - scale) / 2f;
        float logoRadius = Math.Min(size * 0.27f, (barY - scale) * 0.41f);
        DrawProviderLogoAt(g, providerId, accentColor, size / 2f, logoCenterY, logoRadius);

        // Bottom: sharp pixel-aligned progress bar
        g.SmoothingMode = SmoothingMode.None;
        using (var trackBrush = new SolidBrush(Color.FromArgb(190, 51, 65, 85)))
        {
            g.FillRectangle(trackBrush, barX, barY, barW, barH);
        }

        if (displayPercent.HasValue)
        {
            double pct = Math.Clamp(displayPercent.Value, 0, 100);
            double severity = usedPercentForColor ?? pct;
            Color barColor = severity switch
            {
                >= 90 => Color.FromArgb(255, 239, 68, 68),
                >= 70 => Color.FromArgb(255, 245, 158, 11),
                _ => accentColor
            };
            int fillW = Math.Max(pct > 0 ? scale : 0, (int)Math.Round(barW * (pct / 100.0)));
            if (fillW > 0)
            {
                using var fillBrush = new SolidBrush(barColor);
                g.FillRectangle(fillBrush, barX, barY, fillW, barH);
            }
        }
        else
        {
            using var idleBrush = new SolidBrush(accentColor);
            g.FillRectangle(idleBrush, barX, barY, barW, barH);
        }

        return CacheIcon(bitmap, key);
    }

    public static Icon CreateRingIcon(string? providerId, double? displayPercent, double? usedPercentForColor = null, int size = 64)
    {
        usedPercentForColor ??= displayPercent;
        int? roundedPct = displayPercent.HasValue ? (int)Math.Round(Math.Clamp(displayPercent.Value, 0, 100)) : null;
        var key = (false, size, providerId, roundedPct, GetSeverityTier(usedPercentForColor ?? displayPercent));
        if (_lastIcon is not null && _lastIconKey == key)
        {
            return _lastIcon;
        }

        using var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.Clear(Color.Transparent);

        // Dark circular backdrop
        float pad = 2f;
        using (var bgBrush = new SolidBrush(Color.FromArgb(240, 16, 20, 28)))
        {
            g.FillEllipse(bgBrush, pad, pad, size - pad * 2f, size - pad * 2f);
        }

        float stroke = Math.Max(4.5f, size / 8.5f);
        float margin = stroke / 2f + 4f;
        var rect = new RectangleF(margin, margin, size - margin * 2f, size - margin * 2f);

        // Track ring
        using (var trackPen = new Pen(Color.FromArgb(130, 100, 116, 139), stroke))
        {
            g.DrawEllipse(trackPen, rect);
        }

        Color accentColor = GetProviderColor(providerId);
        if (displayPercent is null)
        {
            using var idlePen = new Pen(accentColor, stroke);
            g.DrawEllipse(idlePen, rect);
        }
        else
        {
            double pct = Math.Clamp(displayPercent.Value, 0, 100);
            double severity = usedPercentForColor ?? pct;
            Color ringColor = severity switch
            {
                >= 90 => Color.FromArgb(255, 239, 68, 68),
                >= 70 => Color.FromArgb(255, 245, 158, 11),
                _ => accentColor
            };

            float sweep = (float)(360.0 * (pct / 100.0));
            if (sweep < 6f && pct > 0) sweep = 6f;
            if (sweep > 0.5f)
            {
                using var progressPen = new Pen(ringColor, stroke)
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                g.DrawArc(progressPen, rect, -90f, sweep);
            }
        }

        // Draw dynamic provider logo in the center
        DrawProviderLogo(g, providerId, accentColor, size);

        return CacheIcon(bitmap, key);
    }

    private static Color GetProviderColor(string? providerId) => providerId switch
    {
        "claude" or "antigravity-claude" => Color.FromArgb(255, 217, 119, 87),   // Claude coral/orange
        "gemini" => Color.FromArgb(255, 96, 165, 250),   // Gemini/Antigravity blue
        "cursor" => Color.FromArgb(255, 167, 139, 250),  // Cursor purple
        "copilot" => Color.FromArgb(255, 56, 189, 248),  // Copilot cyan
        "codex" => Color.FromArgb(255, 34, 197, 94),     // Codex/OpenAI green
        _ => Color.FromArgb(255, 96, 165, 250)
    };

    private static void DrawProviderLogo(Graphics g, string? providerId, Color color, int size) =>
        DrawProviderLogoAt(g, providerId, color, size / 2f, size / 2f, size * 0.23f);

    internal static void DrawProviderLogoAt(Graphics g, string? providerId, Color color, float cx, float cy, float r)
    {
        using var brush = new SolidBrush(color);

        switch (providerId)
        {
            case "claude":
            case "antigravity-claude":
            {
                // Official Claude 12-spoke organic starburst
                using var pen = new Pen(color, Math.Max(1.3f, r * 0.24f))
                {
                    StartCap = LineCap.Round,
                    EndCap = LineCap.Round
                };
                for (int i = 0; i < 12; i++)
                {
                    double angle = i * (Math.PI * 2.0 / 12.0) - 0.15;
                    float len = (i % 2 == 0) ? r * 1.1f : r * 0.85f;
                    g.DrawLine(pen,
                        cx + (float)Math.Cos(angle) * (r * 0.18f),
                        cy + (float)Math.Sin(angle) * (r * 0.18f),
                        cx + (float)Math.Cos(angle) * len,
                        cy + (float)Math.Sin(angle) * len);
                }
                g.FillEllipse(brush, cx - r * 0.35f, cy - r * 0.35f, r * 0.7f, r * 0.7f);
                break;
            }
            case "cursor":
            {
                // Isometric 3D cube
                var pts = new PointF[6];
                for (int i = 0; i < 6; i++)
                {
                    double angle = i * Math.PI / 3.0 - Math.PI / 2.0;
                    pts[i] = new PointF(cx + (float)Math.Cos(angle) * r, cy + (float)Math.Sin(angle) * r);
                }
                g.FillPolygon(brush, pts);
                using var innerPen = new Pen(Color.FromArgb(220, 16, 20, 28), Math.Max(1f, r * 0.16f));
                g.DrawLine(innerPen, cx, cy, pts[0].X, pts[0].Y);
                g.DrawLine(innerPen, cx, cy, pts[2].X, pts[2].Y);
                g.DrawLine(innerPen, cx, cy, pts[4].X, pts[4].Y);
                break;
            }
            case "copilot":
            {
                // Copilot visor helmet (always white for high contrast inside the ring/bar)
                using var whiteBrush = new SolidBrush(Color.White);
                var rect = new RectangleF(cx - r * 0.95f, cy - r * 0.7f, r * 1.9f, r * 1.35f);
                g.FillEllipse(whiteBrush, rect);
                using var eyeBrush = new SolidBrush(Color.FromArgb(240, 16, 20, 28));
                float ew = Math.Max(1.5f, r * 0.28f);
                g.FillEllipse(eyeBrush, cx - r * 0.45f, cy - ew * 0.5f, ew, ew * 1.2f);
                g.FillEllipse(eyeBrush, cx + r * 0.45f - ew, cy - ew * 0.5f, ew, ew * 1.2f);
                break;
            }
            case "codex":
            {
                // OpenAI 6-petal knot
                using var pen = new Pen(color, Math.Max(1.2f, r * 0.22f));
                for (int i = 0; i < 6; i++)
                {
                    double a = i * Math.PI / 3.0;
                    float px = cx + (float)Math.Cos(a) * (r * 0.42f);
                    float py = cy + (float)Math.Sin(a) * (r * 0.42f);
                    g.DrawEllipse(pen, px - r * 0.48f, py - r * 0.48f, r * 0.96f, r * 0.96f);
                }
                break;
            }
            default:
            {
                // Official Google 4-color Gemini star (Red top, Yellow left, Green bottom, Blue right/center)
                float s = r * 1.15f;
                float c = s * 0.552f;
                using var path = new GraphicsPath();
                path.AddBezier(cx, cy - s, cx, cy - s + c, cx + s - c, cy, cx + s, cy);
                path.AddBezier(cx + s, cy, cx + s - c, cy, cx, cy + s - c, cx, cy + s);
                path.AddBezier(cx, cy + s, cx, cy + s - c, cx - s + c, cy, cx - s, cy);
                path.AddBezier(cx - s, cy, cx - s + c, cy, cx, cy - s + c, cx, cy - s);
                path.CloseFigure();

                // Base blue-to-green fill
                using (var baseBrush = new LinearGradientBrush(
                    new PointF(cx + s, cy),
                    new PointF(cx, cy + s),
                    Color.FromArgb(255, 66, 133, 244),
                    Color.FromArgb(255, 52, 168, 83)))
                {
                    g.FillPath(baseBrush, path);
                }

                // Soft yellow glow on left tip
                using (var yellowPath = new GraphicsPath())
                {
                    yellowPath.AddEllipse(cx - s * 1.3f, cy - s * 0.65f, s * 1.4f, s * 1.3f);
                    using var yellowBrush = new PathGradientBrush(yellowPath)
                    {
                        CenterPoint = new PointF(cx - s * 0.8f, cy),
                        CenterColor = Color.FromArgb(255, 251, 188, 4),
                        SurroundColors = [Color.FromArgb(0, 251, 188, 4)]
                    };
                    g.SetClip(path);
                    g.FillPath(yellowBrush, yellowPath);
                }

                // Soft red glow on top tip
                using (var redPath = new GraphicsPath())
                {
                    redPath.AddEllipse(cx - s * 0.65f, cy - s * 1.3f, s * 1.3f, s * 1.4f);
                    using var redBrush = new PathGradientBrush(redPath)
                    {
                        CenterPoint = new PointF(cx, cy - s * 0.8f),
                        CenterColor = Color.FromArgb(255, 234, 67, 53),
                        SurroundColors = [Color.FromArgb(0, 234, 67, 53)]
                    };
                    g.FillPath(redBrush, redPath);
                    g.ResetClip();
                }
                break;
            }
        }
    }

    public static void DisposeLastHandle()
    {
        _lastIcon?.Dispose();
        _lastIcon = null;
        if (_lastIconHandle != 0)
        {
            DestroyIcon(_lastIconHandle);
            _lastIconHandle = 0;
        }
    }
}
