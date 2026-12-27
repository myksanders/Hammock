using System.Numerics;
using Hammock.Evaluation;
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
        FinishPicture f => r.Sources.InHalfFloats ? r.Paint(Finished(r, f)) : r.PaintBytes(Finished(r, f)),
        FinishLight l => FinishLights.Draw(r, l),
        BlurEffect b => Blur(r, b),
        OffsetEffect o => Offset(r, o),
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
        GradientMapEffect { IsPlain: false } m => Ramps.Map(r, m),
        GradientMapEffect m => Filtered(r, m.Picture, ColourShaders.GradientMap(Colour(r, m.Shadows, 1), Colour(r, m.Midtones, 1), Colour(r, m.Highlights, 1))),
        MaskEffect m => Mask(r, m),
        CompositeEffect c => Composite(r, c),
        HeightNormalEffect n => HeightToNormal(r, n),
        LightEffect l => Filtered(r, l.Normals, ColourShaders.Light(l.Angle, l.Altitude, Colour(r, l.Colour, 1), l.Part)),
        SolidEffect s => Solid(r, s),
        GradientEffect { IsPlain: true, Style: LookGradient.Linear or LookGradient.Radial } g => Gradient(r, g),
        GradientEffect g => Ramps.Draw(r, g),
        NoiseEffect { Kind: LookNoise.Fibres or LookNoise.Scratches } n => Strands.Draw(r, n),
        NoiseEffect n => Noise.Draw(r, n),
        PatternEffect p => Patterns.Draw(r, p),
        AssetEffect a => LaidPictures.Draw(r, r.Sources.Asset(a.Asset), a.Lay),
        ArtEffect a => LaidPictures.Draw(r, r.Sources.Art(a.Card), a.Lay),
        WarpEffect w => Moves.Warp(r, w),
        TransformEffect t => Moves.Transform(r, t),
        StreakBlurEffect s => Moves.Streak(r, s),
        ShapeFillEffect s => FillShape(r, s),
        FillCopiesEffect f => Copies.Fill(r, f),
        PictureCopiesEffect p => Copies.Draw(r, p),
        _ => throw new NotSupportedException($"No way to draw a {effect.GetType().Name}."),
    };

    /// <summary>A colour as the screen (or the soft proof) shows it, with <paramref name="opacity"/> as alpha.</summary>
    public static SKColor Colour(EffectRaster r, Model.Templates.Colour colour, double opacity) =>
        (SKColor)Paints.Screen(colour, Math.Clamp(opacity, 0, 1), r.Sources.Proof);

    private static SKImage Blur(EffectRaster r, BlurEffect b)
    {
        if (b.Radius.Points <= 0)
        {
            return r.Paint(c => c.DrawImage(r.Image(b.Picture), 0, 0));
        }

        // A Gaussian whose spread is half the radius: by the radius it has all but faded.
        var (sx, sy) = ((float)(b.Radius.Points / 2 * r.ScaleX), (float)(b.Radius.Points / 2 * r.ScaleY));
        using var filter = SKImageFilter.CreateBlur(sx, sy, SKShaderTileMode.Decal);
        using var paint = new SKPaint { ImageFilter = filter };
        if (!EffectMeasure.IsEndless(b.Picture))
        {
            if (!r.Sources.InHalfFloats)
            {
                return r.Through(r.Image(b.Picture), paint);
            }

            var pixels = ReadBlended(r.Image(b.Picture));
            FineBlur.Apply(pixels, r.Width, r.Height, sx, sy);
            return WriteBlended(r, pixels);
        }

        // What has no edge goes on past the area, and what lies there blurs into it.
        var (left, top) = ((int)Math.Ceiling(3 * sx) + 1, (int)Math.Ceiling(3 * sy) + 1);
        using var wide = Around(r, b.Picture, -left, -top, r.Width + (2 * left), r.Height + (2 * top));
        if (!r.Sources.InHalfFloats)
        {
            return r.Paint(c => c.DrawImage(wide, -left, -top, paint));
        }

        var blurred = ReadBlended(wide);
        FineBlur.Apply(blurred, wide.Width, wide.Height, sx, sy);
        var middle = new Vector4[r.Width * r.Height];
        for (var y = 0; y < r.Height; y++)
        {
            blurred.AsSpan(((y + top) * wide.Width) + left, r.Width).CopyTo(middle.AsSpan(y * r.Width));
        }

        return WriteBlended(r, middle);
    }

    private static SKImage Offset(EffectRaster r, OffsetEffect o)
    {
        var (x, y) = (o.X.Points * r.ScaleX, o.Y.Points * r.ScaleY);
        if (!EffectMeasure.IsEndless(o.Picture))
        {
            return r.Paint(c => c.DrawImage(r.Image(o.Picture), (float)x, (float)y));
        }

        // What has no edge moves in from past the area: the picture is taken from there, on the same pixels.
        var (left, top) = (-(int)Math.Floor(x) - 1, -(int)Math.Floor(y) - 1);
        using var there = Around(r, o.Picture, left, top, r.Width + 2, r.Height + 2);
        return r.Paint(c => c.DrawImage(there, (float)(x + left), (float)(y + top)));
    }

    // The picture over an area given in this one's pixels, from its top left.
    private static SKImage Around(EffectRaster r, Effect effect, int left, int top, int width, int height) => r.Elsewhere(
        effect, new RectD(r.Area.X + (left / r.ScaleX), r.Area.Y + (top / r.ScaleY), width / r.ScaleX, height / r.ScaleY), width, height);

    private static SKImage Filtered(EffectRaster r, Effect input, SKColorFilter filter)
    {
        using (filter)
        using (var paint = new SKPaint { ColorFilter = filter })
        {
            var image = r.Image(input);
            return r.PaintPixels(c => c.DrawImage(image, 0, 0, paint));
        }
    }

    private static SKImage Faded(EffectRaster r, SKImage input, double opacity)
    {
        using var paint = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(255 * Math.Clamp(opacity, 0, 1))) };
        return r.PaintPixels(c => c.DrawImage(input, 0, 0, paint));
    }

    private static SKImage Blend(EffectRaster r, BlendEffect b)
    {
        var (below, above) = (r.Image(b.Below), r.Image(b.Above));
        return r.PaintPixels(c =>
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
        return r.PaintPixels(c =>
        {
            c.DrawImage(picture, 0, 0);
            using var paint = new SKPaint { BlendMode = m.Invert ? SKBlendMode.DstOut : SKBlendMode.DstIn, ColorFilter = brightness };
            c.DrawImage(mask, 0, 0, paint);
        });
    }

    private static SKImage Composite(EffectRaster r, CompositeEffect composite)
    {
        var (picture, other) = (r.Image(composite.Picture), r.Image(composite.Other));
        return r.PaintPixels(c =>
        {
            c.DrawImage(other, 0, 0);
            using var paint = new SKPaint
            {
                BlendMode = composite.Mode switch
                {
                    LookComposite.Behind => SKBlendMode.DstOver,
                    LookComposite.Inside => SKBlendMode.SrcIn,
                    LookComposite.Outside => SKBlendMode.SrcOut,
                    LookComposite.Onto => SKBlendMode.SrcATop,
                    _ => SKBlendMode.SrcOver,
                },
            };
            c.DrawImage(picture, 0, 0, paint);
        });
    }

    // Pixels read and written as floats from 0 to 1, colours unpremultiplied, so the arithmetic nodes keep the
    // precision the pictures between nodes have (ADR 0048).
    internal static (float[] Pixels, int Width, int Height) Read(SKImage image)
    {
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.RgbaF32, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
        var pixels = new float[image.Width * image.Height * 4];
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            var start = handle.AddrOfPinnedObject();
            Bands.For(image.Width, image.Height, (from, to) =>
            {
                if (!image.ReadPixels(info.WithSize(image.Width, to - from), start + (nint)((long)from * info.RowBytes), info.RowBytes, 0, from))
                {
                    throw new InvalidOperationException("Can't read a look's picture.");
                }
            });
        }
        finally
        {
            handle.Free();
        }

        return (pixels, image.Width, image.Height);
    }

    private static Action<SKCanvas> Finished(EffectRaster r, FinishPicture f) => canvas =>
    {
        r.ToPoints(canvas);
        FinishPictures.Draw(canvas, r.LayerOps, f.Finish, r.Sources);
    };

    internal static SKImage Write(EffectRaster r, float[] pixels, int width, int height)
    {
        var info = new SKImageInfo(width, height, SKColorType.RgbaF32, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            using var floats = SKImage.FromPixelCopy(info, handle.AddrOfPinnedObject(), info.RowBytes)
                ?? throw new InvalidOperationException("Can't make a look's picture.");
            return r.PaintPixels(c => c.DrawImage(floats, 0, 0));
        }
        finally
        {
            handle.Free();
        }
    }

    /// <summary>
    /// Pixels with their colours already multiplied by their coverage: what may be averaged with its neighbours, for nodes that
    /// take a point from between pixels.
    /// </summary>
    internal static Vector4[] ReadBlended(SKImage image)
    {
        var info = new SKImageInfo(image.Width, image.Height, SKColorType.RgbaF32, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        var pixels = new Vector4[image.Width * image.Height];
        Pinned(pixels, start => Bands.For(image.Width, image.Height, (from, to) =>
        {
            if (!image.ReadPixels(info.WithSize(image.Width, to - from), start + (nint)((long)from * info.RowBytes), info.RowBytes, 0, from))
            {
                throw new InvalidOperationException("Can't read a look's picture.");
            }
        }));
        return pixels;
    }

    internal static SKImage WriteBlended(EffectRaster r, Vector4[] pixels)
    {
        var info = new SKImageInfo(r.Width, r.Height, SKColorType.RgbaF32, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        SKImage? image = null;
        Pinned(pixels, start =>
        {
            using var floats = SKImage.FromPixels(info, start, info.RowBytes) ?? throw new InvalidOperationException("Can't make a look's picture.");
            image = r.PaintPixels(c => c.DrawImage(floats, 0, 0));
        });
        return image!;
    }

    private static void Pinned(Vector4[] pixels, Action<nint> work)
    {
        var handle = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            work(handle.AddrOfPinnedObject());
        }
        finally
        {
            handle.Free();
        }
    }

    // Grow: each pixel takes the colour of the nearest covered pixel, and as much coverage as the edge, moved out by the
    // amount, gives it. Shrink: each pixel loses the coverage that the edge, moved in, no longer gives it. The edge is
    // where coverage is half, found between pixels (EdgeField), so a slanted edge moves without steps.
    private static SKImage Grow(EffectRaster r, GrowEffect g)
    {
        var input = r.Image(g.Picture);
        var amount = Math.Abs(g.Amount.Points * r.Scale);
        if (amount < 1e-6)
        {
            return r.Paint(c => c.DrawImage(input, 0, 0));
        }

        var grows = g.Amount.Points > 0;
        var (pixels, width, height) = Read(input);
        var covered = Covered(pixels);
        var edge = EdgeField.Of(pixels, covered, grows, width, height);
        var result = new float[pixels.Length];
        Bands.For(width, height, (from, to) =>
        {
            for (var i = from * width; i < to * width; i++)
            {
                var alpha = pixels[(i * 4) + 3];
                var passed = edge.Passed(i, amount);
                var colour = grows && !covered[i] ? edge.Nearest(i) : i;
                Array.Copy(pixels, colour * 4, result, i * 4, 3);
                result[(i * 4) + 3] = grows ? Math.Max(alpha, passed) : Math.Min(alpha, 1 - passed);
            }
        });

        return Write(r, result, width, height);
    }

    // "Covered" is half or more, the edge an anti-aliased shape draws.
    private static bool[] Covered(float[] pixels)
    {
        var covered = new bool[pixels.Length / 4];
        for (var i = 0; i < covered.Length; i++)
        {
            covered[i] = pixels[(i * 4) + 3] >= 0.5f;
        }

        return covered;
    }

    private static SKImage Distance(EffectRaster r, DistanceEffect d)
    {
        var (pixels, width, height) = Read(r.Image(d.Picture));
        var range = Math.Max(d.Range.Points * r.Scale, 1e-3);
        var covered = Covered(pixels);
        var inside = d.Side == LookSide.Outside ? null : EdgeField.Of(pixels, covered, false, width, height);
        var outside = d.Side == LookSide.Inside ? null : EdgeField.Of(pixels, covered, true, width, height);

        var result = new float[pixels.Length];
        Bands.For(width, height, (from, to) =>
        {
            for (var i = from * width; i < to * width; i++)
            {
                var alpha = pixels[(i * 4) + 3];
                var (grey, cover) = d.Side switch
                {
                    LookSide.Inside => (covered[i] ? (float)inside!.Share(i, range) : 0, alpha),

                    // Rising through middle grey at the edge: down to black at the range outside, up to white inside.
                    LookSide.Across => ((float)(covered[i] ? 0.5 + (0.5 * inside!.Share(i, range)) : 0.5 * (1 - outside!.Share(i, range))), 1),
                    _ => (1, Math.Max(alpha, covered[i] ? 1 : (float)(1 - outside!.Share(i, range)))),
                };
                (result[i * 4], result[(i * 4) + 1], result[(i * 4) + 2], result[(i * 4) + 3]) = (grey, grey, grey, cover);
            }
        });

        return Write(r, result, width, height);
    }

    /// <summary>
    /// How far the pixels on one side of an edge are from it, in pixels. Distances are measured from pixel centres, then
    /// moved by where the edge crosses the nearest pixel across it, found from that pixel's coverage and the way its edge
    /// faces (Gustavson and Strand's anti-aliased distance transform), so a slanted edge is a smooth slope, not a
    /// staircase that a light would pick out in stripes.
    /// </summary>
    private sealed class EdgeField
    {
        // How far around the nearest seed to look for the pixel with the shortest way to the edge.
        private const int Around = 2;

        // The way to the edge is never longer than the way to the nearest seed's centre, and shorter by less than this: a
        // pixel the edge crosses lies at most a diagonal nearer than the seed beside it.
        private const double Slack = 1.5;

        private readonly float[] _distance;
        private readonly int[] _nearest;
        private readonly bool[] _covered;
        private readonly bool _side;
        private readonly bool[] _edge;
        private readonly float[] _offsets;
        private readonly int _width;
        private readonly int _height;

        private EdgeField(bool[] covered, bool side, bool[] seeds, bool[] edge, float[] offsets, int width, int height)
        {
            (_distance, _nearest) = DistanceField.Of(seeds, width, height);
            _covered = covered;
            _side = side;
            _edge = edge;
            _offsets = offsets;
            _width = width;
            _height = height;
        }

        /// <summary>
        /// The field that measures to the pixels with <paramref name="covered"/> as <paramref name="side"/>, from the others:
        /// to covered pixels it measures outside the edge, to uncovered ones inside it.
        /// </summary>
        /// <remarks>
        /// Seeds are the pixels just across the edge: those of the side that lie beside one that isn't. The nearest seed by
        /// centre is a first guess; the pixels around it are tried too, keeping whichever gives the shortest way to the edge
        /// itself, so the distance doesn't jump as the nearest pixel changes along a slanted edge. Where the edge has left a
        /// seed full and crosses the pixel beside it, only that pixel tells where, so pixels it covers in part are tried
        /// whichever side they are on.
        /// </remarks>
        public static EdgeField Of(float[] pixels, bool[] covered, bool side, int width, int height)
        {
            var seeds = new bool[covered.Length];
            var edge = new bool[covered.Length];
            var offsets = new float[covered.Length];
            Bands.For(width, height, (from, to) =>
            {
                for (var y = from; y < to; y++)
                {
                    var (above, here, below) = (Math.Max(0, y - 1) * width, y * width, Math.Min(height - 1, y + 1) * width);
                    int Column(int x) => (covered[above + x] ? 1 : 0) + (covered[here + x] ? 1 : 0) + (covered[below + x] ? 1 : 0);

                    // How many of the nine pixels at and around each are covered: when all or none are, no edge is beside it.
                    var (left, middle) = (Column(0), Column(0));
                    for (var x = 0; x < width; x++)
                    {
                        var right = Column(Math.Min(width - 1, x + 1));
                        var around = left + middle + right;
                        (left, middle) = (middle, right);
                        if (around is 0 or 9)
                        {
                            continue;
                        }

                        var i = here + x;
                        seeds[i] = covered[i] == side;
                        if (seeds[i] || pixels[(i * 4) + 3] is > 0 and < 1)
                        {
                            edge[i] = true;
                            offsets[i] = (float)EdgeOffset(pixels, x, y, width, height) * (side ? 1 : -1);
                        }
                    }
                }
            });
            return new EdgeField(covered, side, seeds, edge, offsets, width, height);
        }

        // How far the edge is from a pixel's centre, towards the inside: positive when the centre is outside it.
        private static double EdgeOffset(float[] pixels, int x, int y, int width, int height)
        {
            double A(int dx, int dy) => pixels[(((Math.Clamp(y + dy, 0, height - 1) * width) + Math.Clamp(x + dx, 0, width - 1)) * 4) + 3];
            var gx = A(1, -1) + (2 * A(1, 0)) + A(1, 1) - A(-1, -1) - (2 * A(-1, 0)) - A(-1, 1);
            var gy = A(-1, 1) + (2 * A(0, 1)) + A(1, 1) - A(-1, -1) - (2 * A(0, -1)) - A(1, -1);
            var here = A(0, 0);
            var drawn = DistanceField.EdgeOffset(here, gx, gy);
            var length = Math.Sqrt((gx * gx) + (gy * gy));
            if (length < 1e-9)
            {
                return drawn;
            }

            // An edge drawn sharp goes from nothing to all within the two pixels across it, and coverage tells where in its
            // pixel it lies. A soft one (enlarged art, a blur) takes longer: there, half is as far as the slope says.
            var (nx, ny) = (gx / length, gy / length);
            var (sx, sy) = (Math.Sign(nx), Math.Sign(ny));
            var (inside, outside) = (Across(1), Across(-1));
            var softness = Math.Clamp(2 * (1 - (inside - outside)), 0, 1);
            var slope = here < 0.5 ? inside - here : here - outside;
            return softness <= 0 || slope <= 1e-6 ? drawn : drawn + (softness * (Math.Clamp((0.5 - here) / slope, -1, 1) - drawn));

            // Coverage a pixel away, square to the edge, from the four pixels round that point.
            double Across(int way)
            {
                var (h, v) = (Math.Abs(nx), Math.Abs(ny));
                return ((1 - h) * (((1 - v) * here) + (v * A(0, way * sy)))) + (h * (((1 - v) * A(way * sx, 0)) + (v * A(way * sx, way * sy))));
            }
        }

        /// <summary>The nearest pixel across the edge from pixel <paramref name="i"/>, or that pixel itself when there is none.</summary>
        public int Nearest(int i) => _nearest[i] < 0 ? i : _nearest[i];

        /// <summary>
        /// How far pixel <paramref name="i"/> is from the edge, as a share of <paramref name="range"/>: 0 at it, 1 at the range
        /// and beyond.
        /// </summary>
        public double Share(int i, double range) =>
            _distance[i] >= range + Slack ? 1 : Math.Clamp(ToEdge(i) / range, 0, 1);

        /// <summary>
        /// How much of pixel <paramref name="i"/> the edge has passed, 0 to 1, once it has moved by <paramref name="amount"/>
        /// towards the pixels measured from.
        /// </summary>
        public float Passed(int i, double amount)
        {
            // Across the edge already, and not beside it: not a seed, so not at 0 from the nearest one.
            if (_covered[i] == _side && _distance[i] > 0)
            {
                return 1;
            }

            // Only pixels close to where the edge goes need the exact way to it.
            if (_distance[i] >= amount + 0.5 + Slack)
            {
                return 0;
            }

            return _distance[i] <= amount - 0.5 ? 1 : (float)Math.Clamp(amount - ToEdge(i) + 0.5, 0, 1);
        }

        // The way from a pixel's centre to the edge; negative when the edge has passed the centre. Along an edge that is
        // almost level or upright, the seed nearest by centre can be well to the side, where the edge steps to the next row
        // of pixels: while the best pixel is at the rim of those tried, the ones around it are tried as well.
        private double ToEdge(int i)
        {
            var (x, y) = (i % _width, i / _width);
            var (cx, cy) = (_nearest[i] % _width, _nearest[i] / _width);
            var best = _distance[i] + _offsets[_nearest[i]];
            while (true)
            {
                var (bx, by) = (cx, cy);
                for (var qy = Math.Max(0, cy - Around); qy <= Math.Min(_height - 1, cy + Around); qy++)
                {
                    for (var qx = Math.Max(0, cx - Around); qx <= Math.Min(_width - 1, cx + Around); qx++)
                    {
                        var q = (qy * _width) + qx;
                        if (!_edge[q])
                        {
                            continue;
                        }

                        // Shorter only when its centre is nearer than this.
                        var within = best - _offsets[q];
                        var squared = ((qx - x) * (qx - x)) + ((qy - y) * (qy - y));
                        if (within > 0 && squared < within * within)
                        {
                            (best, bx, by) = (MathF.Sqrt(squared) + _offsets[q], qx, qy);
                        }
                    }
                }

                if (Math.Abs(bx - cx) < Around && Math.Abs(by - cy) < Around)
                {
                    return best;
                }

                (cx, cy) = (bx, by);
            }
        }
    }

    // Brightness times coverage is height, Depth high at white; its slope across and up, in pixels, tilts the normal.
    private static SKImage HeightToNormal(EffectRaster r, HeightNormalEffect n)
    {
        var (pixels, width, height) = Read(r.Image(n.Picture));
        var depth = n.Depth.Points * r.Scale;
        var heights = new double[width * height];
        Bands.For(width, height, (from, to) =>
        {
            for (var i = from * width; i < to * width; i++)
            {
                var p = i * 4;
                var luma = (0.2126 * pixels[p]) + (0.7152 * pixels[p + 1]) + (0.0722 * pixels[p + 2]);
                heights[i] = luma * pixels[p + 3] * depth;
            }
        });

        var result = new float[pixels.Length];
        Bands.For(width, height, (from, to) =>
        {
            for (var y = from; y < to; y++)
            {
                var (above, here, below) = (Math.Max(0, y - 1) * width, y * width, Math.Min(height - 1, y + 1) * width);
                for (var x = 0; x < width; x++)
                {
                    // Sobel: the slope over three rows (or columns), the middle one counting twice.
                    var (left, right) = (Math.Max(0, x - 1), Math.Min(width - 1, x + 1));
                    var across = ((heights[above + right] + (2 * heights[here + right]) + heights[below + right])
                        - (heights[above + left] + (2 * heights[here + left]) + heights[below + left])) / 8;
                    var up = ((heights[above + left] + (2 * heights[above + x]) + heights[above + right])
                        - (heights[below + left] + (2 * heights[below + x]) + heights[below + right])) / 8;
                    var length = Math.Sqrt((across * across) + (up * up) + 1);
                    var p = (here + x) * 4;
                    result[p] = Encode(-across / length);
                    result[p + 1] = Encode(-up / length);
                    result[p + 2] = Encode(1 / length);
                    result[p + 3] = pixels[p + 3];
                }
            }
        });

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
        if (g.Style == LookGradient.Radial)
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
        using var path = r.Geometry.Path(s.Shape);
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
        LookBlend.HardLight => SKBlendMode.HardLight,
        LookBlend.Difference => SKBlendMode.Difference,
        LookBlend.Exclusion => SKBlendMode.Exclusion,
        LookBlend.Hue => SKBlendMode.Hue,
        LookBlend.Saturation => SKBlendMode.Saturation,
        LookBlend.Colour => SKBlendMode.Color,
        LookBlend.Luminosity => SKBlendMode.Luminosity,
        _ => SKBlendMode.SrcOver,
    };
}
