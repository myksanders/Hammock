using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Points along a shape's outline (<see cref="EdgePoints"/>).</summary>
internal static class EdgePlaces
{
    public static (IReadOnlyList<LookPlace> Places, bool IsCut) Of(EdgePoints e, IReadOnlyList<DrawOp> layer, IRenderSources sources)
    {
        if (e.Count <= 0)
        {
            return ([], false);
        }

        // Inside or outside a shape is along the outline of a smaller or larger one, so the gaps stay even; beside an open line
        // there is no such shape, and each point moves over.
        using var line = LookShapes.Line(e.Shape, layer, sources);
        var tracks = Track.Of(line);
        var beside = e.Inset.Points;
        if (beside != 0 && tracks.Count > 0 && tracks.All(t => t.IsClosed))
        {
            using var moved = LookShapes.Path(new OffsetShape(e.Shape, -e.Inset), layer, sources);
            (tracks, beside) = (Track.Of(moved), 0);
        }

        var stretches = tracks.Select(t => new Stretches(t, e.OnCorners)).ToList();
        var counts = e.Count is { } count
            ? Shared(stretches, count)
            : [.. stretches.Select(s => s.CountFor(e.Spacing))];

        var places = new List<LookPlace>();
        for (var i = 0; i < tracks.Count; i++)
        {
            foreach (var along in stretches[i].Places(counts[i], e.Spacing, e.Shift))
            {
                if (places.Count == LookPoints.Most)
                {
                    return (places, true);
                }

                var (at, outwards) = (tracks[i].Point(along), tracks[i].Out(along));
                places.Add(new LookPlace(at.X - (outwards.X * beside), at.Y - (outwards.Y * beside), e.Upright ? 0 : LookPlaces.Turned(outwards.X, outwards.Y), 1));
            }
        }

        return (places, false);
    }

    // The points shared between the pieces by their lengths, one at a time to whichever has least for its length, so that the shares are
    // whole and as fair as whole ones can be.
    private static int[] Shared(List<Stretches> pieces, int count)
    {
        var shares = new int[pieces.Count];
        var next = new PriorityQueue<int, (double, int)>();
        for (var i = 0; i < pieces.Count; i++)
        {
            next.Enqueue(i, (-pieces[i].Length, i));
        }

        for (var given = 0; given < count && next.TryDequeue(out var i, out _); given++)
        {
            shares[i]++;
            next.Enqueue(i, (-pieces[i].Length / ((2 * shares[i]) + 1), i));
        }

        return shares;
    }

    // A piece of the outline, cut at its corners when they are to have a point each.
    private sealed class Stretches
    {
        private readonly Track _track;
        private readonly List<(double From, double Length)> _all = [];

        public Stretches(Track track, bool onCorners)
        {
            _track = track;
            var corners = onCorners ? track.Corners() : [];
            if (track.IsClosed)
            {
                for (var i = 0; i < corners.Count; i++)
                {
                    _all.Add((corners[i], (i + 1 < corners.Count ? corners[i + 1] : corners[0] + track.Length) - corners[i]));
                }
            }
            else
            {
                corners = [0, .. corners, track.Length];
                _all.AddRange(corners.Zip(corners.Skip(1), (a, b) => (a, b - a)));
            }

            if (_all.Count == 0)
            {
                _all.Add((0, track.Length));
            }
        }

        public double Length => _track.Length;

        // An open line has a point at each end; a closed one's last gap ends where it began.
        private int Ends => _track.IsClosed ? 0 : 1;

        public int CountFor(Length spacing) =>
            (int)Math.Min(LookPoints.Most + 1, _all.Sum(s => Gaps(s.Length, spacing)) + Ends);

        private static double Gaps(double length, Length spacing) => Math.Max(1, Math.Round(length / spacing.Points));

        /// <summary>How far along the piece each of its <paramref name="count"/> points is.</summary>
        public IEnumerable<double> Places(int count, Length spacing, double shift)
        {
            if (count <= 0)
            {
                yield break;
            }

            var gaps = count - Ends;
            if (gaps == 0)
            {
                yield return _track.Length / 2; // one point on a line
                yield break;
            }

            // Fewer points than corners: no corner is worth more than another, so they go evenly.
            var whole = (From: 0.0, _track.Length);
            var stretches = gaps < _all.Count ? [whole] : _all;
            var shares = stretches.Count == 1 ? [gaps] : spacing > Model.Units.Length.Zero ? [.. stretches.Select(s => (int)Math.Min(LookPoints.Most + 1, Gaps(s.Length, spacing)))] : Shares(stretches, gaps);
            for (var i = 0; i < stretches.Count; i++)
            {
                for (var n = 0; n < shares[i]; n++)
                {
                    yield return stretches[i].From + (stretches[i].Length * (n + shift) / shares[i]);
                }
            }

            if (Ends > 0 && shift == 0)
            {
                yield return _track.Length;
            }
        }

        // Every stretch has a gap; each one more goes to whichever has the widest.
        private static int[] Shares(List<(double From, double Length)> stretches, int gaps)
        {
            var shares = Enumerable.Repeat(1, stretches.Count).ToArray();
            var widest = new PriorityQueue<int, (double, int)>(stretches.Select((s, i) => (i, (-s.Length, i))));
            for (var given = stretches.Count; given < gaps; given++)
            {
                var i = widest.Dequeue();
                shares[i]++;
                widest.Enqueue(i, (-stretches[i].Length / shares[i], i));
            }

            return shares;
        }
    }
}
