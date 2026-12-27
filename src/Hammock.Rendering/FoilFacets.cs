using Hammock.Model.Templates;

namespace Hammock.Rendering;

/// <summary>
/// How a point of holographic foil breaks up the light (ADR 0062): how far round the rainbow it starts, from 0 to 1; which way its
/// facet leans, right and down, as a slope; and how near the edge of its facet it lies, 1 on the edge.
/// </summary>
internal readonly record struct Facet(float Phase, float LeanX, float LeanY, float Edge);

/// <summary>
/// The patterns of holographic foil, worked out for a point from where it lies on the card, in millimetres from the card's middle: the same
/// on every computer, at every size and in every picture of the card.
/// </summary>
internal static class FoilFacets
{
    /// <summary>How large the finest glitter is, in millimetres.</summary>
    public const float Grain = 0.36f;

    /// <summary>
    /// How many points across and down a pixel to average, at so many pixels a millimetre: what is finer than a few pixels then fades to a
    /// shimmer on a small card instead of turning to noise.
    /// </summary>
    public static int Samples(FoilPattern pattern, double pixelsPerMillimetre) => pattern is FoilPattern.Sparkle or FoilPattern.Cracked
        ? (int)Math.Clamp(Math.Ceiling(3.2 / (pixelsPerMillimetre * Grain)), 1, 4)
        : 1;

    public static Facet At(FoilPattern pattern, float x, float y) => pattern switch
    {
        FoilPattern.Sparkle => Sparkle(x, y),
        FoilPattern.Rays => Rays(x, y),
        FoilPattern.Cracked => Cracked(x, y),
        _ => default,
    };

    // Glitter: grains of about a third of a millimetre, each its own way round.
    private static Facet Sparkle(float x, float y)
    {
        var (cell, _) = Nearest(x / Grain, y / Grain, 11);
        var (a, b) = (Chance(cell, 1), Chance(cell, 2));
        var lean = 0.34f * MathF.Sqrt(Chance(cell, 3));
        return new Facet(a, lean * MathF.Cos(b * MathF.Tau), lean * MathF.Sin(b * MathF.Tau), 0);
    }

    // Beams of uneven widths out from the middle, each leaning to its side.
    private static Facet Rays(float x, float y)
    {
        const int Beams = 56;
        var turn = ((MathF.Atan2(y, x) / MathF.Tau) + 1) * Beams;
        var beam = (int)MathF.Floor(turn);
        var start = beam + (0.7f * Chance(Hash(beam % Beams, 0, 21), 1));
        if (turn < start)
        {
            beam--;
        }

        var cell = Hash(((beam % Beams) + Beams) % Beams, 0, 22);
        var side = (Chance(cell, 1) - 0.5f) * 0.42f;
        var along = (beam + 0.5f) / Beams * MathF.Tau;
        var out_ = MathF.Sqrt((x * x) + (y * y));
        return new Facet(Fraction((0.35f * Chance(cell, 2)) + (out_ / 34)), -MathF.Sin(along) * side, MathF.Cos(along) * side, 0);
    }

    // Broken ice: shards of several millimetres, with smaller ones between them.
    private static Facet Cracked(float x, float y)
    {
        var (cell, edge) = Nearest(x / 7.5f, y / 7.5f, 31);
        if (Chance(cell, 4) < 0.45f)
        {
            var (small, smallEdge) = Nearest(x / 3.1f, y / 3.1f, 32);
            (cell, edge) = (small ^ cell, MathF.Min(edge * 7.5f, smallEdge * 3.1f) / 7.5f);
        }

        var turn = Chance(cell, 1) * MathF.Tau;
        var lean = 0.08f + (0.24f * Chance(cell, 2));
        return new Facet(Chance(cell, 3), lean * MathF.Cos(turn), lean * MathF.Sin(turn), Math.Clamp(1 - (edge * 7.5f / 0.11f), 0, 1));
    }

    // The cell of the point nearest (x, y), of points one a square, and how far it is to where another is nearer.
    private static (uint Cell, float ToEdge) Nearest(float x, float y, uint seed)
    {
        var (cx, cy) = ((int)MathF.Floor(x), (int)MathF.Floor(y));
        var (best, second) = (float.MaxValue, float.MaxValue);
        var (cell, bestX, bestY, secondX, secondY) = (0u, 0f, 0f, 0f, 0f);
        for (var j = -1; j <= 1; j++)
        {
            for (var i = -1; i <= 1; i++)
            {
                var hash = Hash(cx + i, cy + j, seed);
                var (px, py) = (cx + i + (0.08f + (0.84f * Chance(hash, 5))) - x, cy + j + (0.08f + (0.84f * Chance(hash, 6))) - y);
                var d = (px * px) + (py * py);
                if (d < best)
                {
                    (second, secondX, secondY) = (best, bestX, bestY);
                    (best, bestX, bestY, cell) = (d, px, py, hash);
                }
                else if (d < second)
                {
                    (second, secondX, secondY) = (d, px, py);
                }
            }
        }

        // To the line half way between the two points.
        var (dx, dy) = (secondX - bestX, secondY - bestY);
        var apart = MathF.Sqrt((dx * dx) + (dy * dy));
        return (cell, apart > 0 ? (second - best) / (2 * apart) : 0);
    }

    private static uint Hash(int x, int y, uint seed)
    {
        var h = seed * 0x9E3779B1u;
        h = (h ^ (uint)x) * 0x85EBCA6Bu;
        h = ((h ^ (h >> 13)) ^ (uint)y) * 0xC2B2AE35u;
        return h ^ (h >> 16);
    }

    // From 0 to 1, another for each use of the same cell.
    private static float Chance(uint cell, uint use)
    {
        var h = (cell + (use * 0x9E3779B1u)) * 0x85EBCA6Bu;
        h = (h ^ (h >> 13)) * 0xC2B2AE35u;
        return (h ^ (h >> 16)) / 4294967296f;
    }

    private static float Fraction(float v) => v - MathF.Floor(v);
}
