using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Draws display lists with SkiaSharp. Canvas units are points (1/72 inch), origin at the top-left trim corner.</summary>
public static class SkiaRenderer
{
    /// <summary>
    /// Draws <paramref name="list"/> onto <paramref name="canvas"/>, whose current matrix maps points to its
    /// pixels. Text is drawn as the glyph outlines <paramref name="sources"/> lays it out into.
    /// </summary>
    public static void Draw(SKCanvas canvas, DisplayList list, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(sources);
        var shown = sources.Finishes;
        if (shown is FinishView.InkOnly or FinishView.All)
        {
            DrawInk(canvas, list, sources);
        }

        FinishSheen.Draw(canvas, list, shown, sources);
    }

    // The card in its colours alone, as it is printed without foil or varnish.
    private static void DrawInk(SKCanvas canvas, DisplayList list, IRenderSources sources)
    {
        if (!list.Ops.Any(o => o.Blends))
        {
            Draw(canvas, list.Ops, sources);
            return;
        }

        if (sources.InkProof is not var (plain, inks))
        {
            // The card mixes with its own paper only, never with whatever the canvas shows around or beneath it.
            var whole = canvas.SaveLayer();
            Draw(canvas, list.Ops, sources);
            canvas.RestoreToCount(whole);
            return;
        }

        // Within the bleed, on paper, as it prints; what lies outside isn't printed, so it shows as usual.
        var bleed = (float)list.Bleed.Points;
        var card = SKRect.Create(-bleed, -bleed, (float)list.Size.Width.Points + (2 * bleed), (float)list.Size.Height.Points + (2 * bleed));
        var saved = canvas.Save();
        canvas.ClipRect(card, SKClipOperation.Difference);
        canvas.SaveLayer();
        Draw(canvas, list.Ops, sources);
        canvas.RestoreToCount(saved);
        saved = canvas.Save();
        canvas.ClipRect(card);
        InkProof.Draw(canvas, list.Ops, plain, inks);
        canvas.RestoreToCount(saved);
    }

    /// <summary>Draws <paramref name="ops"/> so they blend with each other but not with what is already there.</summary>
    internal static void DrawWhole(SKCanvas canvas, IReadOnlyList<DrawOp> ops, IRenderSources sources)
    {
        var saved = canvas.Save();
        if (ops.Any(o => o.Blends))
        {
            canvas.SaveLayer();
        }

        Draw(canvas, ops, sources);
        canvas.RestoreToCount(saved);
    }

    /// <summary>A layer's blend mode as Skia's.</summary>
    public static SKBlendMode Mode(LayerBlend blend) => blend switch
    {
        LayerBlend.Darken => SKBlendMode.Darken,
        LayerBlend.Multiply => SKBlendMode.Multiply,
        LayerBlend.ColourBurn => SKBlendMode.ColorBurn,
        LayerBlend.Lighten => SKBlendMode.Lighten,
        LayerBlend.Screen => SKBlendMode.Screen,
        LayerBlend.ColourDodge => SKBlendMode.ColorDodge,
        LayerBlend.Overlay => SKBlendMode.Overlay,
        LayerBlend.SoftLight => SKBlendMode.SoftLight,
        LayerBlend.HardLight => SKBlendMode.HardLight,
        LayerBlend.Difference => SKBlendMode.Difference,
        LayerBlend.Exclusion => SKBlendMode.Exclusion,
        LayerBlend.Hue => SKBlendMode.Hue,
        LayerBlend.Saturation => SKBlendMode.Saturation,
        LayerBlend.Colour => SKBlendMode.Color,
        LayerBlend.Luminosity => SKBlendMode.Luminosity,
        _ => SKBlendMode.SrcOver,
    };

    // On the black plate PDF's four colour modes don't mix: hue, saturation and colour leave the black beneath, and
    // luminosity brings its own (ISO 32000, 11.3.5.3).
    private static SKBlendMode Mode(LayerBlend blend, IRenderSources sources) =>
        sources is not PlateSources { Plate: InkPlate.Black } ? Mode(blend)
        : blend switch
        {
            LayerBlend.Hue or LayerBlend.Saturation or LayerBlend.Colour => SKBlendMode.DstOver,
            LayerBlend.Luminosity => SKBlendMode.SrcOver,
            _ => Mode(blend),
        };

