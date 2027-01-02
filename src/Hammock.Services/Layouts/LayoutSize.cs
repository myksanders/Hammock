using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.Services.Layouts;

/// <summary>
/// Fits a template to a card of another size: everything is scaled evenly, to the largest size that fits, and centred; then
/// what ran to an edge of the card (backgrounds, full-bleed art, bands) is stretched to the new edge and its bleed.
/// </summary>
internal static class LayoutSize
{
    /// <summary>The card size a layout is made for in a set: the set's, on its side when only one of them is.</summary>
    public static PhysicalSize For(PhysicalSize layout, PhysicalSize cards) =>
        layout.IsPortrait == cards.IsPortrait || cards.Width == cards.Height ? cards : cards.Rotated;

    /// <summary>A layout at another size. Text that gets another size is no longer linked to its paragraph style.</summary>
    public static Template Fit(Template template, PhysicalSize size) => template.Size == size
        ? template
        : Fit(template, size, EvenScale(template.Size, size), Length.Max(template.Bleed, Template.BleedFor(size)))
            .MapParagraphs(p => p.Linked is null ? p : p with { Linked = null });

    /// <summary>
    /// The template at <paramref name="size"/>, its layers <paramref name="scale"/> times as large (1 keeps them as they are) and
    /// centred, and what ran to an edge stretched to the new one. Text stays linked to its paragraph styles, whose look it may
    /// no longer have: see <see cref="Scale(TextStyle, double)"/>.
    /// </summary>
    public static Template Fit(Template template, PhysicalSize size, double scale, Length bleed)
    {
        var (width, height) = (size.Width.Points, size.Height.Points);
        var (oldWidth, oldHeight) = (template.Size.Width.Points, template.Size.Height.Points);
        var (dx, dy) = ((width - (oldWidth * scale)) / 2, (height - (oldHeight * scale)) / 2);
        var scaled = scale == 1
            ? template
            : template with
            {
                Layers = [.. template.Layers.Select(l => Scale(l, scale))],
                Rules = [.. template.Rules.Select(r => r with { Changes = [.. r.Changes.Select(c => Scale(c, scale))] })],
                Looks = [.. template.Looks.Select(l => l with { Graph = l.Graph.MapSettings(v => v is LengthSetting s ? new LengthSetting(By(s.Length, scale)) : v) })],
            };
        var result = scaled with
        {
            Size = size,
            Bleed = bleed,
            Layers = [.. scaled.Layers.Select(l => l with { Transform = Shift(l.Transform, dx, dy) })],
            Guides = [.. template.Guides.Select(g => g with { At = Pt((g.At.Points * scale) + (g.Axis == GuideAxis.Vertical ? dx : dy)) })],
        };

        foreach (var layer in template.Layers)
        {
            result = Stretch(result, template, layer, new Edges(true, true, true, true));
        }

        return result;
    }

    /// <summary>The largest scale at which the whole of one size fits in the other.</summary>
    public static double EvenScale(PhysicalSize from, PhysicalSize to) =>
        Math.Min(to.Width.Points / from.Width.Points, to.Height.Points / from.Height.Points);

    /// <summary>
    /// The largest scale at which what is on a card fits another size. Room to spare above and below, or at the sides, is
    /// given up first: a design that grew taller than it needed gets its own size back.
    /// </summary>
    public static double ScaleToFit(Template template, PhysicalSize size)
    {
        var (width, height) = (template.Size.Width.Points, template.Size.Height.Points);
        var boxes = Shown(template, template.Layers, new RectD(0, 0, width, height)).ToList();
        var (x, y) = (Gap(boxes.Select(b => (b.X, b.Right)), width), Gap(boxes.Select(b => (b.Y, b.Bottom)), height));
        if (x is not { } sides || y is not { } ends || Math.Abs(sides - ends) < Touching)
        {
            return EvenScale(template.Size, size);
        }

        // As near to the roomy edges as it is to the others. A little nearer, as long as it all stays on the card, when it then
        // fills the card the other way: a badge over the top of a frame shouldn't shrink everything.
        var (across, down) = (size.Width.Points / width, size.Height.Points / height);
        var (room, tight, full) = ends > sides ? (ends, sides, across) : (sides, ends, down);
        double Scale(double least) => ends > sides
            ? Math.Min(across, size.Height.Points / (height - (2 * (room - least))))
            : Math.Min(down, size.Width.Points / (width - (2 * (room - least))));
        var scale = Scale(tight);
        return scale > full * 0.93 && Scale(0) >= full ? full : scale;
    }

