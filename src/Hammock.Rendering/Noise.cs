using System.Numerics;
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
        if (noise.Stretch != 1)
        {
            return DrawStretched(r, noise);
        }

        var (width, height) = (r.Width, r.Height);
        var pixels = new float[width * height * 4];
        var size = noise.Size.Points;
        var (cos, sin) = Direction(noise.Angle);
        Parallel.For(0, height, y =>
        {
            var py = (r.Area.Y + ((y + 0.5) / r.ScaleY)) / size;
            for (var x = 0; x < width; x++)
            {
                var px = (r.Area.X + ((x + 0.5) / r.ScaleX)) / size;
                var (u, v) = noise.Angle == 0 ? (px, py) : ((px * cos) + (py * sin), (py * cos) - (px * sin));
                var grey = (float)Math.Clamp(At(noise, u, v), 0, 1);
                var p = ((y * width) + x) * 4;
                (pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]) = (grey, grey, grey, 1);
            }
        });

        return EffectNodes.Write(r, pixels, width, height);
    }

    // The way along an angle, anticlockwise on a page whose y runs down.
    private static (double X, double Y) Direction(double angle) => (Math.Cos(angle * Math.PI / 180), -Math.Sin(angle * Math.PI / 180));

    // Streaks are often thinner than a pixel. Each pixel then averages the streaks across it, up to a few, and what is finer
    // still fades as an average of more would, so brushing looks as strong on screen as it prints.
    private static SKImage DrawStretched(EffectRaster r, NoiseEffect noise)
    {
        const int MostSamples = 6;
        var (width, height) = (r.Width, r.Height);
        var pixels = new Vector4[width * height];
        var size = noise.Size.Points;
        var (cos, sin) = Direction(noise.Angle);
        var middle = noise.Kind == LookNoise.Cellular ? 0.45 : 0.5;
        var layers = Enumerable.Range(0, noise.Detail).Select(octave =>
        {
            var frequency = Math.Pow(2, octave);
            var streak = size * r.Scale / frequency; // pixels across one
            var samples = (int)Math.Clamp(Math.Ceiling(1.5 / streak), 1, MostSamples);
            return (Frequency: frequency, Weight: 1 / frequency, Samples: samples, Keep: Math.Min(1, Math.Sqrt(streak * samples)), Seed: Mix(noise.Seed, (uint)octave));
        }).ToArray();
        var weight = layers.Sum(l => l.Weight);
        var pixel = 1 / (r.Scale * size);
        Bands.For(width, height, (from, to) =>
        {
            for (var y = from; y < to; y++)
            {
                var py = (r.Area.Y + ((y + 0.5) / r.ScaleY)) / size;
                for (var x = 0; x < width; x++)
                {
                    var px = (r.Area.X + ((x + 0.5) / r.ScaleX)) / size;
                    var (u, v) = (((px * cos) + (py * sin)) / noise.Stretch, (py * cos) - (px * sin));
                    var sum = 0.0;
                    foreach (var layer in layers)
                    {
                        var here = 0.0;
                        for (var s = 0; s < layer.Samples; s++)
                        {
                            var across = (v + (pixel * (((s + 0.5) / layer.Samples) - 0.5))) * layer.Frequency;
                            here += noise.Kind == LookNoise.Cellular ? Cellular(u * layer.Frequency, across, layer.Seed) : Value(u * layer.Frequency, across, layer.Seed);
                        }

                        sum += layer.Weight * (middle + (((here / layer.Samples) - middle) * layer.Keep));
                    }

                    var grey = (float)Math.Clamp(sum / weight, 0, 1);
                    pixels[(y * width) + x] = new Vector4(grey, grey, grey, 1);
                }
            }
        });
        return EffectNodes.WriteBlended(r, pixels);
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

    internal static double Random(long x, long y, uint seed, uint channel) =>
        Mix(Mix(Mix(seed, unchecked((uint)x)), unchecked((uint)y)), channel) / (double)uint.MaxValue;

    // Murmur3's finaliser over the two values: small changes in either scatter every bit.
    internal static uint Mix(uint a, uint b)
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
