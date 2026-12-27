using System.Numerics;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// What foil and gloss mirror on a flat screen (ADR 0062): a still, soft-edged studio, bright and dark bands lying across the card,
/// broken up by the foil's pattern. A point's colour is multiplied by it, as metal tints what it mirrors, so ink over foil keeps
/// its colour and black stays black. Varnish mirrors white over any ink instead.
/// </summary>
internal static class FinishLights
{
    private const float PointsPerMillimetre = 72 / 25.4f;

    // The colour of plain metals, as they mirror white.
    private static readonly Vector3 Silver = new(0.97f, 0.98f, 1f);
    private static readonly Vector3 Gold = new(1f, 0.8f, 0.4f);

    public static SKImage Draw(EffectRaster r, FinishLight light)
    {
        var (width, height) = (r.Width, r.Height);
        var pixels = new float[width * height * 4];
        var middle = new Vector2((float)light.Size.Width.Points, (float)light.Size.Height.Points) / 2;
        var reach = middle.Length() / PointsPerMillimetre;

        var steps = light.Stock.Foil == FoilKind.Holographic && light.Finish == Finish.Foil ? FoilFacets.Samples(light.Stock.Pattern, r.Scale * PointsPerMillimetre) : 1;
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var lit = Vector3.Zero;
                for (var part = 0; part < steps * steps; part++)
                {
                    var (dx, dy) = (((part % steps) + 0.5) / steps, ((part / steps) + 0.5) / steps);
                    var at = new Vector2((float)(r.Area.X + ((x + dx) / r.ScaleX)), (float)(r.Area.Y + ((y + dy) / r.ScaleY)));
                    var mm = (at - middle) / PointsPerMillimetre;
                    lit += light.Finish == Finish.Gloss ? new Vector3(Gloss(mm / reach)) : Foil(light.Stock, mm, reach);
                }

                var p = ((y * width) + x) * 4;
                if (light.Finish == Finish.Gloss)
                {
                    (pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]) = (1, 1, 1, lit.X);
                    continue;
                }

