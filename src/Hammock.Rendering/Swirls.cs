using System.Numerics;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Long streaks around a middle or out from it. The input is read along circles, or along rays, keeping the sum of all before each
/// point; the average over any stretch of a circle or ray is then the difference of two sums, however long the stretch is.
/// </summary>
internal static class Swirls
{
    // Readings kept, at most: for each pixel drawn, and in all.
    private const long MostEach = 6;
    private const long Most = 16_000_000;

    public static SKImage Draw(EffectRaster r, StreakBlurEffect s, Vector2 middle, double half)
    {
        // How near and far from the middle the drawing's pixels are, and the input's.
        var (nx, ny) = (Math.Max(0, Math.Max(-middle.X, middle.X - r.Width)), Math.Max(0, Math.Max(-middle.Y, middle.Y - r.Height)));
        var (fx, fy) = (Math.Max(Math.Abs(middle.X), Math.Abs(r.Width - middle.X)), Math.Max(Math.Abs(middle.Y), Math.Abs(r.Height - middle.Y)));
        var (near, far) = (Math.Sqrt((nx * nx) + (ny * ny)), Math.Sqrt((fx * fx) + (fy * fy)) + 1);
        var reach = s.Way == LookStreak.OutFromMiddle ? Math.Exp(half) : 1;
        var painted = double.PositiveInfinity;
        if (EffectMeasure.Painted(s.Picture, r.Boxes) is { } box)
        {
            var (x, y) = (((box.X - r.Area.X) * r.ScaleX) - middle.X, ((box.Y - r.Area.Y) * r.ScaleY) - middle.Y);
            var (x1, y1) = (x + (box.Width * r.ScaleX), y + (box.Height * r.ScaleY));
            painted = Math.Sqrt(Math.Pow(Math.Max(Math.Abs(x), Math.Abs(x1)), 2) + Math.Pow(Math.Max(Math.Abs(y), Math.Abs(y1)), 2)) + 1;
            far = Math.Min(far, painted * reach);
        }

        if (far <= near)
        {
            return r.Paint(_ => { });
        }

        var input = Reader.Of(r, s.Picture, middle, Math.Min(far * reach, painted));
        var most = Math.Min(MostEach * r.Width * r.Height, Most);
        Func<double, double, Vector4> average = s.Way == LookStreak.OutFromMiddle
            ? Rays(input, near, far, half, Math.Min(far * reach, painted), most, endless: double.IsPositiveInfinity(painted))
            : Circles(input, near, far, half, most);
        var result = new Vector4[r.Width * r.Height];
        Bands.For(r.Width, r.Height, (from, to) =>
        {
            for (var y = from; y < to; y++)
            {
                for (var x = 0; x < r.Width; x++)
                {
                    var (dx, dy) = (x + 0.5 - middle.X, y + 0.5 - middle.Y);
                    var distance = Math.Sqrt((dx * dx) + (dy * dy));
                    if (distance < far)
                    {
                        var turn = Math.Atan2(dy, dx) / (2 * Math.PI);
                        result[(y * r.Width) + x] = average(distance, turn < 0 ? turn + 1 : turn);
                    }
                }
            }
        });
        return EffectNodes.WriteBlended(r, result);
    }

