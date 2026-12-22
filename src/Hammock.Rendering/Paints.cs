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

    private static SKColorF[] Colours(ValueList<GradientStop> stops) => [.. Expanded(stops).Select(s => s.Colour)];

    private static float[] Offsets(ValueList<GradientStop> stops) => [.. Expanded(stops).Select(s => s.Offset)];

    // How many straight steps stand in for the curve between two stops whose midpoint isn't halfway.
    private const int MidpointSteps = 12;

    // The stops as Skia blends them: straight between each pair, so a midpoint off halfway is drawn as Illustrator's
    // curve (the blend b(t) = t^(log ½ / log m), half and half at m) by extra stops along it (ADR 0037). Halfway needs none.
    private static List<(SKColorF Colour, float Offset)> Expanded(ValueList<GradientStop> stops)
    {
        var result = new List<(SKColorF, float)>();
        for (var i = 0; i < stops.Count; i++)
        {
            var stop = stops[i];
            var colour = ScreenColours.ToSrgb(stop.Colour, stop.Opacity);
            result.Add((colour, (float)stop.Offset));
            if (i == stops.Count - 1 || stop.Midpoint == GradientStop.EvenMidpoint)
            {
                continue;
            }

            var next = stops[i + 1];
            var to = ScreenColours.ToSrgb(next.Colour, next.Opacity);
            var power = Math.Log(0.5) / Math.Log(stop.Midpoint);
            for (var step = 1; step < MidpointSteps; step++)
            {
                var t = step / (double)MidpointSteps;
                var b = (float)Math.Pow(t, power);
                result.Add((
                    new SKColorF(colour.Red + ((to.Red - colour.Red) * b), colour.Green + ((to.Green - colour.Green) * b), colour.Blue + ((to.Blue - colour.Blue) * b), colour.Alpha + ((to.Alpha - colour.Alpha) * b)),
                    (float)(stop.Offset + ((next.Offset - stop.Offset) * t))));
            }
        }

        return result;
    }
}
