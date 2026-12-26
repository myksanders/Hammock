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

    public static Template Fit(Template template, PhysicalSize size)
    {
        if (template.Size == size)
        {
            return template;
        }

        var (width, height) = (size.Width.Points, size.Height.Points);
        var (oldWidth, oldHeight) = (template.Size.Width.Points, template.Size.Height.Points);
        var scale = Math.Min(width / oldWidth, height / oldHeight);
        var (dx, dy) = ((width - (oldWidth * scale)) / 2, (height - (oldHeight * scale)) / 2);
        var result = template with
        {
            Size = size,
            Bleed = Length.Max(template.Bleed, Template.BleedFor(size)),
            Layers = [.. template.Layers.Select(l => Scale(l, scale)).Select(l => l with { Transform = Shift(l.Transform, dx, dy) })],
            Rules = [.. template.Rules.Select(r => r with { Changes = [.. r.Changes.Select(c => Scale(c, scale))] })],
            Looks = [.. template.Looks.Select(l => l with { Graph = l.Graph.MapSettings(v => v is LengthSetting s ? new LengthSetting(By(s.Length, scale)) : v) })],
            Guides = [.. template.Guides.Select(g => g with { At = Pt((g.At.Points * scale) + (g.Axis == GuideAxis.Vertical ? dx : dy)) })],
        };

        foreach (var layer in template.Layers)
        {
            result = Stretch(result, template, layer, new Edges(true, true, true, true));
        }

        return result;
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
        double Past(double was) => was >= before.Bleed.Points - Touching ? Math.Max(was, result.Bleed.Points) : was; // what filled the bleed fills the new one
        var box = RectD.FromCorners(
            edges.Left ? Math.Min(now.X, -Past(-was.X)) : now.X,
            edges.Top ? Math.Min(now.Y, -Past(-was.Y)) : now.Y,
            edges.Right ? Math.Max(now.Right, cardWidth + Past(was.Right - before.Size.Width.Points)) : now.Right,
            edges.Bottom ? Math.Max(now.Bottom, cardHeight + Past(was.Bottom - before.Size.Height.Points)) : now.Bottom);
        var own = RectD.Around([back.Apply(new PointD(box.X, box.Y)), back.Apply(new PointD(box.Right, box.Bottom))]);
        var old = LayerGeometry.LocalBounds(result.FindLayer(layer.Id)!);
        var (sx, sy) = (old.Width > 0 ? own.Width / old.Width : 1, old.Height > 0 ? own.Height / old.Height : 1);
        return TemplateEdits.Resize(result, layer.Id, own).UpdateLayer(layer.Id, l => l is ShapeLayer s
            ? s with { Fill = Scale(s.Fill, sx, sy), Stroke = s.Stroke is { } stroke ? stroke with { Paint = Scale(stroke.Paint, sx, sy)! } : null }
            : l);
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
                Paragraphs = [.. t.Paragraphs.Select(p => p with { Style = Scale(p.Style, by), Linked = null })],
            },
            _ => layer,
        };
        if (scaled is ShapeLayer shape)
        {
            scaled = shape with { Fill = Scale(shape.Fill, by, by), Stroke = Scale(shape.Stroke, by) };
        }

        return scaled with { Transform = scaled.Transform with { X = By(scaled.Transform.X, by), Y = By(scaled.Transform.Y, by) } };
    }

    // Type keeps to tenths of a point, as a person would set it.
    private static TextStyle Scale(TextStyle style, double by) => style with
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
