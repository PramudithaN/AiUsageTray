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

    public static Icon CreateLogoWithBarIcon(string? providerId, double? maxUsagePercent)
    {
        int size = Math.Clamp(GetSystemMetrics(SmCxSmIcon), 16, 64);
        int scale = Math.Max(1, size / 16);

        using var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);

        int barH = Math.Max(2, 2 * scale);
        int barY = size - barH - scale;
        int barX = scale;
        int barW = size - scale * 2;

        // Upper area: crisp centered provider logo
        g.SmoothingMode = SmoothingMode.AntiAlias;
        Color accentColor = GetProviderColor(providerId);
        float logoCenterY = (barY - scale) / 2f;
        float logoRadius = Math.Min(size * 0.28f, (barY - scale) * 0.44f);
        DrawProviderLogoAt(g, providerId, accentColor, size / 2f, logoCenterY, logoRadius, size);

        // Bottom: sharp pixel-aligned progress bar
        g.SmoothingMode = SmoothingMode.None;
        using (var trackBrush = new SolidBrush(Color.FromArgb(190, 51, 65, 85)))
        {
            g.FillRectangle(trackBrush, barX, barY, barW, barH);
        }

        if (maxUsagePercent.HasValue)
        {
            double pct = Math.Clamp(maxUsagePercent.Value, 0, 100);
            Color barColor = pct switch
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

        nint hIcon = bitmap.GetHicon();
        if (_lastIconHandle != 0)
        {
            DestroyIcon(_lastIconHandle);
        }
        _lastIconHandle = hIcon;

        return Icon.FromHandle(hIcon);
    }

    public static Icon CreateRingIcon(string? providerId, double? maxUsagePercent, int size = 64)
    {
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
        if (maxUsagePercent is null)
        {
            using var idlePen = new Pen(accentColor, stroke);
            g.DrawEllipse(idlePen, rect);
        }
        else
        {
            double pct = Math.Clamp(maxUsagePercent.Value, 0, 100);
            Color ringColor = pct switch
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

        nint hIcon = bitmap.GetHicon();
        if (_lastIconHandle != 0)
        {
            DestroyIcon(_lastIconHandle);
        }
        _lastIconHandle = hIcon;

        return Icon.FromHandle(hIcon);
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
        DrawProviderLogoAt(g, providerId, color, size / 2f, size / 2f, size * 0.23f, size);

    private static void DrawProviderLogoAt(Graphics g, string? providerId, Color color, float cx, float cy, float r, int size)
    {
        using var brush = new SolidBrush(color);

        switch (providerId)
        {
            case "claude":
            case "antigravity-claude":
            {
                // 8-point starburst
                var pts = new PointF[16];
                for (int i = 0; i < 16; i++)
                {
                    double angle = i * Math.PI / 8.0 - Math.PI / 2.0;
                    float rad = (i % 2 == 0) ? r * 1.15f : r * 0.42f;
                    pts[i] = new PointF(cx + (float)Math.Cos(angle) * rad, cy + (float)Math.Sin(angle) * rad);
                }
                g.FillPolygon(brush, pts);
                break;
            }
            case "cursor":
            {
                // Hexagon cube
                var pts = new PointF[6];
                for (int i = 0; i < 6; i++)
                {
                    double angle = i * Math.PI / 3.0 - Math.PI / 2.0;
                    pts[i] = new PointF(cx + (float)Math.Cos(angle) * r, cy + (float)Math.Sin(angle) * r);
                }
                g.FillPolygon(brush, pts);
                break;
            }
            case "copilot":
            case "codex":
            {
                // Bold ring / emblem
                using var pen = new Pen(color, size * 0.08f);
                g.DrawEllipse(pen, cx - r * 0.78f, cy - r * 0.78f, r * 1.56f, r * 1.56f);
                g.FillEllipse(brush, cx - r * 0.28f, cy - r * 0.28f, r * 0.56f, r * 0.56f);
                break;
            }
            default:
            {
                // Gemini / Antigravity 4-point sparkle
                var pts = new PointF[8];
                for (int i = 0; i < 8; i++)
                {
                    double angle = i * Math.PI / 4.0 - Math.PI / 2.0;
                    float rad = (i % 2 == 0) ? r * 1.2f : r * 0.36f;
                    pts[i] = new PointF(cx + (float)Math.Cos(angle) * rad, cy + (float)Math.Sin(angle) * rad);
                }
                g.FillPolygon(brush, pts);
                break;
            }
        }
    }

    public static void DisposeLastHandle()
    {
        if (_lastIconHandle != 0)
        {
            DestroyIcon(_lastIconHandle);
            _lastIconHandle = 0;
        }
    }
}
