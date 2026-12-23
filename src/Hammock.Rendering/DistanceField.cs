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
        var column = new float[height];
        var columnResult = new float[height];
        var columnFrom = new int[height];
        var squared = new float[size];
        var rowOf = new int[size];
        var parabolas = new int[Math.Max(width, height)];
        var bounds = new float[Math.Max(width, height) + 1];
        for (var x = 0; x < width; x++)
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

        // Along each row, over those: the nearest pixel of the set anywhere.
        var row = new float[width];
        var rowResult = new float[width];
        var rowFrom = new int[width];
        for (var y = 0; y < height; y++)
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
}
