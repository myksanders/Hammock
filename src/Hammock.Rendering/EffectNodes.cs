using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>How each kind of <see cref="Effect"/> works on its inputs' pixels (ADR 0047).</summary>
internal static class EffectNodes
{
    // Keeps only coverage, in black.
    private static readonly float[] AlphaOnly =
    [
        0, 0, 0, 0, 0,
        0, 0, 0, 0, 0,
        0, 0, 0, 0, 0,
        0, 0, 0, 1, 0,
    ];

    public static SKImage Draw(EffectRaster r, Effect effect) => effect switch
    {
        LayerPicture => r.Layer(),
        EmptyPicture => r.Paint(_ => { }),
        BlurEffect b => Blur(r, b),
        OffsetEffect o => r.Paint(c => c.DrawImage(r.Image(o.Picture), (float)(o.X.Points * r.ScaleX), (float)(o.Y.Points * r.ScaleY))),
        AlphaEffect a => Filtered(r, a.Picture, SKColorFilter.CreateColorMatrix(AlphaOnly)),
        FillEffect f => Filtered(r, f.Picture, SKColorFilter.CreateBlendMode(Colour(r, f.Colour, f.Opacity), SKBlendMode.SrcIn)),
        OpacityEffect o => Faded(r, r.Image(o.Picture), o.Opacity),
        BlendEffect b => Blend(r, b),
        _ => throw new NotSupportedException($"No way to draw a {effect.GetType().Name}."),
    };

    /// <summary>A colour as the screen (or the soft proof) shows it, with <paramref name="opacity"/> as alpha.</summary>
    public static SKColor Colour(EffectRaster r, Model.Templates.Colour colour, double opacity) =>
        (SKColor)Paints.Screen(colour, Math.Clamp(opacity, 0, 1), r.Sources.Proof);

    private static SKImage Blur(EffectRaster r, BlurEffect b)
    {
        var input = r.Image(b.Picture);
        if (b.Radius.Points <= 0)
        {
            return r.Paint(c => c.DrawImage(input, 0, 0));
        }

        // A Gaussian whose spread is half the radius: by the radius it has all but faded.
        var (sx, sy) = ((float)(b.Radius.Points / 2 * r.ScaleX), (float)(b.Radius.Points / 2 * r.ScaleY));
        using var filter = SKImageFilter.CreateBlur(sx, sy, SKShaderTileMode.Decal);
        using var paint = new SKPaint { ImageFilter = filter };
        return r.Through(input, paint);
    }

    private static SKImage Filtered(EffectRaster r, Effect input, SKColorFilter filter)
    {
        using (filter)
        using (var paint = new SKPaint { ColorFilter = filter })
        {
            return r.Through(r.Image(input), paint);
        }
    }

    private static SKImage Faded(EffectRaster r, SKImage input, double opacity)
    {
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * Math.Clamp(opacity, 0, 1))) };
        return r.Through(input, paint);
    }

    private static SKImage Blend(EffectRaster r, BlendEffect b)
    {
        var (below, above) = (r.Image(b.Below), r.Image(b.Above));
        return r.Paint(c =>
        {
            c.DrawImage(below, 0, 0);
            using var paint = new SKPaint
            {
                BlendMode = Mode(b.Mode),
                Color = SKColors.White.WithAlpha((byte)Math.Round(255 * Math.Clamp(b.Opacity, 0, 1))),
            };
            c.DrawImage(above, 0, 0, paint);
        });
    }

    public static SKBlendMode Mode(LookBlend mode) => mode switch
    {
        LookBlend.Multiply => SKBlendMode.Multiply,
        LookBlend.Screen => SKBlendMode.Screen,
        LookBlend.Overlay => SKBlendMode.Overlay,
        LookBlend.Darken => SKBlendMode.Darken,
        LookBlend.Lighten => SKBlendMode.Lighten,
        _ => SKBlendMode.SrcOver,
    };
}
