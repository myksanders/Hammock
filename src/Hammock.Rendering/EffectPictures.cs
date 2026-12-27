using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// What print needs to turn a look's soft parts into pictures (decision D): how far drawing steps reach, and the
/// effect drawn into a picture of just that area at the print's resolution.
/// </summary>
public static class EffectPictures
{
    /// <summary>
    /// The box <paramref name="ops"/> draw in, in their own space, in points; null when they draw nothing. Strokes,
    /// text that runs past its frame and nested looks are counted; clips cut it.
    /// </summary>
    public static RectD? Bounds(IEnumerable<DrawOp> ops, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(sources);
        RectD? all = null;
        foreach (var op in ops.Where(o => o.Opacity > 0))
        {
            if (Own(op, sources) is { } own)
            {
                all = Union(all, Placed(own, Affine.Of(op.Transform)));
            }
        }

        return all;
    }

    /// <summary>
    /// The most pixels a look's soft part is drawn with in print: about a whole card with its bleed at 1,000 ppi. Every
    /// picture a look is drawn through holds this many half-float pixels, so a bigger one would need gigabytes.
    /// </summary>
    public const double MaxPrintPixels = 12_000_000;

    /// <summary>
    /// The resolution a soft part of <paramref name="area"/> (points) prints at: <paramref name="wanted"/>, or less if
    /// that would take more than <see cref="MaxPrintPixels"/>.
    /// </summary>
    public static double PrintPixelsPerPoint(RectD area, double wanted)
    {
        var points = area.Width * area.Height;
        return points * wanted * wanted > MaxPrintPixels ? Math.Sqrt(MaxPrintPixels / points) : wanted;
    }

    /// <summary>
    /// The area a soft <paramref name="effect"/> of <paramref name="ops"/> can paint: their box grown by the effect's
    /// reach, and a point more for the edge of the last pixel.
    /// </summary>
    public static RectD? Area(Effect effect, IEnumerable<DrawOp> ops, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (Boxes([.. ops], sources) is not { } boxes)
        {
            return null;
        }

        var (left, top, right, bottom) = EffectMeasure.Reach(effect, boxes);
        var box = boxes.Drawn;
        return new RectD(box.X - left - 1, box.Y - top - 1, box.Width + left + right + 2, box.Height + top + bottom + 2);
    }

    /// <summary>The boxes looks of <paramref name="ops"/> are measured against; null when they draw nothing.</summary>
    public static LayerBoxes? Boxes(IReadOnlyList<DrawOp> ops, IRenderSources sources) =>
        Bounds(ops, sources) is { } drawn ? new LayerBoxes(drawn, () => LookShapes.Box(ops, sources) ?? drawn) : null;

    /// <summary>
    /// <paramref name="ops"/> drawn through <paramref name="effect"/> into a transparent picture of <paramref name="area"/>
    /// (points, in the steps' space) at <paramref name="pixelsPerPoint"/>.
    /// </summary>
    public static SKImage Render(Effect effect, IReadOnlyList<DrawOp> ops, RectD area, double pixelsPerPoint, IRenderSources sources) =>
        EffectRaster.Render(effect, ops, area, pixelsPerPoint, sources);

    /// <summary>
    /// How much <paramref name="effect"/> of <paramref name="ops"/> covers each pixel of <paramref name="area"/>, a byte
    /// each, row by row from the top: what a soft shape filled with one ink prints through.
    /// </summary>
    public static (byte[] Coverage, int Width, int Height) Coverage(Effect effect, IReadOnlyList<DrawOp> ops, RectD area, double pixelsPerPoint, IRenderSources sources)
    {
        using var image = Render(effect, ops, area, pixelsPerPoint, sources);
        using var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Alpha8, SKAlphaType.Premul));
        if (!image.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0))
        {
            throw new InvalidOperationException($"Can't read the coverage of a {image.Width}×{image.Height} picture.");
        }

        var pixels = bitmap.GetPixelSpan();
        var coverage = new byte[image.Width * image.Height];
        for (var row = 0; row < image.Height; row++)
        {
            pixels.Slice(row * bitmap.RowBytes, image.Width).CopyTo(coverage.AsSpan(row * image.Width, image.Width));
        }

        return (coverage, image.Width, image.Height);
    }

    /// <summary>The pixel size of <paramref name="area"/> at <paramref name="pixelsPerPoint"/>: at least one, at most 16 384 a side.</summary>
    public static (int Width, int Height) Pixels(RectD area, double pixelsPerPoint) =>
        (Math.Clamp((int)Math.Ceiling((area.Width * pixelsPerPoint) - 1e-4), 1, 16384),
         Math.Clamp((int)Math.Ceiling((area.Height * pixelsPerPoint) - 1e-4), 1, 16384));

    // What one step draws in its own space, before its transform.
    private static RectD? Own(DrawOp op, IRenderSources sources)
    {
        switch (op)
        {
            case ShapeOp s:
            {
                using var path = Outlines.ToPath(s.Outline);
                var b = path.Bounds;
                var grow = s.Stroke is { } stroke && s.Stroke.Width > Length.Zero ? stroke.Width.Points * 2 : 0; // mitres reach past half the width
                return new RectD(b.Left - grow, b.Top - grow, b.Width + (2 * grow), b.Height + (2 * grow));
            }

            case ImageOp i:
                return new RectD(0, 0, i.Width.Points, i.Height.Points);
            case ArtOp a:
                return new RectD(0, 0, a.Width.Points, a.Height.Points);
            case TextOp t:
            {
                var box = new RectD(0, 0, t.Width.Points, t.Height.Points);
                if (sources.Text(t) is { Pieces.Count: > 0 } laid)
                {
                    using var glyphs = Outlines.ToPath(new PathOutline(laid.Glyphs));
                    var g = glyphs.Bounds;
                    var grow = t.Stroke is { } line ? line.Width.Points * 4 : 0; // drawn twice as wide, and mitres reach past half of that
                    return Union(box, new RectD(g.Left - grow, g.Top - grow, g.Width + (2 * grow), g.Height + (2 * grow)));
                }

                return box;
            }

            case GroupOp g:
            {
                var inside = Bounds(g.Children, sources);
                if (inside is { } b && g.Clip is { } clip && Own(clip, sources) is { } c)
                {
                    return Intersect(b, Placed(c, Affine.Of(clip.Transform)));
                }

                return inside;
            }

            case EffectOp e:
                return Area(e.Effect, e.Children, sources);
            default:
                return null;
        }
    }

    private static RectD Placed(RectD r, Affine m)
    {
        PointD[] corners = [m.Apply(new(r.X, r.Y)), m.Apply(new(r.Right, r.Y)), m.Apply(new(r.X, r.Bottom)), m.Apply(new(r.Right, r.Bottom))];
        var (minX, minY) = (corners.Min(p => p.X), corners.Min(p => p.Y));
        return new RectD(minX, minY, corners.Max(p => p.X) - minX, corners.Max(p => p.Y) - minY);
    }

    private static RectD Union(RectD? a, RectD b)
    {
        if (a is not { } r)
        {
            return b;
        }

        var (x, y) = (Math.Min(r.X, b.X), Math.Min(r.Y, b.Y));
        return new RectD(x, y, Math.Max(r.Right, b.Right) - x, Math.Max(r.Bottom, b.Bottom) - y);
    }

    /// <summary>Where two boxes overlap; null when they don't.</summary>
    public static RectD? Intersect(RectD a, RectD b)
    {
        var (x, y) = (Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        var (right, bottom) = (Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));
        return right > x && bottom > y ? new RectD(x, y, right - x, bottom - y) : null;
    }
}
