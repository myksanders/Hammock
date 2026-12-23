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
        GrowEffect g => Grow(r, g),
        DistanceEffect d => Distance(r, d),
        InvertEffect i => Filtered(r, i.Picture, ColourShaders.Invert()),
        ThresholdEffect th => Filtered(r, th.Picture, ColourShaders.Threshold(th.Level)),
        LevelsEffect l => Filtered(r, l.Picture, ColourShaders.Levels(l.Black, l.White, l.Gamma)),
        CurvesEffect c => Filtered(r, c.Picture, ColourShaders.Curves(c.Shadows, c.Midtones, c.Highlights)),
        HueSaturationEffect h => Filtered(r, h.Picture, ColourShaders.HueSaturation(h.Hue, h.Saturation, h.Brightness)),
        GradientMapEffect m => Filtered(r, m.Picture, ColourShaders.GradientMap(Colour(r, m.Shadows, 1), Colour(r, m.Midtones, 1), Colour(r, m.Highlights, 1))),
        MaskEffect m => Mask(r, m),
        CompositeEffect c => Composite(r, c),
        HeightNormalEffect n => HeightToNormal(r, n),
        LightEffect l => Filtered(r, l.Normals, ColourShaders.Light(l.Angle, l.Altitude, Colour(r, l.Colour, 1))),
        NoiseEffect n => Noise.Draw(r, n),
        ShapeFillEffect s => FillShape(r, s),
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

    private static SKImage Mask(EffectRaster r, MaskEffect m)
    {
        var picture = r.Image(m.Picture);
        var mask = r.Image(m.Mask);
        using var brightness = m.Brightness ? ColourShaders.BrightnessAsCoverage() : null;
        return r.Paint(c =>
        {
            c.DrawImage(picture, 0, 0);
            using var paint = new SKPaint { BlendMode = m.Invert ? SKBlendMode.DstOut : SKBlendMode.DstIn, ColorFilter = brightness };
            c.DrawImage(mask, 0, 0, paint);
        });
    }

    private static SKImage Composite(EffectRaster r, CompositeEffect composite)
    {
        var (picture, other) = (r.Image(composite.Picture), r.Image(composite.Other));
        return r.Paint(c =>
        {
            c.DrawImage(other, 0, 0);
            using var paint = new SKPaint
            {
                BlendMode = composite.Mode switch
                {
                    LookComposite.Behind => SKBlendMode.DstOver,
                    LookComposite.Inside => SKBlendMode.SrcIn,
                    LookComposite.Outside => SKBlendMode.SrcOut,
                    _ => SKBlendMode.SrcOver,
                },
            };
            c.DrawImage(picture, 0, 0, paint);
        });
    }

    // Coverage read and written as bytes, colours unpremultiplied, so the distance field can work on them.
    private static (byte[] Pixels, int Width, int Height) Read(SKImage image)
    {
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        var pixels = new byte[info.BytesSize];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            if (!image.ReadPixels(info, handle.AddrOfPinnedObject(), info.RowBytes, 0, 0))
            {
                throw new InvalidOperationException("Can't read a look's picture.");
            }
        }
        finally
        {
            handle.Free();
        }

        return (pixels, image.Width, image.Height);
    }

    private static SKImage Write(byte[] pixels, int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
        return SKImage.FromPixelCopy(info, pixels) ?? throw new InvalidOperationException("Can't make a look's picture.");
    }

    // Grow: each pixel takes the colour of the nearest covered pixel, and is covered as far as the amount reaches past
    // it. Shrink: each covered pixel keeps as much coverage as it is further from the nearest uncovered pixel than the
    // amount. "Covered" is half or more, the edge an anti-aliased shape draws.
    private static SKImage Grow(EffectRaster r, GrowEffect g)
    {
        var input = r.Image(g.Picture);
        var amount = g.Amount.Points * r.Scale;
        if (Math.Abs(amount) < 1e-6)
        {
            return r.Paint(c => c.DrawImage(input, 0, 0));
        }

        var (pixels, width, height) = Read(input);
        var size = width * height;
        var covered = new bool[size];
        for (var i = 0; i < size; i++)
        {
            covered[i] = (pixels[(i * 4) + 3] >= 128) == (amount > 0);
        }

        var (distance, nearest) = DistanceField.Of(covered, width, height);
        var result = new byte[pixels.Length];
        for (var i = 0; i < size; i++)
        {
            var alpha = pixels[(i * 4) + 3] / 255.0;
            if (amount > 0)
            {
                var reach = Math.Clamp(amount - distance[i] + 1, 0, 1);
                var from = alpha >= 0.5 || nearest[i] < 0 ? i : nearest[i];
                Array.Copy(pixels, from * 4, result, i * 4, 3);
                result[(i * 4) + 3] = (byte)Math.Round(255 * Math.Max(alpha, reach));
            }
            else
            {
                var keep = Math.Clamp(distance[i] + amount, 0, 1);
                Array.Copy(pixels, i * 4, result, i * 4, 3);
                result[(i * 4) + 3] = (byte)Math.Round(255 * Math.Min(alpha, keep));
            }
        }

        return Write(result, width, height);
    }

    private static SKImage Distance(EffectRaster r, DistanceEffect d)
    {
        var (pixels, width, height) = Read(r.Image(d.Picture));
        var size = width * height;
        var range = Math.Max(d.Range.Points * r.Scale, 1e-3);
        var from = new bool[size];
        for (var i = 0; i < size; i++)
        {
            // Inside, the distance to the nearest uncovered pixel; outside, to the nearest covered one.
            from[i] = (pixels[(i * 4) + 3] >= 128) == d.Outside;
        }

        var (distance, _) = DistanceField.Of(from, width, height);
        var result = new byte[pixels.Length];
        for (var i = 0; i < size; i++)
        {
            var alpha = pixels[(i * 4) + 3];
            var far = Math.Clamp((distance[i] - 0.5) / range, 0, 1);
            if (!d.Outside)
            {
                var grey = (byte)Math.Round(255 * far);
                (result[i * 4], result[(i * 4) + 1], result[(i * 4) + 2], result[(i * 4) + 3]) = (grey, grey, grey, alpha);
            }
            else
            {
                var fade = alpha >= 128 ? 255 : (byte)Math.Round(255 * (1 - far));
                (result[i * 4], result[(i * 4) + 1], result[(i * 4) + 2], result[(i * 4) + 3]) = (255, 255, 255, (byte)Math.Max(alpha, fade));
            }
        }

        return Write(result, width, height);
    }

    // Brightness times coverage is height, Depth high at white; its slope across and up, in pixels, tilts the normal.
    private static SKImage HeightToNormal(EffectRaster r, HeightNormalEffect n)
    {
        var (pixels, width, height) = Read(r.Image(n.Picture));
        var depth = n.Depth.Points * r.Scale;
        var heights = new double[width * height];
        for (var i = 0; i < heights.Length; i++)
        {
            var p = i * 4;
            var luma = ((0.2126 * pixels[p]) + (0.7152 * pixels[p + 1]) + (0.0722 * pixels[p + 2])) / 255;
            heights[i] = luma * (pixels[p + 3] / 255.0) * depth;
        }

        double H(int x, int y) => heights[(Math.Clamp(y, 0, height - 1) * width) + Math.Clamp(x, 0, width - 1)];
        var result = new byte[pixels.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                // Sobel: the slope over three rows (or columns), the middle one counting twice.
                var across = ((H(x + 1, y - 1) + (2 * H(x + 1, y)) + H(x + 1, y + 1)) - (H(x - 1, y - 1) + (2 * H(x - 1, y)) + H(x - 1, y + 1))) / 8;
                var up = ((H(x - 1, y - 1) + (2 * H(x, y - 1)) + H(x + 1, y - 1)) - (H(x - 1, y + 1) + (2 * H(x, y + 1)) + H(x + 1, y + 1))) / 8;
                var length = Math.Sqrt((across * across) + (up * up) + 1);
                var p = ((y * width) + x) * 4;
                result[p] = Encode(-across / length);
                result[p + 1] = Encode(-up / length);
                result[p + 2] = Encode(1 / length);
                result[p + 3] = pixels[p + 3];
            }
        }

        return Write(result, width, height);

        static byte Encode(double v) => (byte)Math.Round(Math.Clamp((v + 1) / 2, 0, 1) * 255);
    }

    private static SKImage FillShape(EffectRaster r, ShapeFillEffect s)
    {
        using var path = LookShapes.Path(s.Shape, r.LayerOps, r.Sources);
        return r.Paint(c =>
        {
            r.ToPoints(c);
            using var paint = new SKPaint { Color = Colour(r, s.Colour, s.Opacity), IsAntialias = true };
            c.DrawPath(path, paint);
        });
    }

    public static SKBlendMode Mode(LookBlend mode) => mode switch
    {
        LookBlend.SoftLight => SKBlendMode.SoftLight,
        LookBlend.ColourDodge => SKBlendMode.ColorDodge,
        LookBlend.ColourBurn => SKBlendMode.ColorBurn,
        LookBlend.Multiply => SKBlendMode.Multiply,
        LookBlend.Screen => SKBlendMode.Screen,
        LookBlend.Overlay => SKBlendMode.Overlay,
        LookBlend.Darken => SKBlendMode.Darken,
        LookBlend.Lighten => SKBlendMode.Lighten,
        _ => SKBlendMode.SrcOver,
    };
}
