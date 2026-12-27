using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Outlines worked over along their length: torn, cut by hand, or broken into dashes. All stay vectors.</summary>
internal static class Edges
{
    /// <summary>The outline of <paramref name="path"/> made uneven (<see cref="RoughShape"/>); what is open stays open.</summary>
    public static SKPath Rough(SKPath path, RoughShape rough)
    {
        var amount = rough.Amount.Points;
        if (amount <= 0)
        {
            return new SKPath(path);
        }

        var result = new SKPath { FillType = SKPathFillType.Winding };
        var piece = 0;
        foreach (var track in Track.Of(path))
        {
            var along = rough.IsCut ? Snips(track, rough, piece) : Tears(track, rough);
            var bumps = Bumps(track, rough, piece);
            var moved = along.Select(at => (At: at, By: amount * bumps(at))).ToList();
            var corners = track.Corners().Select(c => Corner.On(track, c)).Select(c => (Corner: c, Lost: c.Lost(moved, track))).ToList();
            var points = new List<SKPoint>();
            foreach (var (at, by) in moved)
            {
                if (!corners.Any(c => c.Corner.Away(at, track) is var away && (away > 0 ? away <= c.Lost.After : -away <= c.Lost.Before)))
                {
                    var (p, outwards) = (track.Point(at), track.Out(at));
                    points.Add(new SKPoint((float)(p.X + (outwards.X * by)), (float)(p.Y + (outwards.Y * by))));
                }
            }

            if (points.Count >= 2)
            {
                // A hole goes the other way round, so that it stays one.
                if (track is { IsClosed: true, FillOnRight: false })
                {
                    points.Reverse();
                }

                result.AddPoly([.. points], track.IsClosed);
            }

            piece++;
        }

        return result;
    }

    // A corner, and how steeply its two sides part. Where a side moves over the line halfway between them, it would cross the other: from there to the
    // corner it is left out, and the tip is torn off instead of leaving a speck.
    private readonly record struct Corner(double At, double Slope, bool PointsOut)
    {
        public static Corner On(Track track, double at)
        {
            const double hair = Track.Near * 1.5; // past where the way at the corner itself is halfway between the two
            double Around(double s) => track.IsClosed ? ((s % track.Length) + track.Length) % track.Length : Math.Clamp(s, 0, track.Length);
            var (before, after, outwards) = (track.Way(Around(at - hair)), track.Way(Around(at + hair)), track.Out(Around(at - hair)));
            var turn = Math.Acos(Math.Clamp((before.X * after.X) + (before.Y * after.Y), -1, 1));
            return new(at, 1 / Math.Tan(Math.Max(turn, 1e-6) / 2), (after.X * outwards.X) + (after.Y * outwards.Y) < 0);
        }

        /// <summary>How far past the corner a place is, or before it when negative.</summary>
        public double Away(double at, Track track)
        {
            var away = at - At;
            return !track.IsClosed || Math.Abs(away) <= track.Length / 2 ? away : away - (Math.Sign(away) * track.Length);
        }

        /// <summary>How far before and after the corner its sides are left out; less than nothing where neither is.</summary>
        public (double Before, double After) Lost(List<(double At, double By)> moved, Track track)
        {
            var (before, after) = (-1.0, -1.0);
            foreach (var (at, by) in moved)
            {
                var away = Away(at, track);
                if ((PointsOut ? -by : by) > Math.Abs(away) * Slope)
                {
                    (before, after) = away > 0 ? (before, Math.Max(after, away)) : (Math.Max(before, -away), after);
                }
            }

            return (before, after);
        }
    }

    // Where a torn edge bends: several times within its smallest bump, and at every corner, so corners stay.
    private static List<double> Tears(Track track, RoughShape rough) => Steps(track, Math.Max(rough.Size.Points / 14, 0.12));

