using SkiaSharp;

namespace Hammock.Spikes.TextLayout.Render;

/// <summary>
/// A resolution-independent list of drawing operations, in points, origin at the card's top-left trim corner.
/// Operations may extend beyond the trim into the bleed. Screen, PNG and PDF all draw from the same list:
/// that is the "what you see is what prints" seam.
/// </summary>
public abstract record DrawOp;

/// <summary>A (rounded) rectangle. A null fill means outline only.</summary>
public sealed record RectOp(SKRect Rect, Ink? Fill, float Radius = 0, Ink? Stroke = null, float StrokeWidth = 0) : DrawOp;

public sealed record LineOp(SKPoint From, SKPoint To, Ink Color, float Width) : DrawOp;

public sealed record GlyphRunOp(FontFile Font, float Size, ushort[] Glyphs, SKPoint[] Positions, Ink Color) : DrawOp;

public sealed record SymbolOp(string SymbolId, SKRect Rect) : DrawOp;

/// <summary>Squiggly underline used to flag a problem (e.g. a broken card reference).</summary>
public sealed record WavyUnderlineOp(float X0, float X1, float Y, Ink Color) : DrawOp;

/// <summary>A placed raster image (artwork). Pixels are sRGB unless the image carries another profile.</summary>
public sealed record ImageOp(SKImage Image, SKRect Rect) : DrawOp;

/// <summary>
/// A soft glow behind some content: the content's shape, blurred by <see cref="Radius"/> points, filled with
/// <see cref="Color"/>. The radius is physical, so the glow looks the same at any output resolution.
/// </summary>
public sealed record GlowOp(IReadOnlyList<DrawOp> Content, Ink Color, float Radius) : DrawOp;

public sealed class DisplayList
{
    public DisplayList(SKSize size) => Size = size;

    /// <summary>The trim size.</summary>
    public SKSize Size { get; }
    public List<DrawOp> Ops { get; } = [];

    public void Add(DrawOp op) => Ops.Add(op);

    public void AddRange(IEnumerable<DrawOp> ops) => Ops.AddRange(ops);
}

/// <summary>Draws a display list onto any Skia canvas (a bitmap, the screen, or a PDF page).</summary>
public static class SkiaRenderer
{
    public static void Draw(SKCanvas canvas, DisplayList list, SymbolLibrary symbols, IInkConverter? inks = null) =>
        DrawOps(canvas, list.Ops, symbols, inks ?? NaiveInkConverter.Instance);

    private static void DrawOps(SKCanvas canvas, IEnumerable<DrawOp> ops, SymbolLibrary symbols, IInkConverter inks)
    {
        using var paint = new SKPaint { IsAntialias = true };
        foreach (var op in ops)
        {
            switch (op)
            {
                case RectOp r:
                    if (r.Fill is { } fill)
                    {
                        paint.Style = SKPaintStyle.Fill;
                        paint.Color = inks.ToScreen(fill);
                        canvas.DrawRoundRect(r.Rect, r.Radius, r.Radius, paint);
                    }

                    if (r.Stroke is { } stroke)
                    {
                        paint.Style = SKPaintStyle.Stroke;
                        paint.StrokeWidth = r.StrokeWidth;
                        paint.Color = inks.ToScreen(stroke);
                        canvas.DrawRoundRect(r.Rect, r.Radius, r.Radius, paint);
                    }

                    break;
                case LineOp l:
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = l.Width;
                    paint.Color = inks.ToScreen(l.Color);
                    canvas.DrawLine(l.From, l.To, paint);
                    break;
                case GlyphRunOp g:
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = inks.ToScreen(g.Color);
                    DrawGlyphs(canvas, g, paint);
                    break;
                case SymbolOp s:
                    symbols.Draw(canvas, s.SymbolId, s.Rect);
                    break;
                case WavyUnderlineOp w:
                    paint.Color = inks.ToScreen(w.Color);
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = 0.45f;
                    using (var path = WavyPath(w))
                    {
                        canvas.DrawPath(path, paint);
                    }

                    break;
                case ImageOp i:
                    using (var sampled = new SKPaint { IsAntialias = true })
                    {
                        canvas.DrawImage(i.Image, i.Rect, new SKSamplingOptions(SKCubicResampler.Mitchell), sampled);
                    }

                    break;
                case GlowOp glow:
                    DrawGlow(canvas, glow, symbols, inks);
                    break;
                default:
                    throw new NotSupportedException(op.GetType().Name);
            }
        }
    }

    /// <summary>Glow = the content drawn as a solid silhouette, blurred, in the glow colour.</summary>
    private static void DrawGlow(SKCanvas canvas, GlowOp glow, SymbolLibrary symbols, IInkConverter inks)
    {
        var color = inks.ToScreen(glow.Color);
        using var layerPaint = new SKPaint
        {
            ImageFilter = SKImageFilter.CreateBlur(glow.Radius / 2, glow.Radius / 2),
            ColorFilter = SKColorFilter.CreateBlendMode(color, SKBlendMode.SrcIn),
        };
        canvas.SaveLayer(layerPaint);
        DrawOps(canvas, glow.Content, symbols, inks);
        canvas.Restore();
    }

    public static void DrawGlyphs(SKCanvas canvas, GlyphRunOp g, SKPaint paint)
    {
        using var font = new SKFont(g.Font.Typeface, g.Size) { Subpixel = true, Hinting = SKFontHinting.None, Edging = SKFontEdging.SubpixelAntialias };
        using var builder = new SKTextBlobBuilder();
        var run = builder.AllocatePositionedRun(font, g.Glyphs.Length);
        g.Glyphs.AsSpan().CopyTo(run.Glyphs);
        g.Positions.AsSpan().CopyTo(run.Positions);
        using var blob = builder.Build();
        if (blob is not null)
        {
            canvas.DrawText(blob, 0, 0, paint);
        }
    }

    public static SKPath WavyPath(WavyUnderlineOp w)
    {
        var path = new SKPath();
        const float step = 1.2f;
        path.MoveTo(w.X0, w.Y);
        var up = true;
        for (var x = w.X0 + step; x <= w.X1; x += step)
        {
            path.LineTo(x, w.Y + (up ? -0.6f : 0.6f));
            up = !up;
        }

        return path;
    }
}
