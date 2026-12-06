using AiUsageTray.Models;
using Avalonia.Controls;
using SkiaSharp;

namespace AiUsageTray.Mac.Services;

public static class MacTrayIconRenderer
{
    public static WindowIcon RenderIcon(double? usedPercentage, ProviderStatus? status)
    {
        const int size = 36;
        using var surface = SKSurface.Create(new SKImageInfo(size, size, SKColorType.Bgra8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        var ringColor = status switch
        {
            ProviderStatus.Critical => new SKColor(0xF4, 0x3F, 0x5E),
            ProviderStatus.Warning => new SKColor(0xF5, 0x9E, 0x0B),
            ProviderStatus.Error => new SKColor(0xEF, 0x44, 0x44),
            ProviderStatus.Ok => new SKColor(0x10, 0xB9, 0x81),
            _ => new SKColor(0x94, 0xA3, 0xB8)
        };

        using var bgPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 4.2f,
            Color = new SKColor(255, 255, 255, 70)
        };
        var rect = new SKRect(5, 5, size - 5, size - 5);
        canvas.DrawOval(rect, bgPaint);

        if (usedPercentage is { } pct)
        {
            float sweep = (float)(Math.Clamp(pct, 0, 100) / 100.0 * 360.0);
            using var arcPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Stroke,
                StrokeCap = SKStrokeCap.Round,
                StrokeWidth = 4.2f,
                Color = ringColor
            };
            using var path = new SKPath();
            path.AddArc(rect, -90, sweep);
            canvas.DrawPath(path, arcPaint);
        }

        using var centerPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            Color = ringColor
        };
        canvas.DrawCircle(size / 2f, size / 2f, 4.5f, centerPaint);

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var ms = new MemoryStream(data.ToArray());
        return new WindowIcon(ms);
    }
}