    // Where a hand-cut edge bends: about once a bump, never quite evenly, with a straight snip between.
    private static List<double> Snips(Track track, RoughShape rough, int piece)
    {
        var steps = Steps(track, rough.Size.Points);
        var corners = track.Corners();
        for (var i = 1; i < steps.Count - 1; i++)
        {
            if (!corners.Contains(steps[i]))
            {
                var room = Math.Min(steps[i] - steps[i - 1], steps[i + 1] - steps[i]);
                steps[i] += room * 0.6 * (Seeds.Part(rough.Seed, i, (piece * 8) + 7) - 0.5);
            }
        }

        return steps;
    }

    // Evenly along the track, from corner to corner.
    private static List<double> Steps(Track track, double about)
    {
        List<double> stops = [0, .. track.Corners().Where(c => c > 1e-6), track.Length];
        var steps = new List<double>();
        foreach (var (from, to) in stops.Zip(stops.Skip(1)))
        {
            var count = (int)Math.Clamp(Math.Round((to - from) / about), 1, 20_000);
            steps.AddRange(Enumerable.Range(0, count).Select(i => from + ((to - from) * i / count)));
        }

        if (!track.IsClosed)
        {
            steps.Add(track.Length);
        }

        return steps;
    }

    // How far out the edge goes at each place, from −1 to 1: bumps with smaller ones on them, a whole number of them round a closed piece so that
    // the end meets the start.
    private static Func<double, double> Bumps(Track track, RoughShape rough, int piece)
    {
        var levels = rough.IsCut ? 1 : 4;
        var around = (int)Math.Clamp(Math.Round(track.Length / rough.Size.Points), track.IsClosed ? 3 : 1, 100_000);
        return at =>
        {
            var (sum, all, share, count) = (0.0, 0.0, 1.0, around);
            for (var level = 0; level < levels; level++)
            {
                var place = at / track.Length * count;
                var from = (int)Math.Floor(place);
                var part = place - from;
                part = part * part * (3 - (2 * part));
                double Bump(int i) => (2 * Seeds.Part(rough.Seed, track.IsClosed ? ((i % count) + count) % count : i, (piece * 8) + level)) - 1;
                sum += share * (Bump(from) + ((Bump(from + 1) - Bump(from)) * part));
                (all, share, count) = (all + share, share * 0.55, count * 2);
            }

            // Bumps of several sizes rarely all go one way: stretched, they use the room they have.
            return Math.Clamp(sum / all * (levels > 1 ? 1.5 : 1), -1, 1);
        };
    }

    /// <summary>The dashes along <paramref name="line"/> (<see cref="DashShape"/>), as a shape to fill.</summary>
    public static SKPath Dashes(SKPath line, DashShape dashes)
    {
        using var middle = new SKPath();
        var (dash, gap) = (dashes.Dash.Points, dashes.Gap.Points);
        var ends = dashes.IsRound ? dashes.Width.Points : 0; // round ends make a dash longer, and the gap is what shows between them
        foreach (var track in Track.Of(line))
        {
            // A line begins and ends with a dash; round a closed piece a dash lies about the top middle.
            var step = dash + gap + ends;
            var count = track.IsClosed
                ? Math.Max(1, Math.Round(track.Length / step))
                : Math.Max(1, Math.Round((track.Length + gap + ends) / step));
            if (count > LookPoints.Most * 5)
            {
                continue; // dust
            }

            var whole = track.IsClosed ? count * step : (count * step) - gap - ends;
            var scale = track.Length / whole;
            if (track.IsClosed && gap + ends <= 0)
            {
                middle.AddPath(Along(track, 0, track.Length, true));
                continue;
            }

            for (var i = 0; i < count; i++)
            {
                var from = (i * step * scale) - (track.IsClosed ? dash * scale / 2 : 0);
                using var one = Along(track, from, from + (dash * scale), false);
                middle.AddPath(one);
            }
        }

        var band = LookShapes.Stroked(middle, (float)dashes.Width.Points, SKStrokeJoin.Miter, dashes.IsRound ? SKStrokeCap.Round : SKStrokeCap.Butt);
        band.FillType = SKPathFillType.Winding;
        return band;
    }

    private static SKPath Along(Track track, double from, double to, bool close)
    {
        var path = new SKPath();
        path.AddPoly([.. track.Between(from, to).Select(p => new SKPoint((float)p.X, (float)p.Y))], close);
        return path;
    }
}
