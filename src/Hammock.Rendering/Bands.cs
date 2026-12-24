namespace Hammock.Rendering;

/// <summary>
/// Splits work on a picture's rows between the computer's cores. Small pictures are done in one go: handing out work
/// costs more than it saves. Whoever uses it gives each row the same result however the rows are split.
/// </summary>
internal static class Bands
{
    // Below this many pixels a band isn't worth a thread of its own.
    private const int MinPixels = 8 * 1024;

    /// <summary>Runs <paramref name="work"/> over bands of rows, from its first row up to (not including) its last.</summary>
    public static void For(int width, int height, Action<int, int> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        var bands = (int)Math.Clamp((long)width * height / MinPixels, 1, Math.Min(Environment.ProcessorCount, Math.Max(1, height)));
        if (bands == 1)
        {
            work(0, height);
            return;
        }

        Parallel.For(0, bands, band => work((int)((long)height * band / bands), (int)((long)height * (band + 1) / bands)));
    }
}
