using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Services.Design;

/// <summary>
/// Symmetrical paths (ADR 0055): turning symmetry on and off, moving an axis, and keeping one side a side while it is edited.
/// Everything is in the path layer's own space. A path's <em>seams</em> are the ends of its open figures that lie on an axis,
/// where it meets its reflection.
/// </summary>
public static class PathSymmetry
{
    private static double Tolerance => PathMirror.Tolerance.Points;

    /// <summary>A mirror's axes, one at a time: which way each reflects, and where it is.</summary>
    public static IEnumerable<(MirrorAxes Axis, double At)> AxesOf(PathMirror? mirror)
    {
        if (mirror?.X is { } x)
        {
            yield return (MirrorAxes.LeftRight, x.Points);
        }

        if (mirror?.Y is { } y)
        {
            yield return (MirrorAxes.TopBottom, y.Points);
        }
    }

    /// <summary>The reflections that make the rest of the shape from the side the path holds: one, or three with both axes.</summary>
    public static IReadOnlyList<Affine> Reflections(PathMirror? mirror)
    {
        var each = AxesOf(mirror).Select(a => About(a.Axis, a.At)).ToList();
        return each.Count == 2 ? [.. each, each[0].Then(each[1])] : each;
    }

    /// <summary>The reflection about one axis.</summary>
    public static Affine About(MirrorAxes axis, double at) =>
        axis == MirrorAxes.LeftRight ? new Affine(-1, 0, 0, 1, 2 * at, 0) : new Affine(1, 0, 0, -1, 0, 2 * at);

    /// <summary>
    /// A path with another symmetry, or none. An axis that goes leaves the whole of what showed as ordinary points; a new
    /// one cuts the path there and keeps the side that reaches furthest from it.
    /// </summary>
    public static PathLayer WithMirror(PathLayer layer, PathMirror? mirror)
    {
        ArgumentNullException.ThrowIfNull(layer);
        var path = layer.Path;
        if (layer.Mirror?.X is { } oldX && mirror?.X != oldX)
        {
            path = PathMirror.Unfold(path, MirrorAxes.LeftRight, oldX);
        }

        if (layer.Mirror?.Y is { } oldY && mirror?.Y != oldY)
        {
            path = PathMirror.Unfold(path, MirrorAxes.TopBottom, oldY);
        }

        if (mirror?.X is { } x && layer.Mirror?.X != x)
        {
            path = HalfOf(path, MirrorAxes.LeftRight, x.Points);
        }

        if (mirror?.Y is { } y && layer.Mirror?.Y != y)
        {
            path = HalfOf(path, MirrorAxes.TopBottom, y.Points);
        }

        return layer with { Path = path, Mirror = mirror };
    }

    /// <summary>
    /// Moves an axis of a symmetrical path. Points on it go with it, so the shape grows or shrinks and stays whole; it stops at
    /// the nearest point beside it.
    /// </summary>
    public static PathLayer MoveAxis(PathLayer layer, MirrorAxes axis, double to)
    {
        ArgumentNullException.ThrowIfNull(layer);
        var at = AxesOf(layer.Mirror).First(a => a.Axis == axis).At;
        var figures = PathEdits.Anchors(layer.Path);
        var side = SideOf(figures, axis, at);
        var beside = figures.SelectMany(f => f.Anchors).Select(a => Along(a.At, axis)).Where(p => Math.Abs(p - at) > Tolerance).ToList();
        if (side != 0 && beside.Count > 0)
        {
            to = side < 0 ? Math.Max(to, beside.Max()) : Math.Min(to, beside.Min());
        }

        var by = axis == MirrorAxes.LeftRight ? new PointD(to - at, 0) : new PointD(0, to - at);
        var moved = figures.Select(f => f with { Anchors = [.. f.Anchors.Select(a => Math.Abs(Along(a.At, axis) - at) <= Tolerance ? a.Map(p => p + by) : a)] });
        var place = Length.From(to, LengthUnit.Point);
        return layer with
        {
            Path = PathEdits.ToPath(moved, layer.Path.FillRule),
            Mirror = axis == MirrorAxes.LeftRight ? layer.Mirror! with { X = place } : layer.Mirror! with { Y = place },
        };
    }

