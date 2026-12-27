using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>The picture file and card art nodes: a picture laid over the layer's own box, or repeated over the card (ADR 0059).</summary>
internal static class LaidPictures
{
    private static readonly SKSamplingOptions Larger = new(SKCubicResampler.Mitchell);
    private static readonly SKSamplingOptions Smaller = new(SKFilterMode.Linear, SKMipmapMode.Linear);

    public static SKImage Draw(EffectRaster r, SourceImage? source, PictureLay lay)
    {
        if (source is null)
        {
            return r.Paint(_ => { });
        }

        var image = source.Image;
        var tiled = lay.Fit == LookFit.Tile;
        var matrix = Matrix(image, lay, r);
        var pixels = Math.Sqrt(Math.Abs((matrix.ScaleX * matrix.ScaleY) - (matrix.SkewX * matrix.SkewY))) * r.Scale; // a picture pixel, in ours
        var edge = tiled ? SKShaderTileMode.Repeat : SKShaderTileMode.Mirror;
        using var shader = image.ToShader(edge, edge, pixels < 1 ? Smaller : Larger, matrix);
        var drawn = r.PaintPixels(c =>
        {
            r.ToPoints(c);
            using var paint = new SKPaint { Shader = shader };
            c.DrawRect(new SKRect((float)r.Area.X, (float)r.Area.Y, (float)r.Area.Right, (float)r.Area.Bottom), paint);
        });
        GC.KeepAlive(source); // Skia doesn't hold on to a picture it is drawing
        return drawn;
    }

    // From the picture's pixels to the layer's points.
    private static SKMatrix Matrix(SKImage image, PictureLay lay, EffectRaster r)
    {
        var turn = SKMatrix.CreateRotationDegrees((float)-lay.Angle);
        var (x, y) = ((float)lay.X.Points, (float)lay.Y.Points);
        if (lay.Fit == LookFit.Tile)
        {
            // From the card's corner, so a paper on two layers is one sheet.
            var tile = (float)(lay.Size.Points / image.Width);
            return SKMatrix.CreateTranslation(x, y).PreConcat(turn).PreConcat(SKMatrix.CreateScale(tile, tile));
        }

        var box = r.Boxes.Outline;
        var (w, h) = (Math.Max(box.Width, 0.01), Math.Max(box.Height, 0.01));
        var (across, down) = (w / image.Width, h / image.Height);
        if (lay.Fit == LookFit.Cover)
        {
            // Turned, it must be large enough for the box's corners too.
            var a = lay.Angle * Math.PI / 180;
            var (cos, sin) = (Math.Abs(Math.Cos(a)), Math.Abs(Math.Sin(a)));
            across = down = Math.Max(((w * cos) + (h * sin)) / image.Width, ((w * sin) + (h * cos)) / image.Height);
        }

        return SKMatrix.CreateTranslation((float)box.Centre.X + x, (float)box.Centre.Y + y).PreConcat(turn)
            .PreConcat(SKMatrix.CreateScale((float)across, (float)down)).PreConcat(SKMatrix.CreateTranslation(-image.Width / 2f, -image.Height / 2f));
    }
}