    /// <summary>Draws <paramref name="ops"/> in the canvas's current space, as <see cref="Draw(SKCanvas, DisplayList, IRenderSources)"/> does.</summary>
    public static void Draw(SKCanvas canvas, IEnumerable<DrawOp> ops, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(ops);
        ArgumentNullException.ThrowIfNull(sources);
        foreach (var op in ops)
        {
            Draw(canvas, op, sources);
        }
    }

    // Pictures of looks bigger than this are cut to what shows; smaller ones are drawn whole, so panning keeps them.
    private const double MaxLookPixels = 8_000_000;

    // What shows of those is cut in steps of this many pixels.
    private const double LookTile = 512;

    /// <summary>
    /// Draws <paramref name="ops"/> through <paramref name="effect"/> (ADR 0047): drawn node by node into a picture at
    /// the canvas's resolution, or found among the sources' kept looks, and placed where the layer is.
    /// </summary>
    public static void DrawThrough(SKCanvas canvas, Evaluation.Looks.Effect effect, IReadOnlyList<DrawOp> ops, IRenderSources sources) =>
        DrawThrough(canvas, effect, ops, sources, inOwnColours: false);

    // On a plate, a part inOwnColours is worked out in the design's colours and then turned into inks, as a picture.
    internal static void DrawThrough(
        SKCanvas canvas, Evaluation.Looks.Effect effect, IReadOnlyList<DrawOp> ops, IRenderSources sources, bool inOwnColours, SKBlender? blender = null)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(sources);
        var m = canvas.TotalMatrix;
        var scale = Math.Sqrt(Math.Abs((m.ScaleX * m.ScaleY) - (m.SkewX * m.SkewY)));
        if (scale <= 0 || EffectPictures.Area(effect, ops, sources) is not { } area)
        {
            return;
        }

        if (area.Width * area.Height * scale * scale > MaxLookPixels)
        {
            var clip = canvas.LocalClipBounds;
            var (left, top, right, bottom) = Evaluation.Looks.EffectMeasure.Reach(effect, EffectPictures.Boxes(ops, sources)!);
            var reach = Math.Min(Math.Max(Math.Max(left, right), Math.Max(top, bottom)), 1e4);
            var shown = new RectD(clip.Left - reach, clip.Top - reach, clip.Width + (2 * reach), clip.Height + (2 * reach));

            // Out to whole tiles, so moving the view a little shows the same picture rather than drawing another.
            var tile = LookTile / scale;
            var (tx0, ty0) = (Math.Floor(shown.X / tile) * tile, Math.Floor(shown.Y / tile) * tile);
            shown = new RectD(tx0, ty0, (Math.Ceiling(shown.Right / tile) * tile) - tx0, (Math.Ceiling(shown.Bottom / tile) * tile) - ty0);
            if (EffectPictures.Intersect(area, shown) is not { } cut)
            {
                return;
            }

            area = cut;
        }

        // Where the canvas only scales and moves, the picture's pixels are the screen's own: lined up with them, so
        // the layer's edges stay as sharp as without a look.
        var aligned = m.SkewX == 0 && m.SkewY == 0 && m.ScaleX > 0 && m.ScaleY > 0;
        if (aligned)
        {
            // Only where the layer falls within a pixel matters, not where on the canvas, and only to a small part of a
            // pixel: moving the view by whole pixels then finds the same picture again.
            var (px, py) = (WithinPixel(m.TransX), WithinPixel(m.TransY));
            var (x0, y0) = (Math.Floor((area.X * m.ScaleX) + px), Math.Floor((area.Y * m.ScaleY) + py));
            var (x1, y1) = (Math.Ceiling((area.Right * m.ScaleX) + px), Math.Ceiling((area.Bottom * m.ScaleY) + py));
            area = new RectD((x0 - px) / m.ScaleX, (y0 - py) / m.ScaleY, (x1 - x0) / m.ScaleX, (y1 - y0) / m.ScaleY);
            scale = Math.Sqrt(m.ScaleX * m.ScaleY);
        }

