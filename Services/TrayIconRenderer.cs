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

    public static Icon CreateRingIcon(double? maxUsagePercent, int size = 64)
    {
        using var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        // Dark circular backdrop so the ring & text pop on both dark and light taskbars
        float pad = 2f;
        using (var bgBrush = new SolidBrush(Color.FromArgb(235, 18, 22, 30)))
        {
            g.FillEllipse(bgBrush, pad, pad, size - pad * 2f, size - pad * 2f);
        }

        float stroke = Math.Max(4.5f, size / 8.5f);
        float margin = stroke / 2f + 4f;
        var rect = new RectangleF(margin, margin, size - margin * 2f, size - margin * 2f);

        // Visible track ring
        using (var trackPen = new Pen(Color.FromArgb(140, 100, 116, 139), stroke))
        {
            g.DrawEllipse(trackPen, rect);
        }

        if (maxUsagePercent is null)
        {
            // Bright sky-blue ring when connected without a numeric %
            using var idlePen = new Pen(Color.FromArgb(255, 56, 189, 248), stroke);
            g.DrawEllipse(idlePen, rect);
        }
        else
        {
            double pct = Math.Clamp(maxUsagePercent.Value, 0, 100);
            Color ringColor = pct switch
            {
                >= 90 => Color.FromArgb(255, 239, 68, 68),   // Red
                >= 70 => Color.FromArgb(255, 245, 158, 11),  // Amber
                _ => Color.FromArgb(255, 34, 197, 94)        // Green
            };

            float sweep = (float)(360.0 * (pct / 100.0));
            if (sweep < 6f && pct > 0) sweep = 6f; // Minimum visible arc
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

        // Crisp centered label
        string label = maxUsagePercent.HasValue
            ? (maxUsagePercent.Value >= 100 ? "99" : $"{Math.Round(maxUsagePercent.Value):0}")
            : "AI";

        float fontSize = label.Length >= 2 ? size * 0.31f : size * 0.36f;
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
