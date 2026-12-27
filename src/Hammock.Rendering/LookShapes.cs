using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// A look's shapes as Skia paths in the layer's points (ADR 0047): the same outline is drawn on screen and written into
/// the PDF as a vector. Offsets and outlines are strokes turned into fills; combining is Skia's path operations. Copies are
/// only laid side by side (ADR 0061): joining thousands would take seconds, and filled together they look joined.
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

            case MadeShape m:
                return MadeShapes.Path(m, Middle(layer, sources));
            case MarkShape:
                return MadeShapes.Mark(Box(layer, sources) ?? EffectPictures.Bounds(layer, sources) ?? default);
            case CopiesShape c:
            {
                using var one = Path(c.Shape, layer, sources);
                using var forward = c.Shape is MadeShape or MarkShape ? new SKPath(one) : Forward(one);
                return Copies(forward, LookPlaces.Of(c.Points, layer, sources).Places, Middle(layer, sources));
            }

            default:
                return new SKPath();
        }
    }

    /// <summary>
    /// The outline as a line to go along rather than something to fill: as <see cref="Path"/>, except that a layer drawn as a line
    /// that doesn't close stays open. The caller disposes it.
    /// </summary>
    public static SKPath Line(LookShape shape, IReadOnlyList<DrawOp> layer, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        switch (shape)
        {
            case LayerShape when layer.Any(IsOpen):
            {
                var lines = new SKPath();
                foreach (var op in layer)
                {
                    if (Own(op, sources) is { } own)
                    {
                        using (own)
                        {
                            own.Transform(Matrix(Affine.Of(op.Transform)));
                            lines.AddPath(own);
                        }
                    }
                }

                return lines;
            }

            default:
                return Path(shape, layer, sources);
        }
    }

    private static bool IsOpen(DrawOp op) => op is ShapeOp { Outline: PathOutline path } && path.Path.Figures.Any(f => !f.Closed);

    /// <summary>The middle of the layer's own box: what a copy is held by, and where made shapes are.</summary>
    public static PointD Middle(IReadOnlyList<DrawOp> layer, IRenderSources sources) =>
        (Box(layer, sources) ?? EffectPictures.Bounds(layer, sources) ?? default).Centre;

    // A copy at every place, one after another in one path. All go the same way round, so where they overlap is filled too.
    private static SKPath Copies(SKPath one, IReadOnlyList<LookPlace> places, PointD middle)
    {
        var all = new SKPath { FillType = SKPathFillType.Winding };
        foreach (var place in places.Where(p => p.Size > 0))
        {
            var matrix = Matrix(place.From(middle));
            all.AddPath(one, in matrix);
        }

        return all;
    }

    // The outline with nothing crossing itself, every edge drawn with what it fills on its right: clockwise, and holes the other way. Filled
    // by winding it looks the same, and so does any number of them laid over each other.
    private static SKPath Forward(SKPath path)
    {
        using var simple = path.Simplify() ?? new SKPath(path);
        var forward = new SKPath { FillType = SKPathFillType.Winding };
        foreach (var piece in Pieces(simple))
        {
            using (piece)
            {
                if (Track.Of(piece) is not [var track])
                {
                    continue;
                }

                if (track.FillsRight(simple) != track.WasBackwards)
                {
                    forward.AddPath(piece);
                }
                else
                {
                    forward.AddPathReverse(piece);
                }
            }
        }

        return forward;
    }

    private static List<SKPath> Pieces(SKPath path)
    {
        var pieces = new List<SKPath>();
        using var it = path.CreateRawIterator();
        Span<SKPoint> p = stackalloc SKPoint[4];
        SKPathVerb verb;
        while ((verb = it.Next(p)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    pieces.Add(new SKPath());
                    pieces[^1].MoveTo(p[0]);
                    break;
                case SKPathVerb.Line:
                    pieces[^1].LineTo(p[1]);
                    break;
                case SKPathVerb.Quad:
                    pieces[^1].QuadTo(p[1], p[2]);
                    break;
                case SKPathVerb.Conic:
                    pieces[^1].ConicTo(p[1], p[2], it.ConicWeight());
                    break;
                case SKPathVerb.Cubic:
                    pieces[^1].CubicTo(p[1], p[2], p[3]);
                    break;
                case SKPathVerb.Close:
                    pieces[^1].Close();
                    break;
            }
        }

        return pieces;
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
