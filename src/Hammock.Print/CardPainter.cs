using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Print.Pdf;
using Hammock.Rendering;
using SkiaSharp;
using static Hammock.Print.Pdf.PdfFile;

namespace Hammock.Print;

/// <summary>
/// Paints a card's display list into one PDF content stream, as <see cref="SkiaRenderer"/> draws it on screen: the
/// same shapes, pictures and laid-out text, in vectors. Translucent layers become transparency groups of their own.
/// </summary>
internal sealed class CardPainter
{
    private readonly PrintObjects _objects;
    private readonly IRenderSources _sources;
    private readonly RectD _bounds;

    // A tinted symbol's ink: everything inside it is painted in this colour, keeping only its shape (ADR 0030).
    private Colour? _ink;

    /// <param name="bounds">What can show, in this stream's own space: a translucent group's box is cut to it.</param>
    public CardPainter(PrintObjects objects, IRenderSources sources, RectD bounds, Colour? ink = null)
    {
        _objects = objects;
        _sources = sources;
        _bounds = bounds;
        _ink = ink;
    }

    public PdfContent Content { get; } = new();

    public PdfResources Resources { get; } = new();

    public void Paint(IEnumerable<DrawOp> ops)
    {
        foreach (var op in ops)
        {
            Paint(op);
        }
    }

    private void Paint(DrawOp op)
    {
        if (op.Opacity <= 0)
        {
            return;
        }

        Content.Save();
        Content.Concat(Affine.Of(op.Transform));
        if (op.Opacity < 1)
        {
            // A group, not translucent paint, so a stroke doesn't show the fill beneath it (as on screen).
            var form = Group(inner => inner.PaintContent(op));
            Content.State(Resources.State(_objects.Opacity(op.Opacity)));
            Content.Do(Resources.XObject(form));
        }
        else
        {
            PaintContent(op);
        }

        Content.Restore();
    }

    private void PaintContent(DrawOp op)
    {
        switch (op)
        {
            case GroupOp g:
                PaintGroup(g);
                break;
            case ShapeOp s:
                PaintShape(s.Outline, s.Fill, s.Stroke);
                break;
            case ImageOp i:
                PaintPicture(_sources.Asset(i.Asset), i.Width, i.Height, i.Fit, default, 1);
                break;
            case ArtOp a:
                PaintPicture(_sources.Art(a.Card), a.Width, a.Height, a.Fit, a.Offset, a.Scale);
                break;
            case TextOp t:
                if (_sources.Text(t) is { } laid)
                {
                    foreach (var piece in laid.Pieces)
                    {
                        PaintShape(new PathOutline(piece.Outline), new SolidPaint(piece.Colour), null);
                    }

                    foreach (var symbol in laid.Symbols)
                    {
                        PaintSymbol(symbol);
                    }
                }

                break;
            default:
                throw new NotSupportedException($"No way to print a {op.GetType().Name}.");
        }
    }

    /// <summary>Paints into a transparency group of its own, in the current space, and returns it.</summary>
    private PdfRef Group(Action<CardPainter> paint, string colourSpace = "")
    {
        var inverse = Content.Current.Invert() ?? Affine.Identity;
        var box = Transformed(_bounds, inverse);
        var inner = new CardPainter(_objects, _sources, box, _ink);
        paint(inner);
        var space = colourSpace.Length > 0 ? $" /CS {colourSpace}" : "";
        return _objects.File.AddStream(inner.Content.ToBytes(),
            $"/Type /XObject /Subtype /Form /BBox [{Num(box.X)} {Num(box.Y)} {Num(box.X + box.Width)} {Num(box.Y + box.Height)}] " +
            $"/Group << /S /Transparency{space} >> /Resources {inner.Resources.Dictionary()}");
    }

    private void PaintGroup(GroupOp group)
    {
        if (group.Clip is { } clip)
        {
            // The clip's own placement goes into its path, so the children keep the group's space.
            using var outline = Outlines.ToPath(clip.Outline);
            var m = Affine.Of(clip.Transform);
            outline.Transform(new SKMatrix((float)m.M11, (float)m.M21, (float)m.Dx, (float)m.M12, (float)m.M22, (float)m.Dy, 0, 0, 1));
            Content.Path(outline);
            Content.Clip(outline.FillType == SKPathFillType.EvenOdd);
        }

        Paint(group.Children);
    }

