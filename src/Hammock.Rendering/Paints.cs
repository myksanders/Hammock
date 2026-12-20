using Hammock.Model;
using Hammock.Model.Templates;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Fills and strokes as Skia paints.</summary>
internal static class Paints
{
    public static SKPaint Fill(Paint fill)
    {
        var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        Apply(paint, fill);
        return paint;
    }

    public static SKPaint Stroke(Stroke stroke)
    {
        var paint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = (float)stroke.Width.Points,
            StrokeJoin = stroke.Join switch
            {
                LineJoin.Round => SKStrokeJoin.Round,
                LineJoin.Bevel => SKStrokeJoin.Bevel,
                _ => SKStrokeJoin.Miter,
            },
            StrokeCap = stroke.Cap switch
            {
                LineCap.Round => SKStrokeCap.Round,
                LineCap.Square => SKStrokeCap.Square,
                _ => SKStrokeCap.Butt,
            },
        };
        Apply(paint, stroke.Paint);
        if (!stroke.Dashes.IsEmpty)
        {
            // Skia needs an even number of intervals; an odd list repeats, as in PDF and SVG.
            var dashes = stroke.Dashes.Select(d => (float)d.Points).ToList();
            if (dashes.Count % 2 == 1)
            {
                dashes.AddRange(dashes);
            }

            paint.PathEffect = SKPathEffect.CreateDash([.. dashes], 0);
        }

        return paint;
    }

    private static void Apply(SKPaint paint, Paint source)
    {
        switch (source)
        {
            case SolidPaint s:
                paint.SetColor(ScreenColours.ToSrgb(s.Colour), SKColorSpace.CreateSrgb());
                break;
            case LinearGradient l:
                paint.Shader = SKShader.CreateLinearGradient(
                    Outlines.Point(l.Start), Outlines.Point(l.End), Colours(l.Stops), SKColorSpace.CreateSrgb(), Offsets(l.Stops), SKShaderTileMode.Clamp);
                break;
            case RadialGradient r:
                paint.Shader = SKShader.CreateRadialGradient(
                    Outlines.Point(r.Centre), (float)r.Radius.Points, Colours(r.Stops), SKColorSpace.CreateSrgb(), Offsets(r.Stops), SKShaderTileMode.Clamp);
                break;
            default:
                throw new NotSupportedException($"No paint for {source.GetType().Name}.");
        }
    }

    private static SKColorF[] Colours(ValueList<GradientStop> stops) => [.. stops.Select(s => ScreenColours.ToSrgb(s.Colour, s.Opacity))];

    private static float[] Offsets(ValueList<GradientStop> stops) => [.. stops.Select(s => (float)s.Offset)];
}
