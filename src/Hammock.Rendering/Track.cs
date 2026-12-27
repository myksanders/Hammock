using Hammock.Evaluation;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// One piece of an outline as something to walk along (ADR 0061): where it is and which way it goes at each distance from its start,
/// in the layer's points. A closed piece is walked clockwise from its top middle, so what is put along it doesn't depend on
/// where its maker began. Curves become short lines a few thousandths of a point off, on every system alike.
/// </summary>
internal sealed class Track
{
    // How far a line may be from the curve it stands for.
    private const double Tolerance = 0.004;

    // A direction is taken over this much either side, so that one at a corner points the way between its two sides.
    public const double Near = 0.15;

    // What turns by more than this, over that little, is a corner.
    private const double CornerTurn = 20;

    private readonly List<Step> _steps;
    private readonly double _start;

    private Track(List<Step> steps, bool closed, double start, bool fillOnRight)
    {
        (_steps, IsClosed, _start, FillOnRight) = (steps, closed, start, fillOnRight);
        Length = steps.Count == 0 ? 0 : steps[^1].At + steps[^1].Length;
    }

    // A short line: where it starts, how far along that is, and the ways the curve goes at its two ends. A join is where one of the
    // outline's own lines or curves ends and this one starts.
    private readonly record struct Step(PointD From, PointD To, PointD WayFrom, PointD WayTo, double At, double Length, bool IsJoin);

    public bool IsClosed { get; }

    public double Length { get; }

    /// <summary>Whether what the outline fills is on the right, walking along; the edge of a hole has it on the left.</summary>
    public bool FillOnRight { get; }

    /// <summary>Whether the outline itself goes the other way round, against the clock.</summary>
    public bool WasBackwards { get; private init; }

    /// <summary>The pieces of <paramref name="path"/>, in order, without those that are only a point.</summary>
    public static List<Track> Of(SKPath path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var tracks = new List<Track>();
        var steps = new List<Step>();
        var closed = false;
        using var it = path.CreateRawIterator();
        Span<SKPoint> p = stackalloc SKPoint[4];
        SKPathVerb verb;
        while ((verb = it.Next(p)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    End();
                    break;
                case SKPathVerb.Line:
                    Line(steps, At(p[0]), At(p[1]));
                    break;
                case SKPathVerb.Quad:
                {
                    var (a, b, c) = (At(p[0]), At(p[1]), At(p[2]));
                    Curve(steps, Bend(a, b, c) / 4, t => Quad(a, b, c, t));
                    break;
                }

                case SKPathVerb.Conic:
                {
                    var (a, b, c, w) = (At(p[0]), At(p[1]), At(p[2]), (double)it.ConicWeight());
                    Curve(steps, Bend(a, b, c) * Math.Max(1, w) / 4, t => Conic(a, b, c, w, t));
                    break;
                }

                case SKPathVerb.Cubic:
                {
                    var (a, b, c, d) = (At(p[0]), At(p[1]), At(p[2]), At(p[3]));
                    Curve(steps, Math.Max(Bend(a, b, c), Bend(b, c, d)) * 0.75, t => Cubic(a, b, c, d, t));
                    break;
                }

                case SKPathVerb.Close:
                    closed = true;
                    End();
                    break;
            }
        }

        End();
        return tracks;

        void End()
        {
            if (steps.Count > 0)
            {
                if (closed)
                {
                    Line(steps, steps[^1].To, steps[0].From);
                }

                tracks.Add(Make(steps, closed, path));
                steps = [];
            }

            closed = false;
        }
    }

    /// <summary>The short lines the track is made of.</summary>
    public IEnumerable<(PointD From, PointD To)> Lines() => _steps.Select(s => (s.From, s.To));

    /// <summary>Where the track is <paramref name="along"/> it; past the end of a closed one is round again.</summary>
    public PointD Point(double along)
    {
        var step = Find(along, out var part);
        return new PointD(step.From.X + ((step.To.X - step.From.X) * part), step.From.Y + ((step.To.Y - step.From.Y) * part));
    }

    /// <summary>The corners of the short lines from one place along it to a later one, both ends included.</summary>
    public List<PointD> Between(double from, double to)
    {
        var points = new List<PointD> { Point(from) };
        var at = from;
        while (at < to)
        {
            var step = Find(at, out var part);
            var next = at + (step.Length * (1 - part));
            if (next >= to - 1e-7)
            {
                break;
            }

            // Past the end of this short line; a hair more, so that the next one is found and not this one again.
            points.Add(step.To);
            at = Math.Max(next, at + 1e-9) + 1e-9;
        }

        points.Add(Point(to));
        return points;
    }

