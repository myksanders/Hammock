using System.Numerics;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// The noise node's fibres and scratches (ADR 0059): thin strands scattered over the card, each drawn where it lies rather than
/// searched for at every pixel. Where a strand is, how long and how bent comes from the cell of the card it starts in, so the
/// same strands are there on screen and in print. One thinner than a pixel is drawn a pixel wide and as much fainter.
/// </summary>
internal static class Strands
{
    // Fibres are half as bright again as the paper or half as dark, and bend; scratches are light on black, mostly faint.
    private readonly record struct Look(int PerCell, double Width, double Bow, double Strength);

    private static readonly Look Fibre = new(PerCell: 26, Width: 0.04, Bow: 0.14, Strength: 0.34);
    private static readonly Look Scratch = new(PerCell: 14, Width: 0.013, Bow: 0.015, Strength: 1);

    // Strands shorter than this many pixels have faded into the grey they average to.
    private const double Shortest = 4;

    public static SKImage Draw(EffectRaster r, NoiseEffect noise)
    {
        var (width, height) = (r.Width, r.Height);
        var fibres = noise.Kind == LookNoise.Fibres;
        var look = fibres ? Fibre : Scratch;
        var values = new float[width * height];
        var weight = Enumerable.Range(0, noise.Detail).Sum(o => 1 / Math.Pow(2, o));
        for (var octave = 0; octave < noise.Detail; octave++)
        {
            var size = noise.Size.Points / Math.Pow(2, octave);
            var keep = Math.Clamp((size * r.Scale / Shortest) - 1, 0, 1);
            if (keep > 0)
            {
                Scatter(r, noise, look, size, look.Strength * keep / Math.Pow(2, octave) / (fibres ? Math.Sqrt(weight) : 1), Noise.Mix(noise.Seed, (uint)octave + 77), values);
            }
        }

        var pixels = new Vector4[values.Length];
        Bands.For(width, height, (from, to) =>
        {
            for (var i = from * width; i < to * width; i++)
            {
                var grey = Math.Clamp(fibres ? 0.5f + values[i] : values[i], 0, 1);
                pixels[i] = new Vector4(grey, grey, grey, 1);
            }
        });
        return EffectNodes.WriteBlended(r, pixels);
    }

    private static void Scatter(EffectRaster r, NoiseEffect noise, Look look, double size, double strength, uint seed, float[] values)
    {
        var (width, height) = (r.Width, r.Height);
        var scale = r.Scale;
        var spread = Math.PI / Math.Max(1, noise.Stretch);
        var towards = noise.Angle * Math.PI / 180;
        var fibres = noise.Kind == LookNoise.Fibres;

        // The longest strand is 1.4 cells: from its middle it reaches less than one cell away, bend and all.
        var (left, right) = ((long)Math.Floor(r.Area.X / size) - 1, (long)Math.Floor(r.Area.Right / size) + 1);
        Bands.For(width, height, (from, to) =>
        {
            var top = (long)Math.Floor((r.Area.Y + (from / r.ScaleY)) / size) - 1;
            var bottom = (long)Math.Floor((r.Area.Y + (to / r.ScaleY)) / size) + 1;
            for (var cy = top; cy <= bottom; cy++)
            {
                for (var cx = left; cx <= right; cx++)
                {
                    for (var n = 0; n < look.PerCell; n++)
                    {
                        double Pick(uint channel) => Noise.Random(cx, cy, Noise.Mix(seed, (uint)n), channel);
                        var angle = towards + ((Pick(2) - 0.5) * spread);
                        var long_ = size * (0.6 + (0.8 * Pick(3))) * scale;
                        var level = Pick(5);
                        var bright = fibres ? (level < 0.42 ? -1 : 1) * (0.45 + (0.55 * Pick(6))) : level * level * level;
                        Strand(
                            values, width, from, to,
                            (((cx + Pick(0)) * size) - r.Area.X) * r.ScaleX, (((cy + Pick(1)) * size) - r.Area.Y) * r.ScaleY,
                            Math.Cos(angle), -Math.Sin(angle), long_, look.Width * size * scale * (0.6 + (0.8 * Pick(7))),
                            look.Bow * long_ * ((2 * Pick(4)) - 1), (float)(bright * strength));
                    }
                }
            }
        });
    }

    // One strand, in pixels: a shallow arch about its middle, thinning out towards its ends.
    private static void Strand(float[] values, int width, int from, int to, double mx, double my, double dx, double dy, double length, double thick, double bow, float level)
    {
        var half = length / 2;
        var wide = Math.Max(thick, 1);
        level *= (float)(thick / wide);
        var beside = (wide / 2) + 0.5;
        var (low, high) = (Math.Min(0, bow) - beside, Math.Max(0, bow) + beside);

        // Its box, turned with it: along from −half to half, and across from low to high.
        var tall = (Math.Abs(dy) * half) + (Math.Abs(dx) * Math.Max(-low, high));
        var (y0, y1) = (Math.Max(from, (int)Math.Floor(my - tall)), Math.Min(to - 1, (int)Math.Ceiling(my + tall)));
        for (var y = y0; y <= y1; y++)
        {
            // Along = ax·dx + ay·dy and across = ay·dx − ax·dy are both straight in x: where each is within bounds.
            var ay = y + 0.5 - my;
            var (x0, x1) = (0.0, width - 1.0);
            if (!Within(dx, ay * dy, -half, half, ref x0, ref x1, mx) || !Within(-dy, ay * dx, low, high, ref x0, ref x1, mx))
            {
                continue;
            }

            for (var x = (int)Math.Ceiling(x0); x <= (int)Math.Floor(x1); x++)
            {
                var ax = x + 0.5 - mx;
                var along = ((ax * dx) + (ay * dy)) / half;
                var across = (ay * dx) - (ax * dy);
                var off = Math.Abs(across - (bow * (1 - (along * along))));
                var cover = Math.Min(1, beside - off);
                if (cover > 0)
                {
                    values[(y * width) + x] += level * (float)(cover * Math.Min(1, (1 - Math.Abs(along)) * 4));
                }
            }
        }
    }

    // Narrows x0..x1, pixel numbers, to where slope · (x + 0.5 − mx) + at lies from low to high.
    private static bool Within(double slope, double at, double low, double high, ref double x0, ref double x1, double mx)
    {
        if (Math.Abs(slope) < 1e-9)
        {
            return at >= low && at <= high;
        }

        var (a, b) = ((low - at) / slope, (high - at) / slope);
        x0 = Math.Max(x0, Math.Min(a, b) + mx - 0.5);
        x1 = Math.Min(x1, Math.Max(a, b) + mx - 0.5);
        return x0 <= x1;
    }
}