    /// <summary>The axis a point of a figure is a seam on, or null when it is no seam: the end of an open figure, on that axis.</summary>
    public static (MirrorAxes Axis, double At)? SeamAt(PathMirror? mirror, AnchorFigure figure, int index)
    {
        ArgumentNullException.ThrowIfNull(figure);
        return figure.Closed || (index != 0 && index != figure.Anchors.Count - 1)
            ? null
            : AxesOf(mirror).Where(a => Math.Abs(Along(figure.Anchors[index].At, a.Axis) - a.At) <= Tolerance).Cast<(MirrorAxes, double)?>().FirstOrDefault();
    }

    /// <summary>A handle turned square to the axis of the seam it belongs to, so the shape runs smoothly through it.</summary>
    public static PointD Square(MirrorAxes axis, PointD at, PointD handle) =>
        axis == MirrorAxes.LeftRight ? new PointD(handle.X, at.Y) : new PointD(at.X, handle.Y);

    /// <summary>Which side of an axis a path lies on: −1 for left or above, 1 for right or below, 0 when it is all on it.</summary>
    public static int SideOf(IEnumerable<AnchorFigure> figures, MirrorAxes axis, double at)
    {
        var anchors = figures.SelectMany(f => f.Anchors).ToList();
        return Side(anchors.Select(a => a.At)) is var side && side != 0 ? side : Side(anchors.SelectMany(a => new[] { a.In, a.Out }));

        int Side(IEnumerable<PointD> points)
        {
            // Level with each other, the left or the top.
            var (before, after) = (0.0, 0.0);
            foreach (var p in points)
            {
                before = Math.Max(before, at - Along(p, axis));
                after = Math.Max(after, Along(p, axis) - at);
            }

            return Math.Max(before, after) <= Tolerance ? 0 : before + Tolerance >= after ? -1 : 1;
        }
    }

    /// <summary>
    /// Keeps an edited side of a symmetrical path on its side: a point dragged over an axis stops on it, one a hair from it
    /// lands on it, and the seams slide along it, so the shape stays whole.
    /// </summary>
    internal static void Settle(PathMirror mirror, IReadOnlyList<AnchorFigure> before, List<AnchorFigure> after)
    {
        foreach (var (axis, at) in AxesOf(mirror))
        {
            var side = SideOf(before, axis, at);
            for (var f = 0; f < after.Count; f++)
            {
                var same = f < before.Count && before[f].Closed == after[f].Closed && before[f].Anchors.Count == after[f].Anchors.Count;
                var index = f;
                after[f] = after[f] with
                {
                    Anchors = [.. after[f].Anchors.Select((a, i) =>
                    {
                        var off = Along(a.At, axis) - at;
                        var onto = (side != 0 && Math.Sign(off) == -side) || Math.Abs(off) <= Tolerance
                            || (same && IsSeam(before[index], i, axis, at));
                        return onto ? Onto(a, axis, at) : a;
                    })],
                };
            }
        }
    }

    /// <summary>
    /// An open figure whose end was taken off, ending on the axis again: where the line from its new end to that end's
    /// reflection crosses it.
    /// </summary>
    internal static AnchorFigure Reseamed(AnchorFigure figure, bool atStart, MirrorAxes axis, double at)
    {
        var walk = atStart ? PathEdits.Reverse(figure) : figure;
        var end = walk.Anchors[^1];
        var across = About(axis, at);
        var bridge = PathEdits.Add(new AnchorFigure([end, new Anchor(across.Apply(end.At), across.Apply(end.Out), across.Apply(end.In))], false), 0, 0.5);
        var seam = Onto(bridge.Anchors[1], axis, at);
        walk = walk with { Anchors = [.. walk.Anchors.SkipLast(1), bridge.Anchors[0], seam with { Out = seam.At }] };
        return atStart ? PathEdits.Reverse(walk) : walk;
    }

