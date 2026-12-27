using System.Numerics;

namespace Hammock.Rendering;

/// <summary>
/// A Gaussian blur in floats, for heights that are lit (ADR 0063): Skia's own works in bytes on the processor, whatever it is given. Four running
/// averages after each other come within a few thousandths of a Gaussian, at the same cost for every radius. Their widths aren't whole, so
/// the spread is exactly what is asked for (Gwosdek's extended box blur). Outside the picture nothing is.
/// </summary>
internal static class FineBlur
{
    // Even, so the last pass ends where the pixels were.
    private const int Passes = 4;

    // Columns are blurred this many at a time, side by side: a strip that stays in the processor's own memory.
    private const int Strip = 64;

    /// <summary>
    /// Blurs <paramref name="pixels"/>, premultiplied, where they are, by <paramref name="across"/> and <paramref name="down"/> pixels of standard
    /// deviation. In place, as at a high resolution a second set of pixels is hundreds of megabytes.
    /// </summary>
    public static void Apply(Vector4[] pixels, int width, int height, double across, double down)
    {
        var (rows, columns) = (Box.Of(across), Box.Of(down));
        Bands.For(width, height, (first, last) =>
        {
            var spare = new Vector4[width];
            for (var y = first; y < last; y++)
            {
                var row = pixels.AsSpan(y * width, width);
                for (var pass = 0; pass < Passes; pass += 2)
                {
                    Row(row, spare, rows);
                    Row(spare, row, rows);
                }
            }
        });
        Bands.For(height, width, (first, last) =>
        {
            var spare = new Vector4[Math.Min(Strip, last - first) * height];
            for (var x = first; x < last; x += Strip)
            {
                var wide = Math.Min(Strip, last - x);
                for (var pass = 0; pass < Passes; pass += 2)
                {
                    Columns(pixels.AsSpan(x), width, spare, wide, wide, height, columns);
                    Columns(spare, wide, pixels.AsSpan(x), width, wide, height, columns);
                }
            }
        });
    }

    // An average over 2 × Reach + 1 pixels, all of weight Inner, and one more each side of weight Outer.
    private readonly record struct Box(int Reach, float Inner, float Outer)
    {
        public static Box Of(double sigma)
        {
            var variance = sigma * sigma / Passes;
            var reach = (int)Math.Floor((Math.Sqrt((12 * variance) + 1) - 1) / 2);
            var more = ((2 * reach) + 1) * ((reach * (reach + 1.0)) - (3 * variance)) / (6 * (variance - ((reach + 1.0) * (reach + 1))));
            var all = (2 * reach) + 1 + (2 * more);
            return new Box(reach, (float)(1 / all), (float)(more / all));
        }
    }

    private static void Row(ReadOnlySpan<Vector4> from, Span<Vector4> to, Box box)
    {
        var width = from.Length;
        var sum = Vector4.Zero;
        for (var x = 0; x <= Math.Min(box.Reach, width - 1); x++)
        {
            sum += from[x];
        }

        for (var x = 0; x < width; x++)
        {
            var (before, after) = (x - box.Reach - 1, x + box.Reach + 1);
            var (left, right) = (before >= 0 ? from[before] : Vector4.Zero, after < width ? from[after] : Vector4.Zero);
            to[x] = (box.Inner * sum) + (box.Outer * (left + right));
            sum += right - (before + 1 >= 0 ? from[before + 1] : Vector4.Zero);
        }
    }

    // The strides are how many pixels lie from one row to the next in each.
    private static void Columns(ReadOnlySpan<Vector4> from, int fromStride, Span<Vector4> to, int toStride, int width, int height, Box box)
    {
        Span<Vector4> sums = stackalloc Vector4[Strip];
        Span<Vector4> nothing = stackalloc Vector4[Strip];
        sums.Clear();
        nothing.Clear();
        for (var y = 0; y <= Math.Min(box.Reach, height - 1); y++)
        {
            var row = from.Slice(y * fromStride, width);
            for (var x = 0; x < width; x++)
            {
                sums[x] += row[x];
            }
        }

        for (var y = 0; y < height; y++)
        {
            var above = Line(from, y - box.Reach - 1, nothing);
            var below = Line(from, y + box.Reach + 1, nothing);
            var leaving = Line(from, y - box.Reach, nothing);
            var result = to.Slice(y * toStride, width);
            for (var x = 0; x < width; x++)
            {
                result[x] = (box.Inner * sums[x]) + (box.Outer * (above[x] + below[x]));
                sums[x] += below[x] - leaving[x];
            }
        }

        ReadOnlySpan<Vector4> Line(ReadOnlySpan<Vector4> pixels, int y, ReadOnlySpan<Vector4> outside) =>
            y >= 0 && y < height ? pixels.Slice(y * fromStride, width) : outside[..width];
    }
}