    private void PaintShape(Outline outline, Paint? fill, Stroke? stroke)
    {
        using var path = Outlines.ToPath(outline);
        var evenOdd = path.FillType == SKPathFillType.EvenOdd;
        if (fill is not null)
        {
            Painted(fill, isStroke: false, content =>
            {
                content.Path(path);
                content.Fill(evenOdd);
            });
        }

        if (stroke is { } s && s.Width > Length.Zero)
        {
            Content.Save();
            Painted(s.Paint, isStroke: true, content =>
            {
                content.Op($"{Num(s.Width.Points)} w");
                content.Op($"{s.Cap switch { LineCap.Round => 1, LineCap.Square => 2, _ => 0 }} J");
                content.Op($"{s.Join switch { LineJoin.Round => 1, LineJoin.Bevel => 2, _ => 0 }} j");
                content.Op("4 M"); // Skia's mitre limit, so corners print as they show
                if (!s.Dashes.IsEmpty)
                {
                    // An odd list repeats, in PDF as on screen.
                    content.Op($"[{string.Join(' ', s.Dashes.Select(d => Num(d.Points)))}] 0 d");
                }

                content.Path(path);
                content.Stroke();
            });
            Content.Restore();
        }
    }

    /// <summary>
    /// Sets <paramref name="paint"/> as the fill or stroke colour, then paints with it: <paramref name="draw"/> writes
    /// the outline and the painting operator into the stream it's given.
    /// </summary>
    private void Painted(Paint paint, bool isStroke, Action<PdfContent> draw)
    {
        if (_ink is { } ink)
        {
            paint = new SolidPaint(ink);
        }

        switch (paint)
        {
            case SolidPaint solid:
                var colour = _objects.Colours.Of(solid.Colour);
                if (_objects.Colours.IsPureBlack(colour))
                {
                    Content.Save();
                    Content.State(Resources.State(_objects.Overprint));
                    Content.Op(isStroke ? colour.StrokeOp : colour.FillOp);
                    draw(Content);
                    Content.Restore();
                }
                else
                {
                    Content.Op(isStroke ? colour.StrokeOp : colour.FillOp);
                    draw(Content);
                }

                break;
            case LinearGradient or RadialGradient:
                PaintGradient(paint, isStroke, draw);
                break;
            default:
                throw new NotSupportedException($"No print paint for {paint.GetType().Name}.");
        }
    }

    private void PaintGradient(Paint paint, bool isStroke, Action<PdfContent> draw)
    {
        var (radial, x0, y0, x1, y1, stops) = paint switch
        {
            LinearGradient l => (false, l.Start.X.Points, l.Start.Y.Points, l.End.X.Points, l.End.Y.Points, l.Stops),
            RadialGradient r => (true, r.Centre.X.Points, r.Centre.Y.Points, r.Radius.Points, 0.0, r.Stops),
            _ => throw new NotSupportedException(),
        };
        var colours = _objects.Colours.OfStops(stops.Select(s => s.Colour));
        var shading = _objects.Shading(radial, x0, y0, x1, y1, stops, colours);

        // A pattern's space is this stream's own, so it carries where the shape is now.
        var c = Content.Current;
        var pattern = _objects.File.Add(
            $"<< /Type /Pattern /PatternType 2 /Shading {shading} /Matrix [{Num(c.M11)} {Num(c.M12)} {Num(c.M21)} {Num(c.M22)} {Num(c.Dx)} {Num(c.Dy)}] >>");

        Content.Save();
        if (stops.Any(s => s.Opacity < 1))
        {
            // The stops' opacities as a soft mask: the same shape painted in greys, white where opaque.
            var opacities = _objects.OpacityShading(radial, x0, y0, x1, y1, stops);
            var mask = Group(inner =>
            {
                // The mask's space is this one (where the graphics state is set), so its pattern needs no matrix.
                var grey = _objects.File.Add($"<< /Type /Pattern /PatternType 2 /Shading {opacities} >>");
                inner.Content.Op($"/Pattern {(isStroke ? "CS" : "cs")} {inner.Resources.Pattern(grey)} {(isStroke ? "SCN" : "scn")}");
                draw(inner.Content);
            }, "/DeviceGray");
            var state = _objects.File.Add($"<< /Type /ExtGState /SMask << /Type /Mask /S /Luminosity /G {mask} >> >>");
            Content.State(Resources.State(state));
        }

        Content.Op($"/Pattern {(isStroke ? "CS" : "cs")} {Resources.Pattern(pattern)} {(isStroke ? "SCN" : "scn")}");
        draw(Content);
        Content.Restore();
    }