    internal static bool IsSeam(AnchorFigure figure, int index, MirrorAxes axis, double at) =>
        !figure.Closed && (index == 0 || index == figure.Anchors.Count - 1) && Math.Abs(Along(figure.Anchors[index].At, axis) - at) <= Tolerance;

    private static PathGeometry HalfOf(PathGeometry path, MirrorAxes axis, double at)
    {
        var figures = PathEdits.Anchors(path);
        var side = SideOf(figures, axis, at);
        var half = figures.SelectMany(f => HalfOf(f, axis, at, side)).ToList();
        return half.Count == 0 ? path : PathEdits.ToPath(half, path.FillRule); // all of it on the axis
    }

    // A figure's pieces on one side of an axis, with new points where it crosses. Straight sides along the axis go: the
    // pieces meet their reflections there instead.
    private static List<AnchorFigure> HalfOf(AnchorFigure figure, MirrorAxes axis, double at, int side)
    {
        for (var s = 0; s < Segments(figure); s++)
        {
            if (Crossing(figure, s, axis, at) is { } t)
            {
                figure = PathEdits.Add(figure, s, t);
                figure = figure with { Anchors = [.. figure.Anchors.Select((a, i) => i == s + 1 ? Onto(a, axis, at) : a)] };
            }
        }

        var gone = Enumerable.Range(0, Segments(figure)).Where(s => SideOfSegment(figure, s, axis, at) != side).ToHashSet();
        return PathEdits.Without(figure, [], gone);
    }

    private static int Segments(AnchorFigure figure) => figure.Closed ? figure.Anchors.Count : figure.Anchors.Count - 1;

    private const int Steps = 64;

    private static double Offset(AnchorFigure figure, int segment, double t, MirrorAxes axis, double at) =>
        Along(PathEdits.PointOn(figure.Anchors[segment], figure.Anchors[(segment + 1) % figure.Anchors.Count], t), axis) - at;

    // Where a segment first goes over from one side of the axis to the other; touching it doesn't count.
    private static double? Crossing(AnchorFigure figure, int segment, MirrorAxes axis, double at)
    {
        (double T, int Side)? last = null;
        for (var k = 0; k <= Steps; k++)
        {
            var t = (double)k / Steps;
            var off = Offset(figure, segment, t, axis, at);
            if (Math.Abs(off) <= Tolerance)
            {
                continue;
            }

            if (last is { } from && from.Side != Math.Sign(off))
            {
                var (a, b) = (from.T, t);
                for (var i = 0; i < 50; i++)
                {
                    var middle = (a + b) / 2;
                    (a, b) = Math.Sign(Offset(figure, segment, middle, axis, at)) == from.Side ? (middle, b) : (a, middle);
                }

                return (a + b) / 2;
            }

            last = (t, Math.Sign(off));
        }

        return null;
    }

    private static int SideOfSegment(AnchorFigure figure, int segment, MirrorAxes axis, double at)
    {
        var furthest = Enumerable.Range(0, Steps + 1).Select(k => Offset(figure, segment, (double)k / Steps, axis, at)).MaxBy(Math.Abs);
        return Math.Abs(furthest) <= Tolerance ? 0 : Math.Sign(furthest);
    }

    private static double Along(PointD p, MirrorAxes axis) => axis == MirrorAxes.LeftRight ? p.X : p.Y;

    private static Anchor Onto(Anchor a, MirrorAxes axis, double at)
    {
        var by = axis == MirrorAxes.LeftRight ? new PointD(at - a.At.X, 0) : new PointD(0, at - a.At.Y);
        return a.Map(p => p + by);
    }
}