    /// <summary>The way it goes there, as a step of length one; at a corner, halfway between the ways of its sides.</summary>
    public PointD Way(double along)
    {
        var (a, b) = (WayAt(along - Near), WayAt(along + Near));
        var sum = a + b;
        var length = Size(sum);
        return length < 0.05 ? WayAt(along) : new PointD(sum.X / length, sum.Y / length);
    }

    /// <summary>
    /// The way out from what the outline fills, at right angles to it. Beside an open line it is to its left: above one drawn from left to right.
    /// </summary>
    public PointD Out(double along)
    {
        var way = Way(along);
        return !IsClosed || FillOnRight ? new PointD(way.Y, -way.X) : new PointD(-way.Y, way.X);
    }

    /// <summary>How far along each sharp corner is, in order; the ends of an open line aren't among them.</summary>
    public List<double> Corners()
    {
        var found = new List<(double At, double Turn)>();
        foreach (var step in _steps.Where(s => s.IsJoin && (IsClosed || s.At > 0)))
        {
            var at = Wrap(step.At - _start);
            var turn = TurnAt(at);
            if (turn < CornerTurn)
            {
                continue;
            }

            // Joins next to each other round one corner: only the sharpest of them is it.
            if (found.FindIndex(f => Apart(f.At, at) < 2 * Near) is var same and >= 0)
            {
                found[same] = found[same].Turn >= turn ? found[same] : (at, turn);
            }
            else
            {
                found.Add((at, turn));
            }
        }

        return [.. found.Select(f => f.At).Order()];
    }

    private double Apart(double a, double b)
    {
        var d = Math.Abs(a - b);
        return IsClosed ? Math.Min(d, Length - d) : d;
    }

    private double TurnAt(double along)
    {
        var (a, b) = (WayAt(along - Near), WayAt(along + Near));
        return Math.Abs(Math.Atan2((a.X * b.Y) - (a.Y * b.X), (a.X * b.X) + (a.Y * b.Y))) * 180 / Math.PI;
    }

    private PointD WayAt(double along)
    {
        var step = Find(along, out var part);
        var way = new PointD(step.WayFrom.X + ((step.WayTo.X - step.WayFrom.X) * part), step.WayFrom.Y + ((step.WayTo.Y - step.WayFrom.Y) * part));
        var length = Size(way);
        return length < 1e-9 ? step.WayFrom : new PointD(way.X / length, way.Y / length);
    }

    private double Wrap(double along)
    {
        var at = along % Length;
        return at < 0 ? at + Length : at;
    }

    private Step Find(double along, out double part)
    {
        var at = IsClosed ? Wrap(along + _start) : Math.Clamp(along, 0, Length);
        var (low, high) = (0, _steps.Count - 1);
        while (low < high)
        {
            var middle = (low + high + 1) / 2;
            (low, high) = _steps[middle].At <= at ? (middle, high) : (low, middle - 1);
        }

        var step = _steps[low];
        part = Math.Clamp((at - step.At) / step.Length, 0, 1);
        return step;
    }

    private static Track Make(List<Step> steps, bool closed, SKPath path)
    {
        if (!closed)
        {
            return new Track(steps, false, 0, true);
        }

        // Clockwise as it is seen: the area under it, with y down, comes out above zero.
        var backwards = steps.Sum(s => (s.From.X * s.To.Y) - (s.To.X * s.From.Y)) < 0;
        if (backwards)
        {
            steps = Backwards(steps);
        }

        var (left, right) = (steps.Min(s => s.From.X), steps.Max(s => s.From.X));
        var middle = (left + right) / 2;
        var (start, top) = (0.0, double.MaxValue);
        foreach (var s in steps)
        {
            var (a, b) = (s.From.X - middle, s.To.X - middle);
            if (a * b > 0)
            {
                continue;
            }

            var part = Math.Abs(a - b) < 1e-9 ? (s.From.Y <= s.To.Y ? 0 : 1) : a / (a - b);
            var y = s.From.Y + ((s.To.Y - s.From.Y) * part);
            if (y < top - 1e-6)
            {
                (start, top) = (s.At + (s.Length * part), y);
            }
        }

        var track = new Track(steps, true, start, true) { WasBackwards = backwards };
        return track.FillsRight(path) ? track : new Track(steps, true, start, false) { WasBackwards = backwards };
    }