    // The average around the middle at a distance, half (in radians) either side of a turn (0 to 1).
    private static Func<double, double, Vector4> Circles(Reader input, double near, double far, double half, long most)
    {
        var first = Math.Max(0, Math.Floor(near) - 1);
        var count = (int)Math.Ceiling(far - first) + 2;
        var limit = Math.Max(64, most / count);
        var circles = new Vector4[count][];
        Bands.For((int)Math.Min(limit, Math.Ceiling(2 * Math.PI * far)), count, (from, to) =>
        {
            for (var c = from; c < to; c++)
            {
                var radius = first + c;
                var n = (int)Math.Clamp(Math.Ceiling(2 * Math.PI * radius), 8, limit);
                var sums = new Vector4[n + 1];
                for (var i = 0; i < n; i++)
                {
                    var (sin, cos) = Math.SinCos((i + 0.5) * 2 * Math.PI / n);
                    sums[i + 1] = sums[i] + input.At(cos * radius, sin * radius);
                }

                circles[c] = sums;
            }
        });

        return (distance, turn) =>
        {
            var at = distance - first;
            var c = Math.Min((int)at, count - 2);
            return Vector4.Lerp(Along(circles[c], turn), Along(circles[c + 1], turn), (float)(at - c));
        };

        Vector4 Along(Vector4[] sums, double turn)
        {
            var n = sums.Length - 1;
            var wide = Math.Clamp(half / Math.PI * n, 1, n);
            return (Sum(sums, (turn * n) + (wide / 2)) - Sum(sums, (turn * n) - (wide / 2))) / (float)wide;
        }

        static Vector4 Sum(Vector4[] sums, double to)
        {
            var n = sums.Length - 1;
            var round = Math.Floor(to / n);
            return (sums[n] * (float)round) + Between(sums, to - (round * n));
        }
    }

    // The average out from the middle at a turn, from distance / e^half to distance · e^half: as much longer as it is further out.
    private static Func<double, double, Vector4> Rays(Reader input, double near, double far, double half, double last, long most, bool endless)
    {
        // Along a ray, a reading every pixel as far as the drawing goes, and further apart beyond it, where streaks are longer still.
        const double Nearest = 0.5;
        var start = Math.Max(Nearest, (near * Math.Exp(-half)) - 1);
        var inner = (int)Math.Ceiling(Math.Max(0, Math.Min(far, last) - start)) + 1;
        var edge = start + inner - 1;
        var ratio = Math.Log(1 + (1 / edge));
        var count = inner + (int)Math.Ceiling(Math.Max(0, Math.Log(last / edge)) / ratio) + 1;
        double DistanceOf(int i) => i < inner ? start + i : edge * Math.Exp((i - inner + 1) * ratio);
        var logs = new double[count];
        for (var i = 0; i < count; i++)
        {
            logs[i] = Math.Log(DistanceOf(i));
        }

        var rays = (int)Math.Clamp(Math.Ceiling(2 * Math.PI * far), 16, Math.Max(256, most / count));
        var sums = new Vector4[(long)rays * count];
        var ends = new (Vector4 First, Vector4 Last)[rays];
        Bands.For(count, rays, (from, to) =>
        {
            for (var ray = from; ray < to; ray++)
            {
                var (sin, cos) = Math.SinCos(ray * 2 * Math.PI / rays);
                var row = ray * count;
                var before = input.At(cos * start, sin * start);
                ends[ray].First = before;
                for (var i = 1; i < count; i++)
                {
                    var distance = DistanceOf(i);
                    var here = input.At(cos * distance, sin * distance);
                    sums[row + i] = sums[row + i - 1] + ((before + here) * (float)((logs[i] - logs[i - 1]) / 2));
                    before = here;
                }

                ends[ray].Last = endless ? before : default;
            }
        });

        return (distance, turn) =>
        {
            var log = Math.Log(Math.Max(distance, 1e-3));
            var at = turn * rays;
            var ray = (int)at;
            var part = (float)(at - ray);
            ray %= rays;
            var next = ray + 1 == rays ? 0 : ray + 1;
            var (low, high) = (log - half, log + half);
            return Vector4.Lerp(Sum(ray, high) - Sum(ray, low), Sum(next, high) - Sum(next, low), part) / (float)(2 * half);
        };

        // The sum along a ray up to a distance, given as its logarithm.
        Vector4 Sum(int ray, double log)
        {
            var row = ray * count;
            if (log <= logs[0])
            {
                return ends[ray].First * (float)(log - logs[0]);
            }

            if (log >= logs[count - 1])
            {
                return sums[row + count - 1] + (ends[ray].Last * (float)(log - logs[count - 1]));
            }

            var distance = Math.Exp(log);
            var i = distance < edge ? (int)(distance - start) : inner - 1 + (int)((log - logs[inner - 1]) / ratio);
            i = Math.Clamp(i, 0, count - 2);
            var part = Math.Clamp((log - logs[i]) / (logs[i + 1] - logs[i]), 0, 1);
            return Vector4.Lerp(sums[row + i], sums[row + i + 1], (float)part);
        }
    }

