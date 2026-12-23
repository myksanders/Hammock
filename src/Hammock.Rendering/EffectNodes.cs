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
        LightEffect l => Filtered(r, l.Normals, ColourShaders.Light(l.Angle, l.Altitude, Colour(r, l.Colour, 1), l.Part)),
        SolidEffect s => Solid(r, s),
        GradientEffect g => Gradient(r, g),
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

    // Pixels read and written as floats from 0 to 1, colours unpremultiplied, so the arithmetic nodes keep the
    // precision the pictures between nodes have (ADR 0048).
    private static (float[] Pixels, int Width, int Height) Read(SKImage image)
    {
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.RgbaF32, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
        var pixels = new float[image.Width * image.Height * 4];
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

    internal static SKImage Write(EffectRaster r, float[] pixels, int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.RgbaF32, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            using var floats = SKImage.FromPixelCopy(info, handle.AddrOfPinnedObject(), info.RowBytes)
                ?? throw new InvalidOperationException("Can't make a look's picture.");
            return r.Paint(c => c.DrawImage(floats, 0, 0));
        }
        finally
        {
            handle.Free();
        }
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
            covered[i] = (pixels[(i * 4) + 3] >= 0.5f) == (amount > 0);
        }

        var (distance, nearest) = DistanceField.Of(covered, width, height);
        var result = new float[pixels.Length];
        for (var i = 0; i < size; i++)
        {
            var alpha = pixels[(i * 4) + 3];
            if (amount > 0)
            {
                var reach = Math.Clamp(amount - distance[i] + 1, 0, 1);
                var from = alpha >= 0.5 || nearest[i] < 0 ? i : nearest[i];
                Array.Copy(pixels, from * 4, result, i * 4, 3);
                result[(i * 4) + 3] = (float)Math.Max(alpha, reach);
            }
            else
            {
                var keep = Math.Clamp(distance[i] + amount, 0, 1);
                Array.Copy(pixels, i * 4, result, i * 4, 3);
                result[(i * 4) + 3] = (float)Math.Min(alpha, keep);
            }
        }

        return Write(r, result, width, height);
    }

    // Distances are measured from pixel centres, then moved by where the edge crosses the nearest pixel across it,
    // found from that pixel's coverage and the way its edge faces (Gustavson and Strand's anti-aliased distance
    // transform), so a slanted edge is a smooth slope, not a staircase that a light would pick out in stripes.
    private static SKImage Distance(EffectRaster r, DistanceEffect d)
    {
        var (pixels, width, height) = Read(r.Image(d.Picture));
        var size = width * height;
        var range = Math.Max(d.Range.Points * r.Scale, 1e-3);
        var covered = new bool[size];
        for (var i = 0; i < size; i++)
        {
            covered[i] = pixels[(i * 4) + 3] >= 0.5f;
        }

        double Coverage(int i) => pixels[(i * 4) + 3];

        // How far the edge is from pixel i's centre, towards the inside: positive when the centre is outside it.
        double EdgeOffset(int i)
        {
            var (x, y) = (i % width, i / width);
            double A(int dx, int dy) => Coverage((Math.Clamp(y + dy, 0, height - 1) * width) + Math.Clamp(x + dx, 0, width - 1));
            var gx = A(1, -1) + (2 * A(1, 0)) + A(1, 1) - A(-1, -1) - (2 * A(-1, 0)) - A(-1, 1);
            var gy = A(-1, 1) + (2 * A(0, 1)) + A(1, 1) - A(-1, -1) - (2 * A(0, -1)) - A(1, -1);
            return DistanceField.EdgeOffset(Coverage(i), gx, gy);
        }

        // Seeds are the pixels just across the edge: uncovered ones beside a covered pixel (for distances inside), or
        // covered ones beside an uncovered pixel (outside). The nearest seed by centre is a first guess; its neighbours
        // are tried too, keeping whichever gives the shortest way to the edge itself, so the distance doesn't jump as
        // the nearest pixel changes along a slanted edge.
        bool Beside(int i, bool want)
        {
            var (x, y) = (i % width, i / width);
            for (var dy = -1; dy <= 1; dy++)
            {
                for (var dx = -1; dx <= 1; dx++)
                {
                    var (nx, ny) = (x + dx, y + dy);
                    if ((dx != 0 || dy != 0) && nx >= 0 && ny >= 0 && nx < width && ny < height && covered[(ny * width) + nx] == want)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        (float[] Distance, int[] Nearest, bool[] Seeds)? Seeds(bool side)
        {
            var seeds = new bool[size];
            for (var i = 0; i < size; i++)
            {
                seeds[i] = covered[i] == side && Beside(i, !side);
            }

            var (distance, nearest) = DistanceField.Of(seeds, width, height);
            return (distance, nearest, seeds);
        }

        var toOutside = d.Side == LookSide.Outside ? null : Seeds(false);
        var toInside = d.Side == LookSide.Inside ? null : Seeds(true);
        var offsets = new Dictionary<int, double>();
        double Offset(int i)
        {
            if (!offsets.TryGetValue(i, out var offset))
            {
                offsets[i] = offset = EdgeOffset(i);
            }

            return offset;
        }

        // The shortest way from pixel i to the edge past a seed near its nearest one: sign -1 inside, +1 outside.
        double ToEdge(int i, (float[] Distance, int[] Nearest, bool[] Seeds) field, int sign)
        {
            var nearest = field.Nearest[i];
            if (nearest < 0)
            {
                return double.PositiveInfinity;
            }

            var (x, y, sx, sy) = (i % width, i / width, nearest % width, nearest / width);
            var best = double.PositiveInfinity;
            for (var dy = -2; dy <= 2; dy++)
            {
                for (var dx = -2; dx <= 2; dx++)
                {
                    var (qx, qy) = (sx + dx, sy + dy);
                    if (qx < 0 || qy < 0 || qx >= width || qy >= height)
                    {
                        continue;
                    }

                    var q = (qy * width) + qx;
                    if (!field.Seeds[q])
                    {
                        continue;
                    }

                    var centre = Math.Sqrt(((qx - x) * (qx - x)) + ((qy - y) * (qy - y)));
                    best = Math.Min(best, centre + (sign * Offset(q)));
                }
            }

            return Math.Max(0, best);
        }

        double Inside(int i) => Math.Clamp(ToEdge(i, toOutside!.Value, -1) / range, 0, 1);
        double Outside(int i) => Math.Clamp(ToEdge(i, toInside!.Value, 1) / range, 0, 1);

        var result = new float[pixels.Length];
        for (var i = 0; i < size; i++)
        {
            var alpha = pixels[(i * 4) + 3];
            switch (d.Side)
            {
                case LookSide.Inside:
                {
                    var grey = covered[i] ? (float)Inside(i) : 0;
                    (result[i * 4], result[(i * 4) + 1], result[(i * 4) + 2], result[(i * 4) + 3]) = (grey, grey, grey, alpha);
                    break;
                }

                case LookSide.Across:
                {
                    // Rising through middle grey at the edge: down to black at the range outside, up to white inside.
                    var grey = (float)(covered[i] ? 0.5 + (0.5 * Inside(i)) : 0.5 * (1 - Outside(i)));
                    (result[i * 4], result[(i * 4) + 1], result[(i * 4) + 2], result[(i * 4) + 3]) = (grey, grey, grey, 1);
                    break;
                }

                default:
                {
                    var fade = covered[i] ? 1 : (float)(1 - Outside(i));
                    (result[i * 4], result[(i * 4) + 1], result[(i * 4) + 2], result[(i * 4) + 3]) = (1, 1, 1, Math.Max(alpha, fade));
                    break;
                }
            }
        }

        return Write(r, result, width, height);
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
            var luma = (0.2126 * pixels[p]) + (0.7152 * pixels[p + 1]) + (0.0722 * pixels[p + 2]);
            heights[i] = luma * pixels[p + 3] * depth;
        }

        double H(int x, int y) => heights[(Math.Clamp(y, 0, height - 1) * width) + Math.Clamp(x, 0, width - 1)];
        var result = new float[pixels.Length];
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

        return Write(r, result, width, height);

        static float Encode(double v) => (float)Math.Clamp((v + 1) / 2, 0, 1);
    }

    private static SKImage Solid(EffectRaster r, SolidEffect s) => r.Paint(c => c.Clear(Colour(r, s.Colour, 1)));

    // Across the box of the layer's own outline (a text's letters, a shape's path), as a picture editor's gradient
    // overlay is laid across the layer: the line through the box's middle at the angle, from where it leaves the box
    // behind to where it leaves it ahead; or circles from the middle out to the corners.
    private static SKImage Gradient(EffectRaster r, GradientEffect g)
    {
        using var outline = LookShapes.Path(LayerShape.Instance, r.LayerOps, r.Sources);
        var box = outline.IsEmpty ? new SKRect((float)r.Area.X, (float)r.Area.Y, (float)r.Area.Right, (float)r.Area.Bottom) : outline.Bounds;
        var (start, end) = (Colour(r, g.Start, 1), Colour(r, g.End, 1));
        var middle = new SKPoint(box.MidX, box.MidY);
        SKShader shader;
        if (g.Radial)
        {
            var radius = Math.Max(0.01f, (float)Math.Sqrt((box.Width * box.Width) + (box.Height * box.Height)) / 2);
            shader = SKShader.CreateRadialGradient(middle, radius, [start, end], SKShaderTileMode.Clamp);
        }
        else
        {
            var a = g.Angle * Math.PI / 180;
            var (dx, dy) = (Math.Cos(a), -Math.Sin(a));
            var half = (float)(((Math.Abs(dx) * box.Width) + (Math.Abs(dy) * box.Height)) / 2);
            var along = new SKPoint((float)dx * half, (float)dy * half);
            shader = SKShader.CreateLinearGradient(middle - along, middle + along, [start, end], SKShaderTileMode.Clamp);
        }

        using (shader)
        {
            return r.Paint(c =>
            {
                r.ToPoints(c);
                using var paint = new SKPaint { Shader = shader };
                c.DrawRect(new SKRect((float)r.Area.X, (float)r.Area.Y, (float)r.Area.Right, (float)r.Area.Bottom), paint);
            });
        }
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