    private void PaintPicture(SourceImage? source, Length width, Length height, ImageFit fit, LengthPoint offset, double scale)
    {
        var (w, h) = (width.Points, height.Points);
        if (source is null)
        {
            // A grey box with a cross, as on screen: plainly not part of the design. Preflight names it (step 6).
            Content.Save();
            Content.Op(_objects.Colours.Of(new RgbColour(0xE4, 0xE4, 0xE7)).FillOp);
            Content.Rect(0, 0, w, h);
            Content.Fill(false);
            Content.Op($"{_objects.Colours.Of(new RgbColour(0x9A, 0x9A, 0xA2)).StrokeOp} 0.75 w");
            Content.Op($"0 0 m {Num(w)} {Num(h)} l {Num(w)} 0 m 0 {Num(h)} l");
            Content.Rect(0, 0, w, h);
            Content.Stroke();
            Content.Restore();
            return;
        }

        var image = source.Image;
        var placed = PicturePlacement.Place(image.Width, image.Height, source.PixelsPerInch, w, h, fit, offset, scale);
        var xobject = Resources.XObject(_objects.Image(image));
        Content.Save();
        Content.Rect(0, 0, w, h);
        Content.Clip(false);

        // The image's unit square, flipped: its first row is at the top.
        Content.Concat(new Affine(placed.Width, 0, 0, -placed.Height, placed.X, placed.Y + placed.Height));
        Content.Do(xobject);
        Content.Restore();
    }

    private void PaintSymbol(PlacedSymbol placed)
    {
        var symbol = placed.Symbol;
        Content.Save();
        Content.Concat(Affine.Translation(placed.X.Points, placed.Y.Points));
        if (symbol.Asset is { } asset)
        {
            if (symbol.Tint)
            {
                // The picture's transparency as an alpha mask, over a box of the text's colour.
                var mask = Group(inner => inner.PaintPicture(_sources.Asset(asset), placed.Width, placed.Height, ImageFit.Fill, default, 1));
                var state = _objects.File.Add($"<< /Type /ExtGState /SMask << /Type /Mask /S /Alpha /G {mask} >> >>");
                Content.State(Resources.State(state));
                Content.Op(_objects.Colours.Of(placed.Ink).FillOp);
                Content.Rect(0, 0, placed.Width.Points, placed.Height.Points);
                Content.Fill(false);
            }
            else
            {
                PaintPicture(_sources.Asset(asset), placed.Width, placed.Height, ImageFit.Fill, default, 1);
            }
        }
        else
        {
            Content.Concat(Affine.Scale(placed.Width.Points / symbol.Width.Points, placed.Height.Points / symbol.Height.Points));
            // A tinted drawing paints everything in the text's colour, keeping its shapes and their opacity.
            var outer = _ink;
            _ink = symbol.Tint ? placed.Ink : outer;
            Paint(symbol.Drawing);
            _ink = outer;
        }

        Content.Restore();
    }

    private static RectD Transformed(RectD r, Affine m)
    {
        PointD[] corners = [m.Apply(new(r.X, r.Y)), m.Apply(new(r.X + r.Width, r.Y)), m.Apply(new(r.X, r.Y + r.Height)), m.Apply(new(r.X + r.Width, r.Y + r.Height))];
        var (minX, minY) = (corners.Min(p => p.X), corners.Min(p => p.Y));
        return new RectD(minX, minY, corners.Max(p => p.X) - minX, corners.Max(p => p.Y) - minY);
    }
}
