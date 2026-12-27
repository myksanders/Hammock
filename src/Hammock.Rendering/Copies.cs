using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>One thing drawn at every one of a look's points (ADR 0061), later ones over earlier ones.</summary>
internal static class Copies
{
    public static SKImage Fill(EffectRaster r, FillCopiesEffect f)
    {
        using var one = r.Geometry.Master(f.Shape);
        var (places, middle) = (r.Geometry.Places(f.Points).Places, r.Geometry.Middle);
        var colours = places.Select((_, i) => EffectNodes.Colour(r, f.ColourOf(i, places.Count), 1)).ToArray();
        return r.PaintPixels(c =>
        {
            // See-through, they are faded together: where two overlap the later one covers the earlier, not mixes with it.
            using var faded = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * Math.Clamp(f.Opacity, 0, 1))) };
            if (f.Opacity < 1)
            {
                c.SaveLayer(faded);
            }

            r.ToPoints(c);
            using var paint = new SKPaint { IsAntialias = true };
            for (var i = 0; i < places.Count; i++)
            {
                if (places[i].Size > 0)
                {
                    c.Save();
                    c.Concat(LookShapes.Matrix(places[i].From(middle)));
                    paint.Color = colours[i];
                    c.DrawPath(one, paint);
                    c.Restore();
                }
            }

            if (f.Opacity < 1)
            {
                c.Restore();
            }
        });
    }

    public static SKImage Draw(EffectRaster r, PictureCopiesEffect p)
    {
        var (places, middle) = (r.Geometry.Places(p.Points).Places, r.Geometry.Middle);
        var largest = places.Count == 0 ? 0 : places.Max(q => q.Size);
        // What goes on for ever is copied as far as the layer goes.
        var from = EffectMeasure.Painted(p.Picture, r.Boxes) ?? r.Boxes.Drawn;
        if (largest <= 0 || from.Width <= 0 || from.Height <= 0)
        {
            return r.Paint(_ => { });
        }

        // The picture once, as sharp as its largest copy needs and with a clear pixel round it, then that at every point.
        var scale = r.Scale * largest;
        scale *= Math.Min(1, Math.Sqrt(((4.0 * r.Width * r.Height) + 65536) / Math.Max(1, from.Width * from.Height * scale * scale)));
        var edge = 1 / scale;
        var area = new RectD(from.X - edge, from.Y - edge, from.Width + (2 * edge), from.Height + (2 * edge));
        var (width, height) = EffectPictures.Pixels(area, scale);
        using var picture = r.Elsewhere(p.Picture, area, width, height);
        var over = SKRect.Create((float)area.X, (float)area.Y, (float)area.Width, (float)area.Height);
        var smallest = places.Where(q => q.Size > 0).Min(q => q.Size) * r.Scale / scale;
        var sampling = smallest < 0.6 ? new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear) : new SKSamplingOptions(SKCubicResampler.CatmullRom);
        return r.PaintPixels(c =>
        {
            r.ToPoints(c);
            foreach (var place in places.Where(q => q.Size > 0))
            {
                c.Save();
                c.Concat(LookShapes.Matrix(place.From(middle)));
                c.DrawImage(picture, over, sampling);
                c.Restore();
            }
        });
    }
}
