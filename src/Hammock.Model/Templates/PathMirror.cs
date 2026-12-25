using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>Which ways a path is symmetrical.</summary>
[Flags]
public enum MirrorAxes
{
    None = 0,

    /// <summary>Its left and right match, about an upright axis.</summary>
    LeftRight = 1,

    /// <summary>Its top and bottom match, about a level axis.</summary>
    TopBottom = 2,

    /// <summary>All four quarters match.</summary>
    Both = LeftRight | TopBottom,
}

/// <summary>
/// The symmetry of a path (ADR 0055), in the layer's own space: the upright axis at <see cref="X"/>, the level one at
/// <see cref="Y"/>, or both. The path holds one side only, and the other is worked out from it whenever it is drawn, so the
/// two can never drift apart.
/// </summary>
public sealed record PathMirror(Length? X, Length? Y)
{
    /// <summary>How near its axis a point counts as on it: a hundredth of a millimetre, so rounding never opens a seam.</summary>
    public static Length Tolerance { get; } = Length.Millimetre(0.01m);

    public MirrorAxes Axes => (X is null ? MirrorAxes.None : MirrorAxes.LeftRight) | (Y is null ? MirrorAxes.None : MirrorAxes.TopBottom);

    public static bool IsOn(Length at, Length axis) => at >= axis - Tolerance && at <= axis + Tolerance;

    /// <summary>The whole outline of the half (or quarter) in <paramref name="path"/>.</summary>
    public PathGeometry Whole(PathGeometry path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var whole = path;
        if (X is { } x)
        {
            whole = Unfold(whole, MirrorAxes.LeftRight, x);
        }

        return Y is { } y ? Unfold(whole, MirrorAxes.TopBottom, y) : whole;
    }

    /// <summary>
    /// <paramref name="path"/> with its reflection about one axis. Where an open figure ends on the axis it carries on into its
    /// reflection, so one with both ends there comes out closed; a straight side along the axis disappears into the shape. Any
    /// other figure gets a twin, drawn the same way round as itself, so that the two never cut holes in each other.
    /// </summary>
    public static PathGeometry Unfold(PathGeometry path, MirrorAxes about, Length axis)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (about is not (MirrorAxes.LeftRight or MirrorAxes.TopBottom))
        {
            throw new ArgumentOutOfRangeException(nameof(about), about, "One axis at a time.");
        }

        var upright = about == MirrorAxes.LeftRight;
        bool On(LengthPoint p) => IsOn(upright ? p.X : p.Y, axis);
        LengthPoint OnAxis(LengthPoint p) => upright ? p with { X = axis } : p with { Y = axis };
        LengthPoint Across(LengthPoint p) => upright ? p with { X = axis + axis - p.X } : p with { Y = axis + axis - p.Y };

        var figures = new List<PathFigure>();
        foreach (var figure in path.Figures.SelectMany(f => WithoutSidesOnAxis(f, On)))
        {
            var starts = !figure.Closed && figure.Segments.Count > 0 && On(figure.Start);
            var ends = !figure.Closed && figure.Segments.Count > 0 && On(figure.Segments[^1].To);
            if (!starts && !ends)
            {
                figures.Add(figure);
                figures.Add(Reversed(Mapped(figure, Across)));
                continue;
            }

            var half = figure with
            {
                Start = starts ? OnAxis(figure.Start) : figure.Start,
                Segments = ends ? figure.Segments.SetItem(figure.Segments.Count - 1, figure.Segments[^1] with { To = OnAxis(figure.Segments[^1].To) }) : figure.Segments,
            };
            var twin = Reversed(Mapped(half, Across));
            if (ends)
            {
                ValueList<PathSegment> round = [.. half.Segments, .. twin.Segments];

                // Back at the start: a straight last side is the closing itself.
                figures.Add(half with { Segments = starts && round[^1] is LineSegment ? round.RemoveAt(round.Count - 1) : round, Closed = starts });
            }
            else
            {
                figures.Add(twin with { Segments = [.. twin.Segments, .. half.Segments] });
            }
        }

        return path with { Figures = [.. figures] };
    }

    // A closed figure with straight sides along the axis is what lies between them, open there; any other is as it is.
    private static List<PathFigure> WithoutSidesOnAxis(PathFigure figure, Func<LengthPoint, bool> on)
    {
        if (!figure.Closed)
        {
            return [figure];
        }

        var sides = figure.Segments.ToList();
        if (sides.Count == 0 || sides[^1].To != figure.Start)
        {
            sides.Add(new LineSegment(figure.Start));
        }

        LengthPoint From(int i) => sides[(i + sides.Count - 1) % sides.Count].To;
        bool Along(int i) => sides[i] is LineSegment && on(From(i)) && on(sides[i].To);
        var first = Enumerable.Range(0, sides.Count).Where(Along).Select(i => (int?)i).FirstOrDefault();
        if (first is not { } start)
        {
            return [figure];
        }

        var runs = new List<PathFigure>();
        PathFigure? run = null;
        for (var k = 1; k <= sides.Count; k++)
        {
            var i = (start + k) % sides.Count;
            if (Along(i))
            {
                if (run is not null)
                {
                    runs.Add(run);
                }

                run = null;
            }
            else
            {
                run ??= new PathFigure(From(i), [], false);
                run = run with { Segments = run.Segments.Add(sides[i]) };
            }
        }

        return runs;
    }

    private static PathFigure Mapped(PathFigure figure, Func<LengthPoint, LengthPoint> map) => figure with
    {
        Start = map(figure.Start),
        Segments = [.. figure.Segments.Select(s => s is CubicSegment c
            ? new CubicSegment(map(c.Control1), map(c.Control2), map(c.To))
            : (PathSegment)new LineSegment(map(s.To)))],
    };

    // The same outline drawn the other way round.
    private static PathFigure Reversed(PathFigure figure)
    {
        var segments = new List<PathSegment>();
        for (var i = figure.Segments.Count - 1; i >= 0; i--)
        {
            var to = i == 0 ? figure.Start : figure.Segments[i - 1].To;
            segments.Add(figure.Segments[i] is CubicSegment c ? new CubicSegment(c.Control2, c.Control1, to) : new LineSegment(to));
        }

        return figure with { Start = figure.Segments.Count == 0 ? figure.Start : figure.Segments[^1].To, Segments = [.. segments] };
    }
}
