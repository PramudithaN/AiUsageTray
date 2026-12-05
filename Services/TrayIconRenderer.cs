using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace AiUsageTray.Services;

public static partial class TrayIconRenderer
{
    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);

    private static nint _lastIconHandle;

    public static Icon CreateRingIcon(double? maxUsagePercent, int size = 32)
    {
        using var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        float stroke = Math.Max(3f, size / 7.5f);
        float margin = stroke / 2f + 1.5f;
        var rect = new RectangleF(margin, margin, size - margin * 2f, size - margin * 2f);

        // Background track
        using (var trackPen = new Pen(Color.FromArgb(95, 160, 160, 160), stroke))
        {
            g.DrawEllipse(trackPen, rect);
        }

        Color ringColor;
        if (maxUsagePercent is null)
        {
            ringColor = Color.FromArgb(200, 148, 163, 184); // Muted slate when unconfigured
        }
        else
        {
            double pct = Math.Clamp(maxUsagePercent.Value, 0, 100);
            ringColor = pct switch
            {
                >= 90 => Color.FromArgb(255, 239, 68, 68),   // Red
                >= 70 => Color.FromArgb(255, 245, 158, 11),  // Amber
                _ => Color.FromArgb(255, 34, 197, 94)        // Green
            };

            float sweep = (float)(360.0 * (pct / 100.0));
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

        // Center text (percentage or "--")
        string label = maxUsagePercent.HasValue
            ? (maxUsagePercent.Value >= 100 ? "99" : $"{Math.Round(maxUsagePercent.Value):0}")
            : "--";

        float fontSize = label.Length >= 2 ? size * 0.28f : size * 0.34f;
        using var font = new Font("Segoe UI", fontSize, FontStyle.Bold, GraphicsUnit.Pixel);
        using var textBrush = new SolidBrush(Color.White);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center
        };
        g.DrawString(label, font, textBrush, new RectangleF(0, 1, size, size), sf);

        nint hIcon = bitmap.GetHicon();
        if (_lastIconHandle != 0)
        {
            DestroyIcon(_lastIconHandle);
        }
        _lastIconHandle = hIcon;

        return Icon.FromHandle(hIcon);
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
