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
        Draw(canvas, list.Ops, sources);
    }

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

    /// <summary>
    /// Draws <paramref name="ops"/> through <paramref name="effect"/>: drawn into a layer whose picture the effect's
    /// filter works on (ADR 0044).
    /// </summary>
    public static void DrawThrough(SKCanvas canvas, Evaluation.Looks.Effect effect, IEnumerable<DrawOp> ops, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(sources);
        using var filter = EffectFilters.Of(effect, sources.Proof);
        var saved = canvas.Save();
        if (filter is not null)
        {
            using var paint = new SKPaint { ImageFilter = filter };
            canvas.SaveLayer(paint);
        }

        Draw(canvas, ops, sources);
        canvas.RestoreToCount(saved);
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
        if (op.Opacity < 1)
        {
            // A layer, not a translucent paint, so a stroke doesn't show the fill beneath it.
            using var alpha = new SKPaint { Color = SKColors.White.WithAlpha((byte)Math.Round(op.Opacity * 255)) };
            canvas.SaveLayer(alpha);
        }

        switch (op)
        {
            case GroupOp g:
                DrawGroup(canvas, g, sources);
                break;
            case EffectOp e:
                DrawThrough(canvas, e.Effect, e.Children, sources);
                break;
            case ShapeOp s:
                DrawShape(canvas, s, sources.Proof);
                break;
            case ImageOp i:
                Pictures.Draw(canvas, sources.Asset(i.Asset), i.Width, i.Height, i.Fit, default, 1);
                break;
            case ArtOp a:
                Pictures.Draw(canvas, sources.Art(a.Card), a.Width, a.Height, a.Fit, a.Offset, a.Scale);
                break;
            case TextOp t:
                if (sources.Text(t) is { } laid)
                {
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

    private static void Place(SKCanvas canvas, Transform t)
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
        if (group.Clip is { } clip)
        {
            using var outline = Outlines.ToPath(clip.Outline);
            var matrix = SKMatrix.CreateTranslation((float)clip.Transform.X.Points, (float)clip.Transform.Y.Points)
                .PreConcat(SKMatrix.CreateRotationDegrees((float)clip.Transform.Rotation))
                .PreConcat(SKMatrix.CreateScale((float)clip.Transform.ScaleX, (float)clip.Transform.ScaleY));
            outline.Transform(matrix);
            canvas.ClipPath(outline, SKClipOperation.Intersect, antialias: true);
        }

        foreach (var child in group.Children)
        {
            Draw(canvas, child, sources);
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
