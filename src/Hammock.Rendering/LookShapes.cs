using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// A look's shapes as Skia paths in the layer's points (ADR 0047): the same outline is drawn on screen and written into
/// the PDF as a vector. Offsets and outlines are strokes turned into fills; combining is Skia's path operations.
/// </summary>
public static class LookShapes
{
    /// <summary>The outline <paramref name="shape"/> makes of <paramref name="layer"/>; the caller disposes it.</summary>
    public static SKPath Path(LookShape shape, IReadOnlyList<DrawOp> layer, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        switch (shape)
        {
            case LayerShape:
                return Layer(layer, sources);
            case OffsetShape o:
            {
                using var inner = Path(o.Shape, layer, sources);
                var amount = (float)o.Amount.Points;
                if (Math.Abs(amount) < 1e-4)
                {
                    return new SKPath(inner);
                }

                using var band = Stroked(inner, Math.Abs(amount) * 2, SKStrokeJoin.Round);
                return Op(inner, band, amount > 0 ? SKPathOp.Union : SKPathOp.Difference);
            }

            case RoundShape r:
            {
                using var inner = Path(r.Shape, layer, sources);
                if (r.Radius.Points <= 0)
                {
                    return new SKPath(inner);
                }

                using var corners = SKPathEffect.CreateCorner((float)r.Radius.Points);
                using var paint = new SKPaint { Style = SKPaintStyle.Fill, PathEffect = corners };
                var rounded = new SKPath();
                paint.GetFillPath(inner, rounded);
                rounded.FillType = inner.FillType;
                return rounded;
            }

            case CombineShape c:
            {
                using var first = Path(c.First, layer, sources);
                using var second = Path(c.Second, layer, sources);
                return Op(first, second, c.Mode switch
                {
                    LookCombine.Subtract => SKPathOp.Difference,
                    LookCombine.Intersect => SKPathOp.Intersect,
                    _ => SKPathOp.Union,
                });
            }

            case OutlineShape o:
            {
                using var inner = Path(o.Shape, layer, sources);
                using var band = Stroked(inner, (float)o.Width.Points, SKStrokeJoin.Miter);
                return band.Simplify() ?? new SKPath(band);
            }

            default:
                return new SKPath();
        }
    }

    /// <summary>
    /// The box of the layer's own outline, without joining its parts into one: exact for a layer that isn't a clipped group, and
    /// quick enough to ask at every painting. Null for a layer without an outline.
    /// </summary>
    public static RectD? Box(IReadOnlyList<DrawOp> layer, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        SKRect? all = null;
        foreach (var op in layer)
        {
            if (Own(op, sources) is not { } own)
            {
                continue;
            }

            using (own)
            {
                own.Transform(Matrix(Affine.Of(op.Transform)));
                if (!own.IsEmpty)
                {
                    var box = own.TightBounds;
                    all = all is { } others ? SKRect.Union(others, box) : box;
                }
            }
        }

        return all is { } r ? new RectD(r.Left, r.Top, r.Width, r.Height) : null;
    }

    // Everything the layer draws, each outline placed by its transform, made one.
    private static SKPath Layer(IReadOnlyList<DrawOp> ops, IRenderSources sources)
    {
        var result = new SKPath();
        foreach (var op in ops)
        {
            using var own = Own(op, sources);
            if (own is null || own.IsEmpty)
            {
                continue;
            }

            own.Transform(Matrix(Affine.Of(op.Transform)));
            var joined = Op(result, own, SKPathOp.Union);
            result.Dispose();
            result = joined;
        }

        return result;
    }

    private static SKPath? Own(DrawOp op, IRenderSources sources)
    {
        switch (op)
        {
            case ShapeOp s:
                return Outlines.ToPath(s.Outline);
            case ImageOp i:
                return Box(i.Width.Points, i.Height.Points);
            case ArtOp a:
                return Box(a.Width.Points, a.Height.Points);
            case TextOp t:
                return sources.Text(t) is { Pieces.Count: > 0 } laid ? Outlines.ToPath(new PathOutline(laid.Glyphs)) : null;
            case GroupOp g:
            {
                var inside = Layer(g.Children, sources);
                if (g.Clip is { } clip)
                {
                    using var cut = Outlines.ToPath(clip.Outline);
                    cut.Transform(Matrix(Affine.Of(clip.Transform)));
                    var clipped = Op(inside, cut, SKPathOp.Intersect);
                    inside.Dispose();
                    return clipped;
                }

                return inside;
            }

            case EffectOp e:
                return Layer(e.Children, sources);
            default:
                return null;
        }
    }

    private static SKPath Box(double width, double height)
    {
        var path = new SKPath();
        path.AddRect(SKRect.Create((float)width, (float)height));
        return path;
    }

    private static SKPath Stroked(SKPath path, float width, SKStrokeJoin join)
    {
        using var paint = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = width, StrokeJoin = join, StrokeMiter = 4 };
        var band = new SKPath();
        paint.GetFillPath(path, band);
        return band;
    }

    // Skia's path operations, which give nothing for two empty paths rather than failing.
    private static SKPath Op(SKPath a, SKPath b, SKPathOp op) =>
        a.Op(b, op) ?? (op == SKPathOp.Union && a.IsEmpty ? new SKPath(b) : new SKPath(a));

    /// <summary>A layout transform as a Skia matrix.</summary>
    public static SKMatrix Matrix(Affine m) =>
        new((float)m.M11, (float)m.M21, (float)m.Dx, (float)m.M12, (float)m.M22, (float)m.Dy, 0, 0, 1);
}