    private static Vector4 Between(Vector4[] sums, double at)
    {
        var i = Math.Clamp((int)at, 0, sums.Length - 2);
        return Vector4.Lerp(sums[i], sums[i + 1], (float)(at - i));
    }

    /// <summary>
    /// The input by where it is from the middle, in the drawing's pixels: as sharp as the drawing within it, and as coarse as it takes
    /// further out to be no more than a few times the work, where only long streaks reach.
    /// </summary>
    private sealed class Reader
    {
        private readonly Vector2 _middle;
        private readonly Moves.Window? _here;
        private readonly Moves.Window? _around;
        private readonly RectD _drawn;
        private readonly RectD _wide;
        private readonly double _scaleX;
        private readonly double _scaleY;

        private Reader(Vector2 middle, Moves.Window? here, RectD drawn, Moves.Window? around, RectD wide, double scaleX, double scaleY) =>
            (_middle, _here, _drawn, _around, _wide, _scaleX, _scaleY) = (middle, here, drawn, around, wide, scaleX, scaleY);

        public static Reader Of(EffectRaster r, Effect input, Vector2 middle, double radius)
        {
            var here = Moves.Window.Of(r, input, 1, 1);
            var drawn = new RectD(0, 0, r.Width, r.Height);
            var wide = new RectD(middle.X - radius, middle.Y - radius, 2 * radius, 2 * radius);
            if (EffectMeasure.Painted(input, r.Boxes) is { } p)
            {
                var painted = new RectD(((p.X - r.Area.X) * r.ScaleX) - 1, ((p.Y - r.Area.Y) * r.ScaleY) - 1, (p.Width * r.ScaleX) + 2, (p.Height * r.ScaleY) + 2);
                wide = EffectPictures.Intersect(wide, painted) ?? default;
            }

            if (wide.IsEmpty || (wide.X >= 0 && wide.Y >= 0 && wide.Right <= r.Width && wide.Bottom <= r.Height))
            {
                return new Reader(middle, here, drawn, null, default, 1, 1);
            }

            var less = Math.Min(1, Math.Sqrt(2.0 * r.Width * r.Height / (wide.Width * wide.Height)));
            var (width, height) = ((int)Math.Clamp(Math.Ceiling(wide.Width * less), 1, 16384), (int)Math.Clamp(Math.Ceiling(wide.Height * less), 1, 16384));
            var area = new RectD(r.Area.X + (wide.X / r.ScaleX), r.Area.Y + (wide.Y / r.ScaleY), wide.Width / r.ScaleX, wide.Height / r.ScaleY);
            using var image = r.Elsewhere(input, area, width, height);
            return new Reader(middle, here, drawn, Moves.Window.Of(image, endless: true), wide, width / wide.Width, height / wide.Height);
        }

        public Vector4 At(double x, double y)
        {
            (x, y) = (x + _middle.X, y + _middle.Y);
            if (x >= _drawn.X && y >= _drawn.Y && x <= _drawn.Right && y <= _drawn.Bottom)
            {
                return _here?.At(x, y) ?? default;
            }

            return _around is { } around && x >= _wide.X && y >= _wide.Y && x <= _wide.Right && y <= _wide.Bottom
                ? around.At((x - _wide.X) * _scaleX, (y - _wide.Y) * _scaleY)
                : default;
        }
    }
}
