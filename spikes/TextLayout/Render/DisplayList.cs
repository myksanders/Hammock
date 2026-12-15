using SkiaSharp;

namespace Hammock.Spikes.TextLayout.Render;

/// <summary>
/// A resolution-independent list of drawing operations, in points.
/// Screen, PNG and PDF all draw from the same list: that is the "what you see is what prints" seam.
/// </summary>
public abstract record DrawOp;

public sealed record RectOp(SKRect Rect, SKColor Fill, float Radius = 0, SKColor? Stroke = null, float StrokeWidth = 0) : DrawOp;

public sealed record LineOp(SKPoint From, SKPoint To, SKColor Color, float Width) : DrawOp;

public sealed record GlyphRunOp(FontFile Font, float Size, ushort[] Glyphs, SKPoint[] Positions, SKColor Color) : DrawOp;

public sealed record SymbolOp(string SymbolId, SKRect Rect) : DrawOp;

/// <summary>Squiggly underline used to flag a problem (e.g. a broken card reference).</summary>
public sealed record WavyUnderlineOp(float X0, float X1, float Y, SKColor Color) : DrawOp;

public sealed class DisplayList
{
    public DisplayList(SKSize size) => Size = size;

    public SKSize Size { get; }
    public List<DrawOp> Ops { get; } = [];

    public void Add(DrawOp op) => Ops.Add(op);

    public void AddRange(IEnumerable<DrawOp> ops) => Ops.AddRange(ops);
}

/// <summary>Draws a display list onto any Skia canvas (a bitmap, the screen, or a PDF page).</summary>
public static class SkiaRenderer
{
    public static void Draw(SKCanvas canvas, DisplayList list, SymbolLibrary symbols)
    {
        using var paint = new SKPaint { IsAntialias = true };
        foreach (var op in list.Ops)
        {
            switch (op)
            {
                case RectOp r:
                    paint.Style = SKPaintStyle.Fill;
                    paint.Color = r.Fill;
                    canvas.DrawRoundRect(r.Rect, r.Radius, r.Radius, paint);
                    if (r.Stroke is { } stroke)
                    {
                        paint.Style = SKPaintStyle.Stroke;
                        paint.StrokeWidth = r.StrokeWidth;
                        paint.Color = stroke;
                        canvas.DrawRoundRect(r.Rect, r.Radius, r.Radius, paint);
                    }

                    break;
                case LineOp l:
                    paint.Style = SKPaintStyle.Stroke;
                    paint.StrokeWidth = l.Width;
                    paint.Color = l.Color;
                    canvas.DrawLine(l.From, l.To, paint);
                    break;
                case GlyphRunOp g:
                    DrawGlyphs(canvas, g, paint);
                    break;
                case SymbolOp s:
                    symbols.Draw(canvas, s.SymbolId, s.Rect);
                    break;
                case WavyUnderlineOp w:
                    DrawWavy(canvas, w, paint);
                    break;
                default:
                    throw new NotSupportedException(op.GetType().Name);
            }
        }
    }

    private static void DrawGlyphs(SKCanvas canvas, GlyphRunOp g, SKPaint paint)
    {
        using var font = new SKFont(g.Font.Typeface, g.Size) { Subpixel = true, Hinting = SKFontHinting.None, Edging = SKFontEdging.SubpixelAntialias };
        using var builder = new SKTextBlobBuilder();
        var run = builder.AllocatePositionedRun(font, g.Glyphs.Length);
        g.Glyphs.AsSpan().CopyTo(run.Glyphs);
        g.Positions.AsSpan().CopyTo(run.Positions);
        using var blob = builder.Build();
        if (blob is null)
        {
            return;
        }

        paint.Style = SKPaintStyle.Fill;
        paint.Color = g.Color;
        canvas.DrawText(blob, 0, 0, paint);
    }

    private static void DrawWavy(SKCanvas canvas, WavyUnderlineOp w, SKPaint paint)
    {
        using var path = new SKPath();
        const float step = 1.2f;
        path.MoveTo(w.X0, w.Y);
        var up = true;
        for (var x = w.X0 + step; x <= w.X1; x += step)
        {
            path.LineTo(x, w.Y + (up ? -0.6f : 0.6f));
            up = !up;
        }

        paint.Style = SKPaintStyle.Stroke;
        paint.StrokeWidth = 0.45f;
        paint.Color = w.Color;
        canvas.DrawPath(path, paint);
    }
}
