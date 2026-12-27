using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Evaluation;

/// <summary>Where layers are on the card: their boxes, their placement and what lies under a point. All in points.</summary>
public static class LayerGeometry
{
    /// <summary>
    /// The layer's box in its own space, before its transform: (0, 0, width, height) for boxes, the outline's
    /// extent for paths (curves by their control points), the union of the children for groups.
    /// </summary>
    public static RectD LocalBounds(Layer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        return layer switch
        {
            RectangleLayer r => new RectD(0, 0, r.Width.Points, r.Height.Points),
            EllipseLayer e => new RectD(0, 0, e.Width.Points, e.Height.Points),
            ImageLayer i => new RectD(0, 0, i.Width.Points, i.Height.Points),
            ArtFrameLayer a => new RectD(0, 0, a.Width.Points, a.Height.Points),
            TextLayer t => new RectD(0, 0, t.Width.Points, t.Height.Points),
            PathLayer p => RectD.Around(PathPoints(p.Outline)),
            GroupLayer g => GroupBounds(g),
            _ => default,
        };
    }

    /// <summary>The transform from a layer's own space to the card, through every group holding it.</summary>
    public static Affine ToCard(Template template, LayerId id)
    {
        ArgumentNullException.ThrowIfNull(template);
        var layer = template.FindLayer(id) ?? throw new KeyNotFoundException($"Layer {id} doesn't exist.");
        var transform = Affine.Of(layer.Transform);
        for (var parent = template.ParentOf(id); parent is not null; parent = template.ParentOf(parent.Id))
        {
            transform = transform.Then(Affine.Of(parent.Transform));
        }

        return transform;
    }

