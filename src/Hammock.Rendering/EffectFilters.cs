using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Turns a look's <see cref="Effect"/> into a Skia image filter (ADR 0044) for a layer drawn into a save layer: the
/// layer's own picture is the filter's source. Sizes stay in points, the canvas's units; Skia maps them through the
/// canvas's matrix, so the look is the same at every zoom and resolution.
/// </summary>
public static class EffectFilters
{
    // Keeps only coverage, in black.
    private static readonly float[] AlphaOnly =
    [
        0, 0, 0, 0, 0,
        0, 0, 0, 0, 0,
        0, 0, 0, 0, 0,
        0, 0, 0, 1, 0,
    ];

    /// <summary>The filter for <paramref name="effect"/>; null when it is the layer itself, unchanged.</summary>
    public static SKImageFilter? Of(Effect effect, IColourProof? proof)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return effect switch
        {
            LayerPicture => null,
            EmptyPicture => SKImageFilter.CreateColorFilter(SKColorFilter.CreateBlendMode(SKColors.Transparent, SKBlendMode.Clear)),
            BlurEffect b when b.Radius.Points <= 0 => Of(b.Picture, proof),
            BlurEffect b => SKImageFilter.CreateBlur((float)(b.Radius.Points / 2), (float)(b.Radius.Points / 2), Of(b.Picture, proof)),
            OffsetEffect o => SKImageFilter.CreateOffset((float)o.X.Points, (float)o.Y.Points, Of(o.Picture, proof)),
            AlphaEffect a => SKImageFilter.CreateColorFilter(SKColorFilter.CreateColorMatrix(AlphaOnly), Of(a.Picture, proof)),
            FillEffect f => SKImageFilter.CreateColorFilter(
                SKColorFilter.CreateBlendMode((SKColor)Paints.Screen(f.Colour, Math.Clamp(f.Opacity, 0, 1), proof), SKBlendMode.SrcIn),
                Of(f.Picture, proof)),
            OpacityEffect o => Faded(Of(o.Picture, proof), o.Opacity),
            BlendEffect b => SKImageFilter.CreateBlendMode(Mode(b.Mode), Of(b.Below, proof), Faded(Of(b.Above, proof), b.Opacity)),
            _ => throw new NotSupportedException($"No way to draw a {effect.GetType().Name}."),
        };
    }

    // A filter with its alpha scaled; the layer's own picture is the source when there's no filter yet.
    private static SKImageFilter? Faded(SKImageFilter? input, double opacity)
    {
        var a = (float)Math.Clamp(opacity, 0, 1);
        if (a >= 1)
        {
            return input;
        }

        float[] matrix =
        [
            1, 0, 0, 0, 0,
            0, 1, 0, 0, 0,
            0, 0, 1, 0, 0,
            0, 0, 0, a, 0,
        ];
        return SKImageFilter.CreateColorFilter(SKColorFilter.CreateColorMatrix(matrix), input);
    }

    private static SKBlendMode Mode(LookBlend mode) => mode switch
    {
        LookBlend.Multiply => SKBlendMode.Multiply,
        LookBlend.Screen => SKBlendMode.Screen,
        LookBlend.Overlay => SKBlendMode.Overlay,
        LookBlend.Darken => SKBlendMode.Darken,
        LookBlend.Lighten => SKBlendMode.Lighten,
        _ => SKBlendMode.SrcOver,
    };
}