        using var sampling = new SKPaint();
        if (blender is not null)
        {
            sampling.Blender = blender;
        }
        if (sources.Live is { } live)
        {
            using var shown = live.Get(effect, ops, area, scale, sources);
            var over = SKRect.Create((float)shown.Area.X, (float)shown.Area.Y, (float)shown.Area.Width, (float)shown.Area.Height);
            var exact = aligned && shown.Area == area && shown.Scale == scale;
            canvas.DrawImage(shown.Image, over, exact ? new SKSamplingOptions(SKFilterMode.Nearest) : new SKSamplingOptions(SKFilterMode.Linear), sampling);
            return;
        }

        var destination = SKRect.Create((float)area.X, (float)area.Y, (float)area.Width, (float)area.Height);
        var options = aligned ? new SKSamplingOptions(SKFilterMode.Nearest) : new SKSamplingOptions(SKFilterMode.Linear);
        if (sources is PlateSources plates)
        {
            using var part = EffectRaster.Render(effect, ops, area, scale, inOwnColours ? plates.Plain : sources);
            using var inked = inOwnColours ? plates.Inked(part) : null;
            canvas.DrawImage(inked ?? part, destination, options, sampling);
        }
        else if (sources.Looks is { } kept)
        {
            using var picture = kept.Get(effect, ops, area, scale, sources);
            canvas.DrawImage(picture.Image, destination, options, sampling);
        }
        else
        {
            using var image = EffectRaster.Render(effect, ops, area, scale, sources);
            canvas.DrawImage(image, destination, options, sampling);
        }
    }

    // How finely a layer's place within a pixel is told apart: finer than any change that shows.
    private const double PixelParts = 4096;

    private static double WithinPixel(double at)
    {
        var rounded = Math.Round(at * PixelParts) / PixelParts;
        return rounded - Math.Floor(rounded);
    }

    /// <summary>
    /// Renders <paramref name="list"/> to a new image at <paramref name="dpi"/>, on white, with the bleed or
    /// cut at the trim edge.
    /// </summary>
    public static SKImage Render(DisplayList list, double dpi, bool withBleed, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        var bleed = withBleed ? list.Bleed.Points : 0;
        var scale = dpi / 72;
        var width = (int)Math.Ceiling(((list.Size.Width.Points + (2 * bleed)) * scale) - 1e-9);
        var height = (int)Math.Ceiling(((list.Size.Height.Points + (2 * bleed)) * scale) - 1e-9);
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException($"Can't make a {width}×{height} image.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale((float)scale);
        canvas.Translate((float)bleed, (float)bleed);
        Draw(canvas, list, sources);
        return surface.Snapshot();
    }

    private static void Draw(SKCanvas canvas, DrawOp op, IRenderSources sources)
    {
        if (op.Opacity <= 0)
        {
            return;
        }

        var saved = canvas.Save();
        Place(canvas, op.Transform);
        if (op.IsLaidOnWhole)
        {
            using var laid = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(op.Opacity * 255)), BlendMode = Mode(op.Blend, sources) };
            canvas.SaveLayer(laid);
        }

        switch (op)
        {
            case GroupOp g:
                DrawGroup(canvas, g, sources);
                break;
            case EffectOp e:
                if (sources is PlateSources plates)
                {
                    plates.DrawLook(canvas, e.Effect, e.Children);
                }
                else
                {
                    DrawThrough(canvas, e.Effect, e.Children, sources);
                }

                break;
            case ShapeOp s:
                DrawShape(canvas, s, sources.Proof);
                break;
            case ImageOp i:
                Pictures.Draw(canvas, sources.Asset(i.Asset), i.Width, i.Height, i.Fit, default, 1, i.Scaling);
                break;
            case ArtOp a:
                Pictures.Draw(canvas, sources.Art(a.Card), a.Width, a.Height, a.Fit, a.Offset, a.Scale, a.Scaling);
                break;
            case TextOp t:
                if (sources.Text(t) is { } laid)
                {
                    if (laid.Outlined(t.Stroke) is { } around)
                    {
                        DrawShape(canvas, around, sources.Proof);
                    }

                    foreach (var piece in laid.Pieces)
                    {
                        DrawShape(canvas, new ShapeOp(Transform.Identity, 1, new PathOutline(piece.Outline), new SolidPaint(piece.Colour), null), sources.Proof);
                    }

                    foreach (var symbol in laid.Symbols)
                    {
                        DrawSymbol(canvas, symbol, sources);
                    }
                }

                break;
            default:
                throw new NotSupportedException($"No way to draw a {op.GetType().Name}.");
        }

        canvas.RestoreToCount(saved);
    }

    /// <summary>
    /// A symbol in text (ADR 0030): its picture or drawing scaled into its box. A tinted symbol keeps only its shape and
    /// transparency, filled with the text's colour.
    /// </summary>
    private static void DrawSymbol(SKCanvas canvas, PlacedSymbol placed, IRenderSources sources)
    {
        var symbol = placed.Symbol;
        var saved = canvas.Save();
        canvas.Translate((float)placed.X.Points, (float)placed.Y.Points);
        if (symbol.Tint)
        {
            using var tint = new SKPaint { ColorFilter = SKColorFilter.CreateBlendMode((SKColor)Paints.Screen(placed.Ink, 1, sources.Proof), SKBlendMode.SrcIn) };
            canvas.SaveLayer(tint);
        }

        if (symbol.Asset is { } asset)
        {
            Pictures.Draw(canvas, sources.Asset(asset), placed.Width, placed.Height, ImageFit.Fill, default, 1);
        }
        else
        {
            canvas.Scale((float)(placed.Width.Points / symbol.Width.Points), (float)(placed.Height.Points / symbol.Height.Points));
            foreach (var op in symbol.Drawing)
            {
                Draw(canvas, op, sources);
            }
        }

        canvas.RestoreToCount(saved);
    }

    internal static void Place(SKCanvas canvas, Transform t)
    {
        canvas.Translate((float)t.X.Points, (float)t.Y.Points);
        if (t.Rotation != 0)
        {
            canvas.RotateDegrees((float)t.Rotation);
        }

        if (t.ScaleX != 1 || t.ScaleY != 1)
        {
            canvas.Scale((float)t.ScaleX, (float)t.ScaleY);
        }
    }

    private static void DrawGroup(SKCanvas canvas, GroupOp group, IRenderSources sources)
    {
        Clip(canvas, group);
        foreach (var child in group.Children)
        {
            Draw(canvas, child, sources);
        }
    }

    /// <summary>Cuts what is drawn from now on to the shape <paramref name="group"/> clips to, if it does.</summary>
    internal static void Clip(SKCanvas canvas, GroupOp group)
    {
        if (group.Clip is { } clip)
        {
            using var outline = Outlines.ToPath(clip.Outline);
            var matrix = SKMatrix.CreateTranslation((float)clip.Transform.X.Points, (float)clip.Transform.Y.Points)
                .PreConcat(SKMatrix.CreateRotationDegrees((float)clip.Transform.Rotation))
                .PreConcat(SKMatrix.CreateScale((float)clip.Transform.ScaleX, (float)clip.Transform.ScaleY));
            outline.Transform(matrix);
            canvas.ClipPath(outline, SKClipOperation.Intersect, antialias: true);
        }
    }

    private static void DrawShape(SKCanvas canvas, ShapeOp shape, IColourProof? proof)
    {
        using var path = Outlines.ToPath(shape.Outline);
        if (shape.Fill is { } fill)
        {
            using var paint = Paints.Fill(fill, proof);
            canvas.DrawPath(path, paint);
        }

        if (shape.Stroke is { } stroke && stroke.Width > Length.Zero)
        {
            using var paint = Paints.Stroke(stroke, proof);
            canvas.DrawPath(path, paint);
        }
    }
}
