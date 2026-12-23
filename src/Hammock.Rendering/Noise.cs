using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// The noise node's grey (ADR 0047), worked out for each pixel from where it lies on the card, so a card's noise is
/// the same on screen and in print, at every zoom, and from any part of it. Plain integer hashing, so it is the same
/// on every computer.
/// </summary>
internal static class Noise
{
    public static SKImage Draw(EffectRaster r, NoiseEffect noise)
    {
        var (width, height) = (r.Width, r.Height);
        var pixels = new byte[width * height * 4];
        var size = noise.Size.Points;
        Parallel.For(0, height, y =>
        {
            var v = (r.Area.Y + ((y + 0.5) / r.ScaleY)) / size;
            for (var x = 0; x < width; x++)
            {
                var u = (r.Area.X + ((x + 0.5) / r.ScaleX)) / size;
                var grey = (byte)Math.Round(255 * Math.Clamp(At(noise, u, v), 0, 1));
                var p = ((y * width) + x) * 4;
                (pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]) = (grey, grey, grey, 255);
            }
        });

        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        return SKImage.FromPixelCopy(info, pixels) ?? throw new InvalidOperationException("Can't make a noise picture.");
    }

    /// <summary>The noise at (<paramref name="u"/>, <paramref name="v"/>) in cells: 0 to 1, layers of detail added in halves.</summary>
    public static double At(NoiseEffect noise, double u, double v)
    {
        ArgumentNullException.ThrowIfNull(noise);
        var (sum, weight, amplitude, frequency) = (0.0, 0.0, 1.0, 1.0);
        for (var octave = 0; octave < noise.Detail; octave++)
        {
            var seed = Mix(noise.Seed, (uint)octave);
            sum += amplitude * (noise.Kind == LookNoise.Cellular ? Cellular(u * frequency, v * frequency, seed) : Value(u * frequency, v * frequency, seed));
            weight += amplitude;
            amplitude /= 2;
            frequency *= 2;
        }

        return sum / weight;
    }

    // Random values at whole cells, blended smoothly between.
    private static double Value(double u, double v, uint seed)
    {
        var (x, y) = (Math.Floor(u), Math.Floor(v));
        var (fx, fy) = (Smooth(u - x), Smooth(v - y));
        var (ix, iy) = ((long)x, (long)y);
        var top = Lerp(Random(ix, iy, seed, 0), Random(ix + 1, iy, seed, 0), fx);
        var bottom = Lerp(Random(ix, iy + 1, seed, 0), Random(ix + 1, iy + 1, seed, 0), fx);
        return Lerp(top, bottom, fy);
    }

    // A random point in each cell; the distance to the nearest one, 0 at the points and about 1 between them.
    private static double Cellular(double u, double v, uint seed)
    {
        var (ix, iy) = ((long)Math.Floor(u), (long)Math.Floor(v));
        var nearest = double.MaxValue;
        for (var dy = -1; dy <= 1; dy++)
        {
            for (var dx = -1; dx <= 1; dx++)
            {
                var (cx, cy) = (ix + dx, iy + dy);
                var (px, py) = (cx + Random(cx, cy, seed, 1), cy + Random(cx, cy, seed, 2));
                nearest = Math.Min(nearest, ((px - u) * (px - u)) + ((py - v) * (py - v)));
            }
        }

        return Math.Sqrt(nearest);
    }

    private static double Smooth(double t) => t * t * (3 - (2 * t));

    private static double Lerp(double a, double b, double t) => a + ((b - a) * t);

    private static double Random(long x, long y, uint seed, uint channel) =>
        Mix(Mix(Mix(seed, unchecked((uint)x)), unchecked((uint)y)), channel) / (double)uint.MaxValue;

    // Murmur3's finaliser over the two values: small changes in either scatter every bit.
    private static uint Mix(uint a, uint b)
    {
        unchecked
        {
            var h = a ^ (b * 0x9E3779B9u);
            h ^= h >> 16;
            h *= 0x85EBCA6Bu;
            h ^= h >> 13;
            h *= 0xC2B2AE35u;
            h ^= h >> 16;
            return h;
        }
    }
}
