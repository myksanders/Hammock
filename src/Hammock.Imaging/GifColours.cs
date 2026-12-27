using System.Numerics;

namespace Hammock.Imaging;

/// <summary>Chooses the colours of a GIF's frame and which one, or which mix of two, each pixel gets (ADR 0064).</summary>
internal static class GifColours
{
    /// <summary>In place of a colour: this pixel isn't there.</summary>
    public const int Nothing = -1;

    private const int Most = 255; // and one for what isn't there

    // Colours are told apart to 6, 7 and 6 bits; the eye sees green best.
    private const int Cells = 1 << 19;

    // How much a step of red, green and blue counts.
    private static readonly Vector3 Weight = new(0.85f, 1.2f, 0.65f);

    /// <summary>The colours, 0xRRGGBB each, the place of each pixel's among them, and the place of <see cref="Nothing"/>, or -1 if every pixel is there.</summary>
    /// <param name="pixels">0xRRGGBB, or <see cref="Nothing"/>.</param>
    /// <param name="left">Where in the picture they are, so that the dots of a mix always fall in the same places.</param>
    public static (int[] Palette, byte[] Indices, int Nothing) Choose(int[] pixels, int left, int top, int width)
    {
        var cells = Count(pixels, out var anyMissing);
        var palette = cells.Count == 0 ? [Vector3.Zero] : Refine(cells, Split(cells));
        var colours = palette.Select(Packed).ToList();
        var nothing = anyMissing ? colours.Count : -1;
        if (anyMissing)
        {
            colours.Add(0);
        }

        // Each cell's best mix of two colours, once.
        var mixes = new int[Cells];
        var indices = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            if (pixels[i] == Nothing)
            {
                indices[i] = (byte)nothing;
                continue;
            }

            ref var mix = ref mixes[Cell(pixels[i])];
            if (mix == 0)
            {
                mix = Mix(Middle(Cell(pixels[i])), palette) | (1 << 30);
            }

            indices[i] = (byte)((mix >> 16 & 0xFF) > Threshold((i % width) + left, (i / width) + top) ? mix >> 8 : mix);
        }

