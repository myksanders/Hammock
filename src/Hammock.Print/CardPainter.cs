using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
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
        if (op.IsLaidOnWhole)
        {
            // A group, not translucent paint, so a stroke doesn't show the fill beneath it (as on screen). Isolated: what
            // blends inside it blends with the rest of it, and only the whole with the card.
            var form = Group(inner => inner.PaintContent(op), isolated: true);
            Content.State(Resources.State(_objects.Laid(op.Opacity, op.Blend)));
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
            case EffectOp e:
                PaintEffect(e);
                break;
            case ShapeOp s:
                PaintShape(s.Outline, s.Fill, s.Stroke);
                break;
            case ImageOp i:
                PaintPicture(_sources.Asset(i.Asset), i.Width, i.Height, i.Fit, default, 1, i.Scaling);
                break;
            case ArtOp a:
                PaintPicture(_sources.Art(a.Card), a.Width, a.Height, a.Fit, a.Offset, a.Scale, a.Scaling);
                break;
            case TextOp t:
                if (_sources.Text(t) is { } laid)
                {
                    if (laid.Outlined(t.Stroke) is { } around)
                    {
                        PaintShape(around.Outline, null, around.Stroke);
                    }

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
    private PdfRef Group(Action<CardPainter> paint, string colourSpace = "", bool isolated = false)
    {
        var inverse = Content.Current.Invert() ?? Affine.Identity;
        var box = Transformed(_bounds, inverse);
        var inner = new CardPainter(_objects, _sources, box, _ink);
        paint(inner);
        var space = colourSpace.Length > 0 ? $" /CS {colourSpace}" : isolated ? _objects.Isolated : "";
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

    /// <summary>
    /// A layer through its look (decision D): what the look draws under and over the layer as pictures at the setup's
    /// resolution, and the layer itself in vectors between them when the look leaves it as it is.
    /// </summary>
    private void PaintEffect(EffectOp op)
    {
        var parts = EffectParts.Of(op.Effect);
        var geometry = new LookGeometry(op.Children, _sources);
        foreach (var under in parts.Under)
        {
            PaintSoft(under, op.Children, geometry);
        }

        if (parts is { Layer: true, Clip: { } cut })
        {
            using var path = geometry.Path(cut);
            Content.Save();
            Content.Path(path);
            Content.Clip(path.FillType == SKPathFillType.EvenOdd);
            PaintLayer(op);
            Content.Restore();
        }
        else if (parts.Layer)
        {
            PaintLayer(op);
        }

        foreach (var over in parts.Over)
        {
            PaintSoft(over, op.Children, geometry);
        }
    }

    private void PaintLayer(EffectOp op)
    {
        if (op.Children.Any(c => c.Blends))
        {
            Content.Do(Resources.XObject(Group(inner => inner.Paint(op.Children), isolated: true)));
        }
        else
        {
            Paint(op.Children);
        }
    }

    // A filled shape stays a vector: its outline in the colour's own ink, as a shape layer prints (decision D).
    private void PaintFilledShape(ShapeFillEffect fill, LookGeometry geometry)
    {
        using var path = geometry.Path(fill.Shape);
        if (path.IsEmpty || fill.Opacity <= 0)
        {
            return;
        }

        Content.Save();
        if (fill.Opacity < 1)
        {
            Content.State(Resources.State(_objects.Opacity(fill.Opacity)));
        }

        Painted(new SolidPaint(fill.Colour), isStroke: false, content =>
        {
            content.Path(path);
            content.Fill(path.FillType == SKPathFillType.EvenOdd);
        });
        Content.Restore();
    }

    // Copies of a shape, each in its own colour's ink. See-through, they are faded as one, so that where two overlap the later one covers
    // the earlier, as on screen.
    private void PaintCopies(FillCopiesEffect fill, LookGeometry geometry)
    {
        if (fill.Opacity <= 0)
        {
            return;
        }

        if (fill.Opacity < 1)
        {
            var whole = Group(inner => inner.PaintCopies(fill with { Opacity = 1 }, geometry), isolated: true);
            Content.Save();
            Content.State(Resources.State(_objects.Opacity(fill.Opacity)));
            Content.Do(Resources.XObject(whole));
            Content.Restore();
            return;
        }

        // The outline about the point it is held by, drawn once for all the places: the file has it once however many copies and cards there are.
        var places = geometry.Places(fill.Points).Places;
        using var one = geometry.Master(fill.Shape);
        one.Transform(SKMatrix.CreateTranslation((float)-geometry.Middle.X, (float)-geometry.Middle.Y));
        if (one.IsEmpty || places.Count == 0)
        {
            return;
        }

        var outline = new PdfContent();
        outline.Path(one);
        outline.Fill(one.FillType == SKPathFillType.EvenOdd);
        var form = Resources.XObject(_objects.Form(outline, one.TightBounds));
        Colour? last = null;
        for (var i = 0; i < places.Count; i++)
        {
            if (places[i].Size <= 0)
            {
                continue;
            }

            // Only a change of colour is written; pure black prints over what is there.
            var colour = _ink ?? fill.ColourOf(i, places.Count);
            var isNew = last is null || colour != last;
            if (isNew)
            {
                if (last is not null)
                {
                    Content.Restore();
                }

                Content.Save();
                var ink = _objects.Colours.Of(colour);
                if (_objects.Colours.IsPureBlack(ink))
                {
                    Content.State(Resources.State(_objects.Overprint));
                }

                Content.Op(ink.FillOp);
                last = colour;
            }

            Content.Save();
            Content.Concat(places[i].From(default));
            Content.Do(form);
            Content.Restore();
        }

        if (last is not null)
        {
            Content.Restore();
        }
    }

    // A soft part as a picture of just the area it can reach, cut to what shows. One filled with a single colour prints
    // in that exact ink through a grey mask of its coverage, as the shape's own colour would; anything else is drawn in
    // full and converted like any picture.
    private void PaintSoft(Effect effect, IReadOnlyList<DrawOp> layer, LookGeometry geometry)
    {
        switch (effect)
        {
            case ShapeFillEffect { Shape: CopiesShape copies } shape:
                PaintCopies(new FillCopiesEffect(copies.Shape, copies.Points, [new PlacedColour(0, shape.Colour)], LookColouring.InTurn, shape.Opacity, 0), geometry);
                return;
            case ShapeFillEffect shape:
                PaintFilledShape(shape, geometry);
                return;
            case FillCopiesEffect copies:
                PaintCopies(copies, geometry);
                return;
        }

        var current = Content.Current;
        var visible = Transformed(_bounds, current.Invert() ?? Affine.Identity);
        if (EffectPictures.Area(effect, layer, _sources) is not { } wanted || Intersect(wanted, visible) is not { } area)
        {
            return;
        }

        var scale = Math.Sqrt(Math.Abs((current.M11 * current.M22) - (current.M12 * current.M21)));
        var pixelsPerPoint = EffectPictures.PrintPixelsPerPoint(area, _objects.Resolution / 72.0 * (scale > 0 ? scale : 1));
        var unit = new Affine(area.Width, 0, 0, -area.Height, area.X, area.Y + area.Height); // an image's unit square, first row at the top
        if (effect is FillEffect fill)
        {
            var grey = _objects.Look((LookKey.Of(fill.Picture, layer, area, pixelsPerPoint, _sources), "coverage"), () =>
            {
                var (coverage, width, height) = EffectPictures.Coverage(fill.Picture, layer, area, pixelsPerPoint, _sources);
                return _objects.Gray(coverage, width, height);
            });
            var mask = Group(inner =>
            {
                inner.Content.Concat(unit);
                inner.Content.Do(inner.Resources.XObject(grey));
            }, "/DeviceGray");
            var state = _objects.File.Add($"<< /Type /ExtGState /SMask << /Type /Mask /S /Luminosity /G {mask} >> >>");
            Content.Save();
            Content.State(Resources.State(state));
            if (fill.Opacity < 1)
            {
                Content.State(Resources.State(_objects.Opacity(Math.Max(0, fill.Opacity))));
            }

            Painted(new SolidPaint(fill.Colour), isStroke: false, content =>
            {
                content.Rect(area.X, area.Y, area.Width, area.Height);
                content.Fill(false);
            });
            Content.Restore();
        }
        else
        {
            var xobject = Resources.XObject(_objects.Look(LookKey.Of(effect, layer, area, pixelsPerPoint, _sources), () =>
            {
                using var picture = EffectPictures.Render(effect, layer, area, pixelsPerPoint, _sources);
                return _objects.OneOffImage(picture);
            }));
            Content.Save();
            Content.Concat(unit);
            Content.Do(xobject);
            Content.Restore();
        }
    }

    private static RectD? Intersect(RectD a, RectD b)
    {
        var (x, y) = (Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        var (right, bottom) = (Math.Min(a.Right, b.Right), Math.Min(a.Bottom, b.Bottom));
        return right > x && bottom > y ? new RectD(x, y, right - x, bottom - y) : null;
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

    private void PaintPicture(SourceImage? source, Length width, Length height, ImageFit fit, LengthPoint offset, double scale, PictureScaling scaling = PictureScaling.Smooth)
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
        var xobject = Resources.XObject(scaling == PictureScaling.Pixels ? _objects.PixelArt(image, placed.Width) : _objects.Image(image));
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
