namespace Hammock.Rendering;

/// <summary>
/// For every pixel, the nearest pixel of a set, and how far it is: an exact Euclidean distance transform
/// (Felzenszwalb and Huttenlocher, 2012), in two passes of one dimension each, so it takes time in proportion to the
/// pixels whatever the distances. Grow, shrink and distance from an edge are built on it.
/// </summary>
internal static class DistanceField
{
    private const float Far = 1e20f;

    /// <summary>
    /// For each pixel of a <paramref name="width"/> × <paramref name="height"/> picture, the distance in pixels to the
    /// nearest pixel where <paramref name="inSet"/> is true, and that pixel's index (−1 when the set is empty).
    /// </summary>
    public static (float[] Distance, int[] Nearest) Of(bool[] inSet, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(inSet);
        var size = width * height;
        var distance = new float[size];
        var nearest = new int[size];
        if (!inSet.Contains(true))
        {
            Array.Fill(distance, float.PositiveInfinity);
            Array.Fill(nearest, -1);
            return (distance, nearest);
        }

        // Down each column: the squared distance to the nearest pixel of the set in that column, and its row.
        var squared = new float[size];
        var rowOf = new int[size];
        Bands.For(height, width, (from, to) =>
        {
            var column = new float[height];
            var columnResult = new float[height];
            var columnFrom = new int[height];
            var parabolas = new int[height];
            var bounds = new float[height + 1];
            for (var x = from; x < to; x++)
            {
                for (var y = 0; y < height; y++)
                {
                    column[y] = inSet[(y * width) + x] ? 0 : Far;
                }

                Pass(column, height, columnResult, columnFrom, parabolas, bounds);
                for (var y = 0; y < height; y++)
                {
                    squared[(y * width) + x] = columnResult[y];
                    rowOf[(y * width) + x] = columnFrom[y];
                }
            }
        });

        // Along each row, over those: the nearest pixel of the set anywhere.
        Bands.For(width, height, (from, to) =>
        {
            var row = new float[width];
            var rowResult = new float[width];
            var rowFrom = new int[width];
            var parabolas = new int[width];
            var bounds = new float[width + 1];
            for (var y = from; y < to; y++)
            {
                Array.Copy(squared, y * width, row, 0, width);
                Pass(row, width, rowResult, rowFrom, parabolas, bounds);
                for (var x = 0; x < width; x++)
                {
                    var i = (y * width) + x;
                    var fromX = rowFrom[x];
                    var fromY = rowOf[(y * width) + fromX];
                    var far = rowResult[x] >= Far / 2;
                    distance[i] = far ? float.PositiveInfinity : MathF.Sqrt(rowResult[x]);
                    nearest[i] = far ? -1 : (fromY * width) + fromX;
                }
            }
        });

        return (distance, nearest);
    }

    // One dimension: result[q] = min over p of (q − p)² + f[p], and the p that gives it (the lower envelope of parabolas).
    private static void Pass(float[] f, int n, float[] result, int[] from, int[] v, float[] z)
    {
        var k = 0;
        v[0] = 0;
        z[0] = float.NegativeInfinity;
        z[1] = float.PositiveInfinity;
        for (var q = 1; q < n; q++)
        {
            if (f[q] >= Far)
            {
                continue;
            }

            if (f[v[0]] >= Far)
            {
                v[0] = q;
                continue;
            }

            float s;
            while (true)
            {
                var p = v[k];
                s = ((f[q] + (q * (float)q)) - (f[p] + (p * (float)p))) / (2f * (q - p));
                if (s <= z[k] && k > 0)
                {
                    k--;
                    continue;
                }

                break;
            }

            if (s <= z[k])
            {
                // Only possible at k == 0: the new parabola is lower everywhere.
                v[0] = q;
                z[1] = float.PositiveInfinity;
                continue;
            }

            k++;
            v[k] = q;
            z[k] = s;
            z[k + 1] = float.PositiveInfinity;
        }

        k = 0;
        for (var q = 0; q < n; q++)
        {
            while (z[k + 1] < q)
            {
                k++;
            }

            var p = v[k];
            result[q] = f[p] >= Far ? Far : ((q - p) * (float)(q - p)) + f[p];
            from[q] = p;
        }
    }

    /// <summary>
    /// How far a pixel's centre is from the edge that crosses it, in pixels, positive when the centre lies outside:
    /// from its <paramref name="coverage"/> (0 to 1) and the way coverage rises across it (<paramref name="gx"/>,
    /// <paramref name="gy"/>), as an edge's coverage of a pixel depends on both where it lies and which way it faces
    /// (Gustavson and Strand, "Anti-aliased Euclidean distance transform", 2011). With no slope, coverage alone.
    /// </summary>
    public static double EdgeOffset(double coverage, double gx, double gy)
    {
        var length = Math.Sqrt((gx * gx) + (gy * gy));
        if (coverage <= 0 || coverage >= 1 || length < 1e-9)
        {
            return 0.5 - coverage;
        }

        // Fold the direction into the first eighth: the larger part first, both positive.
        var (a, b) = (Math.Abs(gx) / length, Math.Abs(gy) / length);
        if (a < b)
        {
            (a, b) = (b, a);
        }

        var corner = 0.5 * b / a;
        if (coverage < corner)
        {
            return (0.5 * (a + b)) - Math.Sqrt(2 * a * b * coverage);
        }

        if (coverage < 1 - corner)
        {
            return (0.5 - coverage) * a;
        }

        return (-0.5 * (a + b)) + Math.Sqrt(2 * a * b * (1 - coverage));
    }
}