        return ([.. colours], indices, nothing);
    }

    private static int Cell(int c) => (c >> 18 << 13) | ((c >> 9 & 0x7F) << 6) | (c >> 2 & 0x3F);

    private static Vector3 Middle(int cell) => Weight * new Vector3(((cell >> 13) * 4) + 1.5f, ((cell >> 6 & 0x7F) * 2) + 0.5f, ((cell & 0x3F) * 4) + 1.5f);

    private static int Packed(Vector3 weighted)
    {
        var c = Vector3.Clamp((weighted / Weight) + new Vector3(0.5f), Vector3.Zero, new Vector3(255));
        return ((int)c.X << 16) | ((int)c.Y << 8) | (int)c.Z;
    }

    // Jimenez' gradient noise: as even as a printer's screen, without its rows. 0 to 254.
    private static int Threshold(int x, int y)
    {
        var v = (0.06711056 * x) + (0.00583715 * y);
        v = 52.9829189 * (v - Math.Floor(v));
        return (int)(255 * (v - Math.Floor(v)));
    }

    // The colour nearest to it, and the one that, mixed in, comes nearer still: the first in the low byte, then the second, then how many of 255 dots are the second's.
    private static int Mix(Vector3 colour, Vector3[] palette)
    {
        var (first, least) = (0, float.MaxValue);
        for (var i = 0; i < palette.Length; i++)
        {
            var away = Vector3.DistanceSquared(colour, palette[i]);
            if (away < least)
            {
                (first, least) = (i, away);
            }
        }

        var (second, part) = (first, 0f);
        var rest = colour - palette[first];
        for (var i = 0; i < palette.Length; i++)
        {
            var way = palette[i] - palette[first];
            var length = way.LengthSquared();
            if (length < 0.01f)
            {
                continue;
            }

            var t = Math.Clamp(Vector3.Dot(rest, way) / length, 0, 0.5f);

            // Dots of two colours far apart are seen as dots.
            var error = (rest - (t * way)).LengthSquared() + (0.06f * t * (1 - t) * length);
            if (error < least)
            {
                (second, part, least) = (i, t, error);
            }
        }

        return first | (second << 8) | ((int)MathF.Round(part * 255) << 16);
    }

    private static List<(Vector3 Colour, float Count)> Count(int[] pixels, out bool anyMissing)
    {
        anyMissing = false;
        var counts = new int[Cells];
        foreach (var pixel in pixels)
        {
            if (pixel == Nothing)
            {
                anyMissing = true;
            }
            else
            {
                counts[Cell(pixel)]++;
            }
        }

        var cells = new List<(Vector3, float)>();
        for (var i = 0; i < Cells; i++)
        {
            if (counts[i] > 0)
            {
                // Less than its share: a few bright glints matter more than how many they are.
                cells.Add((Middle(i), MathF.Pow(counts[i], 0.7f)));
            }
        }

        return cells;
    }

    // Halves the box with the most spread, again and again, where that leaves the least.
    private static Vector3[] Split(List<(Vector3 Colour, float Count)> cells)
    {
        var all = cells.ToArray();
        var boxes = new PriorityQueue<(int From, int To), float>();
        var done = new List<(int From, int To)>();
        Add(0, all.Length);
        while (boxes.Count > 0 && boxes.Count + done.Count < Most)
        {
            var (from, to) = boxes.Dequeue();
            var (mean, spread, _) = Of(all.AsSpan(from, to - from));
            var axis = spread.X >= spread.Y && spread.X >= spread.Z ? 0 : spread.Y >= spread.Z ? 1 : 2;
            var middle = from;
            for (var i = from; i < to; i++)
            {
                if (all[i].Colour[axis] < mean[axis])
                {
                    (all[i], all[middle]) = (all[middle], all[i]);
                    middle++;
                }
            }

            if (middle == from || middle == to)
            {
                done.Add((from, to));
                continue;
            }

            Add(from, middle);
            Add(middle, to);
        }

        return [.. boxes.UnorderedItems.Select(b => b.Element).Concat(done).Select(b => Of(all.AsSpan(b.From, b.To - b.From)).Mean)];

        void Add(int from, int to)
        {
            var spread = Of(all.AsSpan(from, to - from)).Spread;
            if (to - from > 1)
            {
                boxes.Enqueue((from, to), -(spread.X + spread.Y + spread.Z));
            }
            else
            {
                done.Add((from, to));
            }
        }
    }

    private static (Vector3 Mean, Vector3 Spread, float Count) Of(ReadOnlySpan<(Vector3 Colour, float Count)> cells)
    {
        var (sum, count) = (Vector3.Zero, 0f);
        foreach (var (colour, n) in cells)
        {
            sum += n * colour;
            count += n;
        }

        var (mean, spread) = (sum / count, Vector3.Zero);
        foreach (var (colour, n) in cells)
        {
            spread += n * (colour - mean) * (colour - mean);
        }

        return (mean, spread, count);
    }

    // Moves each colour to the middle of what is nearest to it, twice.
    private static Vector3[] Refine(List<(Vector3 Colour, float Count)> cells, Vector3[] palette)
    {
        for (var round = 0; round < 2; round++)
        {
            var sums = new Vector4[palette.Length];
            foreach (var (colour, count) in cells)
            {
                var (best, least) = (0, float.MaxValue);
                for (var i = 0; i < palette.Length; i++)
                {
                    var away = Vector3.DistanceSquared(colour, palette[i]);
                    if (away < least)
                    {
                        (best, least) = (i, away);
                    }
                }

                sums[best] += count * new Vector4(colour, 1);
            }

            for (var i = 0; i < palette.Length; i++)
            {
                if (sums[i].W > 0)
                {
                    palette[i] = new Vector3(sums[i].X, sums[i].Y, sums[i].Z) / sums[i].W;
                }
            }
        }

        return palette;
    }
}
