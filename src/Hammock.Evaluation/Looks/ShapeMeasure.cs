using Hammock.Model.Units;

namespace Hammock.Evaluation.Looks;

/// <summary>
/// The boxes shapes and points can lie in, in the layer's points (ADR 0061): worked out from their descriptions and the layer's boxes
/// alone, without any outline, so they may be larger than what is there but never smaller.
/// </summary>
public static class ShapeMeasure
{
    /// <summary>The box <paramref name="shape"/> lies in; null for a shape that is surely empty.</summary>
    public static RectD? Box(LookShape shape, LayerBoxes boxes)
    {
        ArgumentNullException.ThrowIfNull(shape);
        ArgumentNullException.ThrowIfNull(boxes);
        switch (shape)
        {
            case LayerShape:
                return boxes.Drawn;
            case OffsetShape o:
                return Grown(Box(o.Shape, boxes), Math.Max(0, o.Amount.Points));
            case RoundShape r:
                return Box(r.Shape, boxes);
            case OutlineShape o:
                return Grown(Box(o.Shape, boxes), o.Width.Points / 2);
            case CombineShape c:
                return (Box(c.First, boxes), Box(c.Second, boxes), c.Mode) switch
                {
                    ({ } a, { } b, LookCombine.Union) => a.Union(b),
                    (null, var b, LookCombine.Union) => b,
                    ({ } a, { } b, LookCombine.Intersect) => Overlap(a, b),
                    (_, null, LookCombine.Intersect) => null,
                    (var a, _, _) => a,
                };
            case MadeShape m:
                return Box(m, boxes.Outline.Centre);
            case MarkShape:
            {
                var (box, middle) = (boxes.Outline, boxes.Outline.Centre);
                var stem = Math.Max(box.Width, box.Height) * MarkShape.Stem;
                return new RectD(middle.X - stem, middle.Y - stem, 2 * stem, 2 * stem);
            }

            case CopiesShape c:
                return Box(c.Shape, boxes) is { } copied ? Copies(copied, c.Points, boxes) : null;
            case TransformShape t:
                return Box(t.Shape, boxes) is { } from ? Placed(t.MatrixAbout(boxes.Outline.Centre), from) : null;
            case RoughShape r:
                return Grown(Box(r.Shape, boxes), r.Amount.Points);
            case DashShape d:
                return Grown(Box(d.Shape, boxes), d.Width.Points / 2);
            default:
                return null;
        }
    }

    /// <summary>The box <paramref name="points"/> lie in and the most any of them makes what goes there larger; null when there are surely none.</summary>
    public static (RectD Box, double Size)? Box(LookPoints points, LayerBoxes boxes)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(boxes);
        return points switch
        {
            EdgePoints { Count: <= 0 } or CirclePoints { Count: <= 0 } or GridPoints { Across: <= 0 } or GridPoints { Down: <= 0 } or ScatterPoints { Count: <= 0 } => null,
            EdgePoints e => Grown(Box(e.Shape, boxes), Math.Max(0, -e.Inset.Points)) is { } box ? (box, 1) : null,
            CirclePoints c => (Grown(At(boxes.Outline.Centre), Math.Abs(c.Radius.Points))!.Value, 1),
            GridPoints { Apart: null } => (boxes.Outline, 1),
            GridPoints { Apart: { } apart } g => (Around(boxes.Outline.Centre, ((g.Across - 1) / 2.0 + (g.IsShifted ? 0.25 : 0)) * apart.Points, (g.Down - 1) / 2.0 * apart.Points), 1),
            ScatterPoints s => Box(s.Shape, boxes) is { } box ? (box, 1) : null,
            VariedPoints v => Box(v.Points, boxes) is { } from ? (Grown(from.Box, v.Move.Most)!.Value, from.Size * Math.Max(0, Math.Max(v.Size.From, v.Size.To))) : null,
            _ => null,
        };
    }

    /// <summary>The box that copies of what lies in <paramref name="copied"/> lie in, at the points; null when there are surely none.</summary>
    public static RectD? Copies(RectD copied, LookPoints points, LayerBoxes boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        return Box(points, boxes) is { } at ? Grown(at.Box, Furthest(copied, boxes.Outline.Centre) * at.Size) : null;
    }

    /// <summary>How far the furthest corner of <paramref name="box"/> is from <paramref name="from"/>: as far as anything in it can come, turned any way about there.</summary>
    public static double Furthest(RectD box, PointD from)
    {
        var (x, y) = (Math.Max(Math.Abs(box.X - from.X), Math.Abs(box.Right - from.X)), Math.Max(Math.Abs(box.Y - from.Y), Math.Abs(box.Bottom - from.Y)));
        return Math.Sqrt((x * x) + (y * y));
    }

    /// <summary>
    /// How far each side of a ray's end is from its middle line, for each point of its length: it covers its share of the circle, less than a half however few rays there are.
    /// </summary>
    public static double RaySpread(MadeShape ray)
    {
        ArgumentNullException.ThrowIfNull(ray);
        return Math.Tan(Math.Min(180.0 / Math.Max(1, ray.Sides) * Math.Clamp(ray.Inner, 0, 1), 75) * Math.PI / 180);
    }

    private static RectD Box(MadeShape made, PointD middle)
    {
        var half = made.Size.Points / 2;
        if (made.Kind == LookMade.Ray)
        {
            var spread = made.Size.Points * RaySpread(made);
            return new RectD(middle.X - spread, middle.Y - made.Size.Points, 2 * spread, made.Size.Points);
        }

        return new RectD(middle.X - half, middle.Y - half, 2 * half, 2 * half);
    }

    private static RectD At(PointD p) => new(p.X, p.Y, 0, 0);

    private static RectD Around(PointD middle, double across, double down) => new(middle.X - across, middle.Y - down, 2 * across, 2 * down);

    private static RectD Placed(Affine m, RectD r) =>
        RectD.Around([m.Apply(new(r.X, r.Y)), m.Apply(new(r.Right, r.Y)), m.Apply(new(r.X, r.Bottom)), m.Apply(new(r.Right, r.Bottom))]);

    private static RectD? Grown(RectD? box, double by) =>
        box is { } b ? new RectD(b.X - by, b.Y - by, b.Width + (2 * by), b.Height + (2 * by)) : null;

    private static RectD? Overlap(RectD a, RectD b)
    {
        var (left, top, right, bottom) = (Math.Max(a.X, b.X), Math.Max(a.Y, b.Y), Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));
        return right >= left && bottom >= top ? RectD.FromCorners(left, top, right, bottom) : null;
    }
}
