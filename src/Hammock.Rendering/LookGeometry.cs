using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// The shapes and points of looks on one layer, worked out from their descriptions (ADR 0047, 0061). Points are kept, as several shapes
/// often stand on the same ones: a stud's shadow, its disc and its shine.
/// </summary>
public sealed class LookGeometry
{
    // More than one look has; a slider being dragged leaves its old ones behind.
    private const int KeptPlaces = 8;

    private readonly IReadOnlyList<DrawOp> _layer;
    private readonly Dictionary<LookPoints, (IReadOnlyList<LookPlace> Places, bool IsCut)> _places = [];
    private RectD? _box;

    public LookGeometry(IReadOnlyList<DrawOp> layer, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        (_layer, Sources) = (layer, sources);
    }

    /// <summary>Where the layer's text and pictures come from. Others may take their place if they give the same.</summary>
    internal IRenderSources Sources { get; set; }

    internal IReadOnlyList<DrawOp> Layer => _layer;

    /// <summary>The box of the layer's own outline.</summary>
    public RectD Box => _box ??= LookShapes.Box(_layer, Sources) ?? EffectPictures.Bounds(_layer, Sources) ?? default;

    /// <summary>The middle of that box: what a copy is held by, and where shapes made from nothing are.</summary>
    public PointD Middle => Box.Centre;

    /// <summary>The places <paramref name="points"/> stand for, in order, and whether there would have been more than <see cref="LookPoints.Most"/>.</summary>
    public (IReadOnlyList<LookPlace> Places, bool IsCut) Places(LookPoints points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (!_places.TryGetValue(points, out var known))
        {
            known = LookPlaces.Of(points, this);
            if (_places.Count >= KeptPlaces)
            {
                _places.Clear();
            }

            _places[points] = known;
        }

        return known;
    }

    /// <summary>The outline <paramref name="shape"/> stands for; the caller disposes it.</summary>
    public SKPath Path(LookShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        switch (shape)
        {
            case LayerShape:
                return LookShapes.Layer(_layer, Sources);
            case OffsetShape o:
            {
                using var inner = Path(o.Shape);
                var amount = (float)o.Amount.Points;
                if (Math.Abs(amount) < 1e-4)
                {
                    return new SKPath(inner);
                }

                using var band = LookShapes.Stroked(inner, Math.Abs(amount) * 2, SKStrokeJoin.Round);
                return LookShapes.Op(inner, band, amount > 0 ? SKPathOp.Union : SKPathOp.Difference);
            }

            case RoundShape r:
            {
                using var inner = Path(r.Shape);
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
                using var first = Path(c.First);
                using var second = Path(c.Second);
                return LookShapes.Op(first, second, c.Mode switch
                {
                    LookCombine.Subtract => SKPathOp.Difference,
                    LookCombine.Intersect => SKPathOp.Intersect,
                    _ => SKPathOp.Union,
                });
            }

            case OutlineShape o:
            {
                using var inner = Path(o.Shape);
                using var band = LookShapes.Stroked(inner, (float)o.Width.Points, SKStrokeJoin.Miter);
                return band.Simplify() ?? new SKPath(band);
            }

            case MadeShape m:
                return MadeShapes.Path(m, Middle);
            case MarkShape:
                return MadeShapes.Mark(Box);
            case CopiesShape c:
            {
                using var one = Master(c.Shape);
                return LookShapes.Copies(one, Places(c.Points).Places, Middle);
            }

            case TransformShape t:
                return Moved(Path(t.Shape), t);
            case RoughShape r:
            {
                using var smooth = Path(r.Shape);
                return Edges.Rough(smooth, r);
            }

            case DashShape d:
            {
                using var line = Line(d.Shape);
                return Edges.Dashes(line, d);
            }

            default:
                return new SKPath();
        }
    }

    /// <summary>
    /// The outline as a line to go along rather than something to fill: as <see cref="Path"/>, except that a layer drawn as a line
    /// that doesn't close stays open. The caller disposes it.
    /// </summary>
    public SKPath Line(LookShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        switch (shape)
        {
            case LayerShape when _layer.Any(IsOpen):
            {
                var lines = new SKPath();
                foreach (var op in _layer)
                {
                    if (LookShapes.Own(op, Sources) is { } own)
                    {
                        using (own)
                        {
                            own.Transform(LookShapes.Matrix(Affine.Of(op.Transform)));
                            lines.AddPath(own);
                        }
                    }
                }

                return lines;
            }

            case OffsetShape o when Math.Abs(o.Amount.Points) < 1e-4 || HasOpen(o.Shape):
                return Line(o.Shape); // beside a line there is no in or out
            case TransformShape t:
                return Moved(Line(t.Shape), t);
            case RoughShape r:
            {
                using var smooth = Line(r.Shape);
                return Edges.Rough(smooth, r);
            }

            default:
                return Path(shape);
        }
    }

    /// <summary>One copy of <paramref name="shape"/>, drawn so that any number of them can be laid over each other in one path; the caller disposes it.</summary>
    public SKPath Master(LookShape shape)
    {
        var one = Path(shape);
        if (shape is MadeShape or MarkShape)
        {
            return one;
        }

        using (one)
        {
            return LookShapes.Forward(one);
        }
    }

    private SKPath Moved(SKPath path, TransformShape t)
    {
        path.Transform(LookShapes.Matrix(t.MatrixAbout(Middle)));
        return path;
    }

    private bool HasOpen(LookShape shape) => shape switch
    {
        LayerShape => _layer.Any(IsOpen),
        OffsetShape o => HasOpen(o.Shape),
        TransformShape t => HasOpen(t.Shape),
        RoughShape r => HasOpen(r.Shape),
        _ => false,
    };

    private static bool IsOpen(DrawOp op) => op is ShapeOp { Outline: PathOutline path } && path.Path.Figures.Any(f => !f.Closed);
}