                var half = lit / (2 * steps * steps);
                (pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]) = (half.X, half.Y, half.Z, 1);
            }
        });

        return EffectNodes.Write(r, pixels, width, height);
    }

    // The light a point of foil mirrors, 1 leaving the ink's colour as it is.
    private static Vector3 Foil(ProjectFinishes stock, Vector2 mm, float reach)
    {
        var holographic = stock.Foil == FoilKind.Holographic;
        var facet = holographic ? FoilFacets.At(stock.Pattern, mm.X, mm.Y) : default;
        var at = mm / reach; // the corners are 1 from the middle
        var across = Across(at);
        var leaning = across + (1.9f * facet.LeanX) + (1.2f * facet.LeanY);
        var bright = Studio(leaning);
        if (!holographic)
        {
            var metal = Metal(stock);

            // A bright light is nearer its own white than the metal's colour.
            // Coloured metals are lit up less, or their strongest colour would run into white first and turn their hue.
            var glare = Math.Clamp((bright - 1) / 0.35f, 0, 1);
            var lit = stock.Foil == FoilKind.Silver ? bright : MathF.Min(bright, 1 + ((bright - 1) * 0.4f));
            return lit * Vector3.Lerp(metal, Vector3.One, 0.4f * glare * glare);
        }

        var rainbow = Rainbow(Turn(facet, at));
        var (soft, strength) = stock.Pattern switch
        {
            FoilPattern.Sparkle => (0.5f, 0.1f + (0.45f * MathF.Pow(Math.Clamp(bright - 0.7f, 0, 0.6f) / 0.6f, 2))),
            FoilPattern.Plain => (0.7f, 0.42f),
            _ => (0.6f, 0.4f),
        };
        var level = 1 + (soft * (bright - 1));
        return (level * Vector3.Lerp(Silver, 1.35f * rainbow, strength)) + new Vector3(0.22f * facet.Edge);
    }

    /// <summary>
    /// The colours holographic foil breaks white into, where they are on the canvas: a picture to tint metal with, for programs that don't
    /// know what holographic foil is. <paramref name="mm"/> is from the card's middle, whose corners are <paramref name="reach"/> away.
    /// </summary>
    public static Vector3 Holographic(FoilPattern pattern, Facet facet, Vector2 mm, float reach) =>
        Vector3.Clamp(Vector3.Lerp(Silver, 1.35f * Rainbow(Turn(facet, mm / reach)), pattern == FoilPattern.Sparkle ? 0.6f : 0.45f), Vector3.Zero, Vector3.One);

    /// <summary>The colour of the project's foil with nothing printed over it: what it mirrors is tinted by this.</summary>
    public static Vector3 Metal(ProjectFinishes stock) => stock.Foil switch
    {
        FoilKind.Gold => Gold,
        FoilKind.Coloured => Metal(stock.FoilColour),
        _ => Silver,
    };

    // How far along the light a point lies, a little wavy, as no sheet of foil is quite flat.
    private static float Across(Vector2 at) => Vector2.Dot(at, new Vector2(0.86f, 0.51f)) + (0.05f * MathF.Sin((at.Y * 3.1f) + (at.X * 1.7f)));

    // How far round the rainbow a point is.
    private static float Turn(Facet facet, Vector2 at) => facet.Phase + (Across(at) * 1.1f) + (0.25f * at.Y);

    // How much white varnish mirrors over whatever ink is under it, black too. Windows lie across it: one wide, and others near enough
    // together that a button a centimetre across always catches one, or its gloss couldn't be seen.
    private static float Gloss(Vector2 at)
    {
        var across = Vector2.Dot(at, new Vector2(0.86f, 0.51f));
        var window = 0f;
        foreach (var (middle, half, strength) in Windows)
        {
            window += strength * Band(across, middle, half, 0.05f);
        }

        return 0.21f * window;
    }

    private static readonly (float Middle, float Half, float Strength)[] Windows =
        [(-0.88f, 0.04f, 0.7f), (-0.66f, 0.01f, 0.55f), (-0.4f, 0.07f, 1f), (-0.18f, 0.01f, 0.6f), (0.07f, 0.03f, 0.8f), (0.29f, 0.01f, 0.6f), (0.54f, 0.06f, 0.95f), (0.77f, 0.01f, 0.6f), (0.98f, 0.04f, 0.7f)];

    // How bright what the foil mirrors is: a wide light, a narrow one and the soft dark between them, from one corner to the other.
    private static float Studio(float across)
    {
        var folded = across - (2 * MathF.Round(across / 2)); // past the corners it comes back
        return 0.88f
            + (0.44f * Band(folded, -0.4f, 0.04f, 0.42f))
            + (0.4f * Band(folded, 0.44f, 0.01f, 0.24f))
            - (0.12f * Band(folded, 0.12f, 0.02f, 0.26f))
            - (0.1f * Band(MathF.Abs(folded), 0.92f, 0.05f, 0.3f));
    }

    // 1 within half a width of the middle, fading to 0 over the softness.
    private static float Band(float at, float middle, float half, float soft)
    {
        var t = Math.Clamp((half + soft - MathF.Abs(at - middle)) / soft, 0, 1);
        return t * t * (3 - (2 * t));
    }

    private static Vector3 Rainbow(float turn) => new Vector3(0.5f)
        + (0.5f * new Vector3(MathF.Cos(MathF.Tau * turn), MathF.Cos(MathF.Tau * (turn - (1 / 3f))), MathF.Cos(MathF.Tau * (turn - (2 / 3f)))));

    private static Vector3 Metal(RgbColour colour)
    {
        var c = ScreenColours.ToSrgb(colour);
        return new Vector3(c.Red, c.Green, c.Blue);
    }
}
