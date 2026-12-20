using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Pictures fitted into their boxes, and the placeholder drawn when one is missing.</summary>
internal static class Pictures
{
    private static readonly SKSamplingOptions Sampling = new(SKCubicResampler.Mitchell);

    public static void Draw(SKCanvas canvas, SourceImage? source, Length width, Length height, ImageFit fit, LengthPoint offset, double scale)
    {
        var box = SKRect.Create((float)width.Points, (float)height.Points);
        if (source is null)
        {
            Placeholder(canvas, box);
            return;
        }

        var image = source.Image;
        var saved = canvas.Save();
        canvas.ClipRect(box, antialias: true);
        canvas.DrawImage(image, Place(image, source.PixelsPerInch, box, fit, offset, scale), Sampling);
        canvas.RestoreToCount(saved);
    }

    /// <summary>Where the whole picture goes, in points; anything outside the box is clipped.</summary>
    public static SKRect Place(SKImage image, double ppi, SKRect box, ImageFit fit, LengthPoint offset, double scale)
    {
        double w = image.Width, h = image.Height;
        switch (fit)
        {
            case ImageFit.Manual:
                var natural = 72 / ppi * scale;
                return SKRect.Create((float)offset.X.Points, (float)offset.Y.Points, (float)(w * natural), (float)(h * natural));
            case ImageFit.Fill:
            case ImageFit.Fit:
                var ratio = fit == ImageFit.Fill ? Math.Max(box.Width / w, box.Height / h) : Math.Min(box.Width / w, box.Height / h);
                var (pw, ph) = (w * ratio, h * ratio);
                return SKRect.Create((float)((box.Width - pw) / 2), (float)((box.Height - ph) / 2), (float)pw, (float)ph);
            default:
                throw new NotSupportedException($"No placement for {fit}.");
        }
    }

    /// <summary>A grey box with a cross: plainly not part of the design.</summary>
    private static void Placeholder(SKCanvas canvas, SKRect box)
    {
        using var fill = new SKPaint { Color = new SKColor(0xE4, 0xE4, 0xE7), Style = SKPaintStyle.Fill };
        using var line = new SKPaint { Color = new SKColor(0x9A, 0x9A, 0xA2), Style = SKPaintStyle.Stroke, StrokeWidth = 0.75f, IsAntialias = true };
        canvas.DrawRect(box, fill);
        canvas.DrawLine(box.Left, box.Top, box.Right, box.Bottom, line);
        canvas.DrawLine(box.Right, box.Top, box.Left, box.Bottom, line);
        canvas.DrawRect(box, line);
    }
}