    /// <summary>The transform from a layer's parent space (the card, or its group's space) to the card.</summary>
    public static Affine ParentToCard(Template template, LayerId id)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template.ParentOf(id) is { } parent ? ToCard(template, parent.Id) : Affine.Identity;
    }

    /// <summary>The four corners of a layer's box on the card, clockwise from its own top-left.</summary>
    public static PointD[] Corners(Template template, LayerId id)
    {
        var layer = template.FindLayer(id) ?? throw new KeyNotFoundException($"Layer {id} doesn't exist.");
        var box = LocalBounds(layer);
        var toCard = ToCard(template, id);
        return
        [
            toCard.Apply(new PointD(box.X, box.Y)), toCard.Apply(new PointD(box.Right, box.Y)),
            toCard.Apply(new PointD(box.Right, box.Bottom)), toCard.Apply(new PointD(box.X, box.Bottom)),
        ];
    }

    /// <summary>The upright rectangle around a layer on the card.</summary>
    public static RectD CardBounds(Template template, LayerId id) => RectD.Around(Corners(template, id));

    /// <summary>
    /// The layer drawn topmost at <paramref name="point"/> on the card among those a click can pick
    /// (<see cref="Pickable"/>): what a click with the selection tool picks. A layer counts as hit anywhere inside its box.
    /// <paramref name="within"/> is the group or layer being worked inside (isolation mode), if any.
    /// </summary>
    public static LayerId? HitTest(Template template, PointD point, LayerId? within = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        return Pickable(template, within).Reverse().FirstOrDefault(l => Hits(template, l, point))?.Id;
    }

    /// <summary>
    /// The layers a click or drag with the selection tool can pick, bottom of the drawing first: layers at the top
    /// level, and the layers inside folders, which only organise the layers panel (ADR 0027). Hidden and locked
    /// layers, and everything in a hidden or locked folder, are left out.
    /// </summary>
    public static IEnumerable<Layer> Pickable(Template template) => Pickable(template, within: null);

    /// <summary>
    /// The layers a click can pick inside <paramref name="within"/> (isolation mode): a group's layers, looking through
    /// folders, or the one layer itself; with null, as <see cref="Pickable(Template)"/>.
    /// </summary>
    public static IEnumerable<Layer> Pickable(Template template, LayerId? within)
    {
        ArgumentNullException.ThrowIfNull(template);
        return within is not { } id ? Pickable(template.Layers)
            : template.FindLayer(id) switch
            {
                GroupLayer g => Pickable(g.Layers),
                { } layer => Pickable([layer]),
                null => [],
            };

        static IEnumerable<Layer> Pickable(ValueList<Layer> layers) => layers
            .Where(l => l.Visible && !l.Locked)
            .SelectMany(l => l is GroupLayer { IsFolder: true } folder ? Pickable(folder.Layers) : [l]);
    }

    /// <summary>
    /// The innermost layer drawn topmost at <paramref name="point"/>, looking inside groups: what a click with the
    /// direct selection tool picks. Hidden and locked layers, and everything in hidden or locked groups, are skipped.
    /// </summary>
    public static LayerId? HitTestDeep(Template template, PointD point, LayerId? within = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        return within is not { } id ? Deep(template, template.Layers, point)
            : template.FindLayer(id) switch
            {
                GroupLayer g => Deep(template, g.Layers, point),
                { } layer => Deep(template, [layer], point),
                null => null,
            };
    }

    private static LayerId? Deep(Template template, ValueList<Layer> layers, PointD point)
    {
        for (var i = layers.Count - 1; i >= 0; i--)
        {
            var layer = layers[i];
            if (!layer.Visible || layer.Locked)
            {
                continue;
            }

            if (layer is GroupLayer g)
            {
                if (Deep(template, g.Layers, point) is { } inner)
                {
                    return inner;
                }
            }
            else if (Hits(template, layer, point))
            {
                return layer.Id;
            }
        }

        return null;
    }

    /// <summary>The layers a drag can pick (<see cref="Pickable"/>) whose boxes touch <paramref name="area"/> on the card.</summary>
    public static IReadOnlyList<LayerId> InArea(Template template, RectD area, LayerId? within = null)
    {
        ArgumentNullException.ThrowIfNull(template);
        return [.. Pickable(template, within).Where(l => CardBounds(template, l.Id).Intersects(area)).Select(l => l.Id)];
    }

    private static bool Hits(Template template, Layer layer, PointD point)
    {
        if (layer is GroupLayer g)
        {
            return g.Layers.Any(child => child.Visible && Hits(template, child, point));
        }

        return ToCard(template, layer.Id).Invert() is { } fromCard && LocalBounds(layer).Contains(fromCard.Apply(point));
    }

    private static RectD GroupBounds(GroupLayer group)
    {
        RectD? total = null;
        foreach (var child in group.Layers)
        {
            var box = LocalBounds(child);
            var place = Affine.Of(child.Transform);
            var corners = new[]
            {
                place.Apply(new PointD(box.X, box.Y)), place.Apply(new PointD(box.Right, box.Y)),
                place.Apply(new PointD(box.Right, box.Bottom)), place.Apply(new PointD(box.X, box.Bottom)),
            };
            var bounds = RectD.Around(corners);
            total = total is { } t ? t.Union(bounds) : bounds;
        }

        return total ?? default;
    }

    /// <summary>The box drawing steps fill in their parent's space, without laying out text: a frame's text counts as the frame.</summary>
    internal static RectD Bounds(IEnumerable<DrawOp> ops)
    {
        RectD? all = null;
        foreach (var op in ops)
        {
            var own = op switch
            {
                ShapeOp { Outline: RectangleOutline r } => new RectD(0, 0, r.Width.Points, r.Height.Points),
                ShapeOp { Outline: EllipseOutline e } => new RectD(0, 0, e.Width.Points, e.Height.Points),
                ShapeOp { Outline: PathOutline p } => RectD.Around(PathPoints(p.Path)),
                ImageOp i => new RectD(0, 0, i.Width.Points, i.Height.Points),
                ArtOp a => new RectD(0, 0, a.Width.Points, a.Height.Points),
                TextOp t => new RectD(0, 0, t.Width.Points, t.Height.Points),
                GroupOp { Clip: { } clip } => Bounds([clip]),
                GroupOp g => Bounds(g.Children),
                EffectOp e => Bounds(e.Children),
                _ => default,
            };
            var m = Affine.Of(op.Transform);
            var placed = RectD.Around([m.Apply(new(own.X, own.Y)), m.Apply(new(own.Right, own.Y)), m.Apply(new(own.X, own.Bottom)), m.Apply(new(own.Right, own.Bottom))]);
            all = all?.Union(placed) ?? placed;
        }

        return all ?? default;
    }

    private static IEnumerable<PointD> PathPoints(PathGeometry path)
    {
        static PointD P(LengthPoint p) => new(p.X.Points, p.Y.Points);
        foreach (var figure in path.Figures)
        {
            yield return P(figure.Start);
            foreach (var segment in figure.Segments)
            {
                if (segment is CubicSegment c)
                {
                    yield return P(c.Control1);
                    yield return P(c.Control2);
                }

                yield return P(segment.To);
            }
        }
    }
}
