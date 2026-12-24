using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Pictures fitted into their boxes, and the placeholder drawn when one is missing.</summary>
internal static class Pictures
{
    private static readonly SKSamplingOptions Sampling = new(SKCubicResampler.Mitchell);

    public static void Draw(SKCanvas canvas, SourceImage? source, Length width, Length height, ImageFit fit, LengthPoint offset, double scale, PictureScaling scaling = PictureScaling.Smooth)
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
        var place = Place(image, source.PixelsPerInch, box, fit, offset, scale);
        canvas.DrawImage(image, place, scaling == PictureScaling.Pixels && Enlarges(canvas.TotalMatrix, place, image) ? new SKSamplingOptions(SKFilterMode.Nearest) : Sampling);

        // Skia doesn't hold on to a picture while it draws it: the picture is held here until it is drawn, so a finalizer
        // can't free it mid-drawing whatever happens to the cache it came from.
        GC.KeepAlive(source);
        canvas.RestoreToCount(saved);
    }

    // Smaller than its own pixels, pixel art is smoothed like any picture: dropping pixels would make it sparkle.
    private static bool Enlarges(SKMatrix m, SKRect place, SKImage image) =>
        Math.Sqrt(Math.Abs((m.ScaleX * m.ScaleY) - (m.SkewX * m.SkewY))) * place.Width >= image.Width;

    /// <summary>Where the whole picture goes, in points; anything outside the box is clipped.</summary>
    public static SKRect Place(SKImage image, double ppi, SKRect box, ImageFit fit, LengthPoint offset, double scale)
    {
        var placed = PicturePlacement.Place(image.Width, image.Height, ppi, box.Width, box.Height, fit, offset, scale);
        return SKRect.Create((float)placed.X, (float)placed.Y, (float)placed.Width, (float)placed.Height);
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
