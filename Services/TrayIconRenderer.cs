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

    // 5x9 pixel-aligned font bitmaps for crisp 16x16+ tray rendering
    private static readonly Dictionary<char, string[]> Digits5x9 = new()
    {
        ['0'] = ["01110", "10001", "10011", "10101", "11001", "10001", "10001", "10001", "01110"],
        ['1'] = ["00100", "01100", "10100", "00100", "00100", "00100", "00100", "00100", "11111"],
        ['2'] = ["01110", "10001", "00001", "00010", "00100", "01000", "10000", "10001", "11111"],
        ['3'] = ["01110", "10001", "00001", "00001", "01110", "00001", "00001", "10001", "01110"],
        ['4'] = ["00010", "00110", "01010", "10010", "10010", "11111", "00010", "00010", "00010"],
        ['5'] = ["11111", "10000", "10000", "11110", "00001", "00001", "00001", "10001", "01110"],
        ['6'] = ["01110", "10001", "10000", "10000", "11110", "10001", "10001", "10001", "01110"],
        ['7'] = ["11111", "00001", "00010", "00010", "00100", "00100", "01000", "01000", "01000"],
        ['8'] = ["01110", "10001", "10001", "10001", "01110", "10001", "10001", "10001", "01110"],
        ['9'] = ["01110", "10001", "10001", "10001", "01111", "00001", "00001", "10001", "01110"],
        ['-'] = ["00000", "00000", "00000", "00000", "11111", "00000", "00000", "00000", "00000"]
    };

    // Compact 3x7 glyphs for 3-digit "100"
    private static readonly Dictionary<char, string[]> Digits3x7 = new()
    {
        ['0'] = ["111", "101", "101", "101", "101", "101", "111"],
        ['1'] = ["010", "110", "010", "010", "010", "010", "111"]
    };

    public static Icon CreateLogoWithPercentIcon(string? providerId, double? maxUsagePercent)
    {
        int size = Math.Clamp(GetSystemMetrics(SmCxSmIcon), 16, 64);
        int scale = Math.Max(1, size / 16);

        using var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = SmoothingMode.None;
        g.Clear(Color.Transparent);

        string text = maxUsagePercent.HasValue
            ? $"{Math.Clamp(Math.Round(maxUsagePercent.Value), 0, 100):0}"
            : "--";

        // Draw crisp pixel-aligned white digits in the upper area
        bool useCompact = text.Length >= 3;
        int charW = (useCompact ? 3 : 5) * scale;
        int charH = (useCompact ? 7 : 9) * scale;
        int gap = (useCompact ? 1 : 2) * scale;
        int totalW = text.Length * charW + (text.Length - 1) * gap;
        int startX = (size - totalW) / 2;
        int barH = Math.Max(2, 2 * scale);
        int barY = size - barH - scale;
        int startY = Math.Max(1, (barY - charH) / 2);

        Color textColor = maxUsagePercent switch
        {
            >= 90 => Color.FromArgb(255, 254, 202, 202),
            >= 70 => Color.FromArgb(255, 254, 240, 138),
            _ => Color.White
        };

        using (var digitBrush = new SolidBrush(textColor))
        {
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                var glyph = useCompact
                    ? (Digits3x7.TryGetValue(ch, out var g3) ? g3 : Digits3x7['0'])
                    : (Digits5x9.TryGetValue(ch, out var g5) ? g5 : Digits5x9['-']);

                int gx = startX + i * (charW + gap);
                for (int row = 0; row < glyph.Length; row++)
                {
                    for (int col = 0; col < glyph[row].Length; col++)
                    {
                        if (glyph[row][col] == '1')
                        {
                            g.FillRectangle(digitBrush, gx + col * scale, startY + row * scale, scale, scale);
                        }
                    }
                }
            }
        }

        // Bottom provider-colored progress bar
        int barX = scale;
        int barW = size - scale * 2;
        using (var trackBrush = new SolidBrush(Color.FromArgb(190, 51, 65, 85)))
        {
            g.FillRectangle(trackBrush, barX, barY, barW, barH);
        }

        Color accentColor = GetProviderColor(providerId);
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