    /// <summary>Whether what is just right of the track is filled by <paramref name="path"/>, by most of a few places along it.</summary>
    public bool FillsRight(SKPath path)
    {
        const int Places = 9;
        const double Beside = 0.02;
        var filled = 0;
        for (var i = 0; i < Places; i++)
        {
            var along = Length * (i + 0.37) / Places;
            var (at, way) = (Point(along), WayAt(along));
            var right = path.Contains((float)(at.X - (way.Y * Beside)), (float)(at.Y + (way.X * Beside)));
            var left = path.Contains((float)(at.X + (way.Y * Beside)), (float)(at.Y - (way.X * Beside)));
            filled += right == left ? 0 : right ? 1 : -1;
        }

        return filled >= 0;
    }

    private static List<Step> Backwards(List<Step> steps)
    {
        var back = new List<Step>(steps.Count);
        var at = 0.0;
        for (var i = steps.Count - 1; i >= 0; i--)
        {
            // A join is at a step's start: going back, that is where the step after it started.
            var s = steps[i];
            back.Add(new Step(s.To, s.From, Reverse(s.WayTo), Reverse(s.WayFrom), at, s.Length, steps[(i + 1) % steps.Count].IsJoin));
            at += s.Length;
        }

        return back;
    }

    private static PointD Reverse(PointD way) => new(-way.X, -way.Y);

    private static void Line(List<Step> steps, PointD from, PointD to)
    {
        var length = Size(to - from);
        if (length > 1e-6)
        {
            var way = new PointD((to.X - from.X) / length, (to.Y - from.Y) / length);
            Add(steps, from, to, way, way, length, true);
        }
    }

    // A curve in as many equal parts as its bend needs, with the way it goes at each worked out from the curve itself.
    private static void Curve(List<Step> steps, double bend, Func<double, (PointD At, PointD Way)> curve)
    {
        var parts = (int)Math.Clamp(Math.Ceiling(Math.Sqrt(bend / Tolerance)), 1, 200);
        var (from, way) = curve(0);
        var isJoin = true;
        for (var i = 1; i <= parts; i++)
        {
            var (to, next) = curve(i / (double)parts);
            var chord = to - from;
            var length = Size(chord);
            if (length > 1e-6)
            {
                Add(steps, from, to, Unit(way, chord), Unit(next, chord), length, isJoin);
                (from, isJoin) = (to, false);
            }

            way = next;
        }
    }

    private static void Add(List<Step> steps, PointD from, PointD to, PointD wayFrom, PointD wayTo, double length, bool isJoin) =>
        steps.Add(new Step(from, to, wayFrom, wayTo, steps.Count == 0 ? 0 : steps[^1].At + steps[^1].Length, length, isJoin));

    // A curve whose handle lies on its end has no way of its own there: the way of the line will do.
    private static PointD Unit(PointD way, PointD chord)
    {
        var length = Size(way);
        return length < 1e-6 ? Unit(chord, chord) : new PointD(way.X / length, way.Y / length);
    }

    private static double Size(PointD p) => Math.Sqrt((p.X * p.X) + (p.Y * p.Y));

    private static double Bend(PointD a, PointD b, PointD c) => Size(new PointD(a.X - (2 * b.X) + c.X, a.Y - (2 * b.Y) + c.Y));

    private static PointD At(SKPoint p) => new(p.X, p.Y);

    private static (PointD, PointD) Quad(PointD a, PointD b, PointD c, double t)
    {
        var u = 1 - t;
        return (Sum(a, u * u, b, 2 * u * t, c, t * t), Sum(a, -u, b, u - t, c, t));
    }

    private static (PointD, PointD) Conic(PointD a, PointD b, PointD c, double w, double t)
    {
        var u = 1 - t;
        var under = (u * u) + (2 * w * u * t) + (t * t);
        var over = Sum(a, u * u, b, 2 * w * u * t, c, t * t);
        var (dUnder, dOver) = ((2 * t) - (2 * u) + (2 * w * (u - t)), Sum(a, -2 * u, b, 2 * w * (u - t), c, 2 * t));
        return (new PointD(over.X / under, over.Y / under), new PointD((dOver.X * under) - (over.X * dUnder), (dOver.Y * under) - (over.Y * dUnder)));
    }

    private static (PointD, PointD) Cubic(PointD a, PointD b, PointD c, PointD d, double t)
    {
        var u = 1 - t;
        var at = Sum(a, u * u * u, b, 3 * u * u * t, c, 3 * u * t * t) + new PointD(d.X * t * t * t, d.Y * t * t * t);
        var way = Sum(a, -u * u, b, (u * u) - (2 * u * t), c, (2 * u * t) - (t * t)) + new PointD(d.X * t * t, d.Y * t * t);
        return (at, way);
    }

    private static PointD Sum(PointD a, double x, PointD b, double y, PointD c, double z) =>
        new((a.X * x) + (b.X * y) + (c.X * z), (a.Y * x) + (b.Y * y) + (c.Y * z));
}
