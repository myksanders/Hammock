using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Points strewn in a shape (<see cref="ScatterPoints"/>). Each looks at several places drawn by lot and takes the one furthest from those before
/// it, so they spread as leaves do rather than clump, and nothing after a point ever moves it.
/// </summary>
internal static class ScatterPlaces
{
    // How many places a point chooses from, and how many it tries for one far enough from the others before there is no room left.
    private const int Choices = 12, Tries = 400;

    // The shape is cut into this many strips, whatever its size, to draw places in it evenly.
    private const int Strips = 720;

    public static IReadOnlyList<LookPlace> Of(ScatterPoints s, LookGeometry geometry)
    {
        if (s.Count <= 0)
        {
            return [];
        }

        using var path = geometry.Path(s.Shape);
        var ground = new Ground(path);
        var (xs, ys, count) = (new double[s.Count], new double[s.Count], 0);
        var apart = s.Apart.Points * s.Apart.Points;
        while (count < s.Count && !ground.IsEmpty)
        {
            var (best, bestX, bestY) = (-1.0, 0.0, 0.0);
            for (var t = 0; t < Tries && (t < Choices || best < apart); t++)
            {
                var (x, y) = ground.At(Seeds.Part(s.Seed, count, 2 * t), Seeds.Part(s.Seed, count, (2 * t) + 1));
                var near = Nearest(xs, ys, count, x, y);
                if (near > best)
                {
                    (best, bestX, bestY) = (near, x, y);
                }
            }

            if (count > 0 && best < apart)
            {
                break; // full
            }

            (xs[count], ys[count]) = (bestX, bestY);
            count++;
        }

        return [.. Enumerable.Range(0, count).Select(i => new LookPlace(xs[i], ys[i], 0, 1))];
    }

    private static double Nearest(double[] xs, double[] ys, int count, double x, double y)
    {
        var nearest = double.MaxValue;
        for (var i = 0; i < count; i++)
        {
            var (dx, dy) = (xs[i] - x, ys[i] - y);
            nearest = Math.Min(nearest, (dx * dx) + (dy * dy));
        }

        return nearest;
    }

    // What a shape fills, as rows of stretches: a place is drawn by its share of their length, so a thin ring takes no longer than a disc.
    private sealed class Ground
    {
        private readonly List<(double Y, double Left, double Right, double Before)> _stretches = [];
        private readonly double _strip;
        private readonly double _all;

        public Ground(SKPath path)
        {
            using var simple = path.Simplify() ?? new SKPath(path); // crosses itself nowhere: inside is after every odd crossing
            var lines = Track.Of(simple).SelectMany(t => t.Lines()).Where(l => l.From.Y != l.To.Y).ToList();
            if (lines.Count == 0)
            {
                return;
            }

            var top = lines.Min(l => Math.Min(l.From.Y, l.To.Y));
            _strip = (lines.Max(l => Math.Max(l.From.Y, l.To.Y)) - top) / Strips;
            var crossings = Enumerable.Range(0, Strips).Select(_ => new List<double>()).ToArray();
            foreach (var (from, to) in lines)
            {
                var (a, b) = from.Y < to.Y ? (from, to) : (to, from);
                for (var row = Math.Max(0, (int)Math.Ceiling(((a.Y - top) / _strip) - 0.5)); row < Strips; row++)
                {
                    var y = top + ((row + 0.5) * _strip);
                    if (y >= b.Y)
                    {
                        break;
                    }

                    if (y >= a.Y)
                    {
                        crossings[row].Add(a.X + ((b.X - a.X) * (y - a.Y) / (b.Y - a.Y)));
                    }
                }
            }

            for (var row = 0; row < Strips; row++)
            {
                var across = crossings[row];
                across.Sort();
                for (var i = 0; i + 1 < across.Count; i += 2)
                {
                    if (across[i + 1] > across[i])
                    {
                        _stretches.Add((top + ((row + 0.5) * _strip), across[i], across[i + 1], _all));
                        _all += across[i + 1] - across[i];
                    }
                }
            }
        }

        public bool IsEmpty => _all <= 0;

        /// <summary>The place that <paramref name="along"/> (0 to 1) of the shape's area comes before, and <paramref name="within"/> of its strip down.</summary>
        public (double X, double Y) At(double along, double within)
        {
            var at = along * _all;
            var (low, high) = (0, _stretches.Count - 1);
            while (low < high)
            {
                var middle = (low + high + 1) / 2;
                (low, high) = _stretches[middle].Before <= at ? (middle, high) : (low, middle - 1);
            }

            var s = _stretches[low];
            return (Math.Min(s.Left + (at - s.Before), s.Right), s.Y + ((within - 0.5) * _strip));
        }
    }
}