    // Where each layer shows on the card: inside the card, and inside the clipping masks it is in.
    private static IEnumerable<RectD> Shown(Template template, IEnumerable<Layer> layers, RectD within)
    {
        foreach (var layer in layers.Where(l => l.Visible))
        {
            if (layer is GroupLayer group)
            {
                var inside = group.Clips && group.Layers.Count > 0 ? Overlap(within, LayerGeometry.CardBounds(template, group.Layers[0].Id)) : within;
                foreach (var box in Shown(template, group.Layers, inside))
                {
                    yield return box;
                }
            }
            else if (Overlap(within, LayerGeometry.CardBounds(template, layer.Id)) is { Width: > 0, Height: > 0 } box)
            {
                yield return box;
            }
        }
    }

    private static RectD Overlap(RectD a, RectD b)
    {
        var (x, y) = (Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));
        return new RectD(x, y, Math.Max(0, Math.Min(a.Right, b.Right) - x), Math.Max(0, Math.Min(a.Bottom, b.Bottom) - y));
    }

    // The least room between what is on the card and one pair of its edges, 0 and length. What reaches both edges is a
    // background, which can be stretched; what reaches one of them is stretched to it, so there its inner side counts, as
    // nothing may be left of it otherwise. Null when there are only backgrounds.
    private static double? Gap(IEnumerable<(double From, double To)> spans, double length)
    {
        var gaps = spans.Select(s => (AtStart: s.From <= Touching, AtEnd: s.To >= length - Touching, s.From, s.To))
            .Where(s => !(s.AtStart && s.AtEnd))
            .Select(s => s.AtStart ? Math.Min(s.To, length - s.To) : s.AtEnd ? Math.Min(length - s.From, s.From) : Math.Min(s.From, length - s.To))
            .ToList();
        return gaps.Count == 0 ? null : gaps.Min();
    }

    // --- Stretching to the edges ---

    private readonly record struct Edges(bool Left, bool Top, bool Right, bool Bottom)
    {
        public bool Any => Left || Top || Right || Bottom;

        public Edges And(Edges other) => new(Left && other.Left, Top && other.Top, Right && other.Right, Bottom && other.Bottom);
    }

    private static Template Stretch(Template result, Template before, Layer layer, Edges within)
    {
        if (layer is GroupLayer group)
        {
            // Inside a clipping mask nothing shows past the mask, so only what the mask itself reaches counts.
            var inside = group.Clips ? within.And(Reached(before, group.Layers[0])) : within;
            return group.Layers.Aggregate(result, (r, l) => Stretch(r, before, l, inside));
        }

        var edges = within.And(Reached(before, layer));
        if (layer is TextLayer || !edges.Any || LayerGeometry.ToCard(result, layer.Id) is not { M12: 0, M21: 0 } place || place.Invert() is not { } back)
        {
            return result;
        }

        // How far it ran past the trim before is how far it runs past the new one: bleed is a real distance, not a proportion.
        var was = LayerGeometry.CardBounds(before, layer.Id);
        var now = LayerGeometry.CardBounds(result, layer.Id);
        var (cardWidth, cardHeight) = (result.Size.Width.Points, result.Size.Height.Points);
        var bleed = before.Bleed.Points;
        var box = RectD.FromCorners(
            edges.Left ? -End(-was.X, -now.X, now.Right) : now.X,
            edges.Top ? -End(-was.Y, -now.Y, now.Bottom) : now.Y,
            edges.Right ? cardWidth + End(was.Right - before.Size.Width.Points, now.Right - cardWidth, cardWidth - now.X) : now.Right,
            edges.Bottom ? cardHeight + End(was.Bottom - before.Size.Height.Points, now.Bottom - cardHeight, cardHeight - now.Y) : now.Bottom);
        var own = RectD.Around([back.Apply(new PointD(box.X, box.Y)), back.Apply(new PointD(box.Right, box.Bottom))]);
        var old = LayerGeometry.LocalBounds(result.FindLayer(layer.Id)!);
        var (sx, sy) = (old.Width > 0 ? own.Width / old.Width : 1, old.Height > 0 ? own.Height / old.Height : 1);
        return TemplateEdits.Resize(result, layer.Id, own).UpdateLayer(layer.Id, l => l is ShapeLayer s
            ? s with { Fill = Scale(s.Fill, sx, sy), Stroke = s.Stroke is { } stroke ? stroke with { Paint = Scale(stroke.Paint, sx, sy)! } : null }
            : l);

        // How far past the trim it ends, from how far past it ended before, how far it does now it is scaled, and how far in from there
        // its other side is. What ended at the trim or the bleed ends at the new one, whether that is longer or shorter. What hung over
        // further was placed so, and is only made longer; and nothing is made so short that it is gone.
        double End(double past, double scaled, double inner)
        {
            var filled = Math.Abs(past - bleed) <= Touching;
            var wanted = filled ? result.Bleed.Points : past > bleed ? Math.Max(past, result.Bleed.Points) : past;
            var exact = filled || Math.Abs(past) <= Touching;
            return exact && wanted + inner > 1 ? wanted : Math.Max(scaled, wanted);
        }
    }

    // How near an edge, in points, counts as on it.
    private const double Touching = 0.05;

    // The card's edges a layer touches or runs past.
    private static Edges Reached(Template template, Layer layer)
    {
        var box = LayerGeometry.CardBounds(template, layer.Id);
        return new Edges(
            box.X <= Touching, box.Y <= Touching, box.Right >= template.Size.Width.Points - Touching, box.Bottom >= template.Size.Height.Points - Touching);
    }

    // --- Scaling ---

    private static Layer Scale(Layer layer, double by)
    {
        var scaled = layer switch
        {
            GroupLayer g => g with { Layers = [.. g.Layers.Select(l => Scale(l, by))] },
            RectangleLayer r => r with { Width = By(r.Width, by), Height = By(r.Height, by), CornerRadius = By(r.CornerRadius, by) },
            EllipseLayer e => e with { Width = By(e.Width, by), Height = By(e.Height, by) },
            PathLayer p => PathEdits.Scale(p, by, by),
            ImageLayer i => i with { Width = By(i.Width, by), Height = By(i.Height, by) },
            ArtFrameLayer a => a with { Width = By(a.Width, by), Height = By(a.Height, by), Offset = By(a.Offset, by, by), Scale = a.Scale * by },
            TextLayer t => t with
            {
                Width = By(t.Width, by),
                Height = By(t.Height, by),
                Stroke = Scale(t.Stroke, by),
                Paragraphs = [.. t.Paragraphs.Select(p => p with { Style = Scale(p.Style, by) })],
            },
            _ => layer,
        };
        if (scaled is ShapeLayer shape)
        {
            scaled = shape with { Fill = Scale(shape.Fill, by, by), Stroke = Scale(shape.Stroke, by) };
        }

        return scaled with { Transform = scaled.Transform with { X = By(scaled.Transform.X, by), Y = By(scaled.Transform.Y, by) } };
    }

    /// <summary>A text style at another size. Type keeps to tenths of a point, as a person would set it.</summary>
    public static TextStyle Scale(TextStyle style, double by) => style with
    {
        Size = Pt(Math.Max(0.1, Math.Round(style.Size.Points * by, 1))),
        SpaceBefore = By(style.SpaceBefore, by),
        SpaceAfter = By(style.SpaceAfter, by),
        SpaceBetween = By(style.SpaceBetween, by),
        BulletIndent = style.BulletIndent is { } indent ? By(indent, by) : null,
        Divider = style.Divider is { } d ? d with { Thickness = By(d.Thickness, by), Inset = By(d.Inset, by) } : null,
    };

    private static LayerChange Scale(LayerChange change, double by) => change switch
    {
        SetFill f => f with { Fill = Scale(f.Fill, by, by) },
        SetStrokePaint s => s with { Paint = Scale(s.Paint, by, by)! },
        _ => change,
    };

    private static Stroke? Scale(Stroke? stroke, double by) => stroke is null
        ? null
        : stroke with { Paint = Scale(stroke.Paint, by, by)!, Width = By(stroke.Width, by), Dashes = [.. stroke.Dashes.Select(d => By(d, by))] };

    private static Paint? Scale(Paint? paint, double x, double y) => paint switch
    {
        LinearGradient l => l with { Start = By(l.Start, x, y), End = By(l.End, x, y) },
        RadialGradient r => r with { Centre = By(r.Centre, x, y), Radius = By(r.Radius, Math.Max(x, y)) },
        _ => paint,
    };

    private static Transform Shift(Transform t, double dx, double dy) => t with { X = Pt(t.X.Points + dx), Y = Pt(t.Y.Points + dy) };

    private static LengthPoint By(LengthPoint point, double x, double y) => new(By(point.X, x), By(point.Y, y));

    private static Length By(Length length, double by) => Length.From(length.Points * by, LengthUnit.Point);

    private static Length Pt(double points) => Length.From(points, LengthUnit.Point);
}
