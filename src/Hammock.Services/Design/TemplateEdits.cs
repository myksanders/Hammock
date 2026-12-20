using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Services.Design;

/// <summary>Which side or centre to line layers up on.</summary>
public enum AlignTo
{
    Left,
    Centre,
    Right,
    Top,
    Middle,
    Bottom,
}

/// <summary>
/// What the canvas does to layers, as pure functions from one template to another: move, resize, rotate,
/// align, distribute, arrange, group. Distances are in points on the card. Dragging applies one of these to
/// the template as it was when the drag began, so a drag never accumulates rounding.
/// </summary>
public static class TemplateEdits
{
    /// <summary>The smallest size a resize leaves: a hair, so a box never collapses to nothing.</summary>
    public const double MinimumSize = 0.5;

    /// <summary>Moves layers by (<paramref name="dx"/>, <paramref name="dy"/>) on the card.</summary>
    public static Template Move(Template template, IEnumerable<LayerId> ids, double dx, double dy)
    {
        ArgumentNullException.ThrowIfNull(template);
        var result = template;
        foreach (var id in Outermost(template, ids))
        {
            var step = VectorToParent(template, id, new PointD(dx, dy));
            result = result.UpdateLayer(id, l => l with
            {
                Transform = l.Transform with { X = l.Transform.X + Pt(step.X), Y = l.Transform.Y + Pt(step.Y) },
            });
        }

        return result;
    }

    /// <summary>
    /// Gives a layer a new box, expressed in the layer's own space before the change (so a handle drag on a
    /// turned layer stays aligned with it). Boxes change their width and height; paths and groups change scale.
    /// </summary>
    public static Template Resize(Template template, LayerId id, RectD newBox)
    {
        ArgumentNullException.ThrowIfNull(template);
        var layer = template.FindLayer(id) ?? throw new KeyNotFoundException($"Layer {id} doesn't exist.");
        var old = LayerGeometry.LocalBounds(layer);
        var (w, h) = (Math.Max(newBox.Width, MinimumSize), Math.Max(newBox.Height, MinimumSize));
        var (sx, sy) = (old.Width > 0 ? w / old.Width : 1, old.Height > 0 ? h / old.Height : 1);
        var place = Affine.Of(layer.Transform);

        // The point that was at the old origin of the box's space now sits where the new box starts.
        var origin = place.Apply(new PointD(newBox.X - (sx * old.X), newBox.Y - (sy * old.Y)));
        var moved = layer.Transform with { X = Pt(origin.X), Y = Pt(origin.Y) };
        Layer resized = layer switch
        {
            RectangleLayer r => r with { Transform = moved, Width = Pt(w), Height = Pt(h) },
            EllipseLayer e => e with { Transform = moved, Width = Pt(w), Height = Pt(h) },
            ImageLayer i => i with { Transform = moved, Width = Pt(w), Height = Pt(h) },
            ArtFrameLayer a => a with { Transform = moved, Width = Pt(w), Height = Pt(h) },
            TextLayer t => t with { Transform = moved, Width = Pt(w), Height = Pt(h) },
            _ => layer with { Transform = moved with { ScaleX = layer.Transform.ScaleX * sx, ScaleY = layer.Transform.ScaleY * sy } },
        };
        return template.UpdateLayer(id, _ => resized);
    }

    /// <summary>Turns layers by <paramref name="degrees"/> (clockwise) around <paramref name="pivot"/> on the card.</summary>
    public static Template Rotate(Template template, IEnumerable<LayerId> ids, double degrees, PointD pivot)
    {
        ArgumentNullException.ThrowIfNull(template);
        var turn = Affine.Rotation(degrees);
        var result = template;
        foreach (var id in Outermost(template, ids))
        {
            var toParent = LayerGeometry.ParentToCard(template, id).Invert() ?? Affine.Identity;
            var centre = toParent.Apply(pivot);
            result = result.UpdateLayer(id, l =>
            {
                var origin = new PointD(l.Transform.X.Points, l.Transform.Y.Points);
                var turned = turn.Apply(origin - centre) + centre;
                return l with
                {
                    Transform = l.Transform with { X = Pt(turned.X), Y = Pt(turned.Y), Rotation = Normalize(l.Transform.Rotation + degrees) },
                };
            });
        }

        return result;
    }

    /// <summary>
    /// Lines layers up on one side or centre of their joint bounds; a single layer lines up with the card's
    /// trim (<paramref name="card"/>).
    /// </summary>
    public static Template Align(Template template, IReadOnlyCollection<LayerId> ids, AlignTo edge, RectD card)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(ids);
        var boxes = Outermost(template, ids).ToDictionary(id => id, id => LayerGeometry.CardBounds(template, id));
        if (boxes.Count == 0)
        {
            return template;
        }

        var target = boxes.Count == 1 ? card : boxes.Values.Aggregate((a, b) => a.Union(b));
        var result = template;
        foreach (var (id, box) in boxes)
        {
            var (dx, dy) = edge switch
            {
                AlignTo.Left => (target.X - box.X, 0.0),
                AlignTo.Centre => (target.Centre.X - box.Centre.X, 0.0),
                AlignTo.Right => (target.Right - box.Right, 0.0),
                AlignTo.Top => (0.0, target.Y - box.Y),
                AlignTo.Middle => (0.0, target.Centre.Y - box.Centre.Y),
                _ => (0.0, target.Bottom - box.Bottom),
            };
            result = Move(result, [id], dx, dy);
        }

        return result;
    }

    /// <summary>Spaces three or more layers so the gaps between them are equal, keeping the outermost two in place.</summary>
    public static Template Distribute(Template template, IReadOnlyCollection<LayerId> ids, bool horizontally)
    {
        ArgumentNullException.ThrowIfNull(template);
        var boxes = Outermost(template, ids)
            .Select(id => (Id: id, Box: LayerGeometry.CardBounds(template, id)))
            .OrderBy(b => horizontally ? b.Box.X : b.Box.Y)
            .ToList();
        if (boxes.Count < 3)
        {
            return template;
        }

        double Start(RectD r) => horizontally ? r.X : r.Y;
        double Size(RectD r) => horizontally ? r.Width : r.Height;
        var first = boxes[0].Box;
        var last = boxes[^1].Box;
        var gap = (Start(last) + Size(last) - Start(first) - boxes.Sum(b => Size(b.Box))) / (boxes.Count - 1);
        var result = template;
        var position = Start(first) + Size(first) + gap;
        foreach (var (id, box) in boxes.Skip(1).SkipLast(1))
        {
            var shift = position - Start(box);
            result = Move(result, [id], horizontally ? shift : 0, horizontally ? 0 : shift);
            position += Size(box) + gap;
        }

        return result;
    }

    /// <summary>Moves layers one step up or down among their siblings, or to the very top or bottom.</summary>
    public static Template Arrange(Template template, IEnumerable<LayerId> ids, int steps)
    {
        ArgumentNullException.ThrowIfNull(template);
        var chosen = ids.ToHashSet();
        var result = template;
        // Move the ones nearest the destination first, so neighbours in the selection keep their order.
        var ordered = Outermost(template, chosen).Select(id => (Id: id, Index: SiblingIndex(template, id))).ToList();
        ordered = steps > 0 ? [.. ordered.OrderByDescending(o => o.Index)] : [.. ordered.OrderBy(o => o.Index)];
        foreach (var (id, _) in ordered)
        {
            var parent = result.ParentOf(id);
            var siblings = parent?.Layers ?? result.Layers;
            var index = siblings.FindIndex(l => l.Id == id);
            var target = Math.Clamp(index + steps, 0, siblings.Count - 1);
            while (target != index && chosen.Contains(siblings[target].Id))
            {
                target -= Math.Sign(steps);
            }

            if (target != index)
            {
                result = result.MoveLayer(id, parent?.Id, target);
            }
        }

        return result;
    }

    /// <summary>
    /// Puts layers that share a parent into a new group, where the topmost of them was. They keep their
    /// places on the card. Returns the group's ID.
    /// </summary>
    public static (Template Template, LayerId Group) Group(Template template, IReadOnlyCollection<LayerId> ids, string name)
    {
        ArgumentNullException.ThrowIfNull(template);
        var members = Outermost(template, ids).ToList();
        if (members.Count == 0)
        {
            throw new ArgumentException("Nothing to group.", nameof(ids));
        }

        var parent = template.ParentOf(members[0])?.Id;
        if (members.Any(id => template.ParentOf(id)?.Id != parent))
        {
            throw new InvalidOperationException("Only layers side by side in the same group can be grouped together.");
        }

        var siblings = parent is { } p ? ((GroupLayer)template.FindLayer(p)!).Layers : template.Layers;
        var inOrder = siblings.Where(l => members.Contains(l.Id)).ToList();
        var top = siblings.FindIndex(l => l.Id == inOrder[^1].Id) - (inOrder.Count - 1);
        var without = inOrder.Aggregate(template, (t, l) => t.RemoveLayer(l.Id) with { Rules = t.Rules });
        var group = GroupLayer.Create(name, [.. inOrder]);
        return (without.AddLayer(group, parent, top), group.Id);
    }

    /// <summary>
    /// Replaces a group with its layers, which keep their places on the card. A group that is turned and
    /// stretched unevenly can't be undone this way (its layers would need a skew), so it is refused.
    /// </summary>
    public static Template Ungroup(Template template, LayerId id)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (template.FindLayer(id) is not GroupLayer group)
        {
            throw new InvalidOperationException("Only a group can be ungrouped.");
        }

        var parent = template.ParentOf(id)?.Id;
        var siblings = parent is { } p ? ((GroupLayer)template.FindLayer(p)!).Layers : template.Layers;
        var index = siblings.FindIndex(l => l.Id == id);
        var outer = Affine.Of(group.Transform);
        var children = group.Layers.Select(child => child with
        {
            Opacity = child.Opacity * group.Opacity,
            Transform = Decompose(Affine.Of(child.Transform).Then(outer))
                ?? throw new InvalidOperationException("This group is turned and stretched unevenly, so its layers can't keep their shapes outside it."),
        }).ToList();
        // Rule changes to the group itself go with it; changes to its layers stay.
        var rules = template.Rules.Select(r => r with { Changes = [.. r.Changes.Where(c => c.Layer != id)] });
        var result = template.RemoveLayer(id) with { Rules = [.. rules] };
        for (var i = 0; i < children.Count; i++)
        {
            result = result.AddLayer(children[i], parent, index + i);
        }

        return result;
    }

    /// <summary>The transform that moves, turns and scales like <paramref name="m"/>, or null if it also skews.</summary>
    public static Transform? Decompose(Affine m)
    {
        var sx = Math.Sqrt((m.M11 * m.M11) + (m.M12 * m.M12));
        if (sx < 1e-12)
        {
            return null;
        }

        var rotation = Math.Atan2(m.M12, m.M11) * 180 / Math.PI;
        // Undo the rotation; what remains must be a pure scale.
        var undo = Affine.Rotation(-rotation);
        var rest = new Affine(m.M11, m.M12, m.M21, m.M22, 0, 0).Then(undo);
        if (Math.Abs(rest.M12) > 1e-9 || Math.Abs(rest.M21) > 1e-9)
        {
            return null;
        }

        return new Transform(Pt(m.Dx), Pt(m.Dy), Normalize(rotation), rest.M11, rest.M22);
    }

    // The selected layers, minus any inside another selected layer (moving a group moves its contents).
    private static IEnumerable<LayerId> Outermost(Template template, IEnumerable<LayerId> ids)
    {
        var chosen = ids.Where(id => template.FindLayer(id) is not null).ToHashSet();
        return chosen.Where(id => !Ancestors(template, id).Any(chosen.Contains));
    }

    private static IEnumerable<LayerId> Ancestors(Template template, LayerId id)
    {
        for (var parent = template.ParentOf(id); parent is not null; parent = template.ParentOf(parent.Id))
        {
            yield return parent.Id;
        }
    }

    private static int SiblingIndex(Template template, LayerId id) =>
        (template.ParentOf(id)?.Layers ?? template.Layers).FindIndex(l => l.Id == id);

    private static PointD VectorToParent(Template template, LayerId id, PointD vector)
    {
        var toParent = LayerGeometry.ParentToCard(template, id).Invert() ?? Affine.Identity;
        return toParent.Apply(vector) - toParent.Apply(default);
    }

    private static double Normalize(double degrees)
    {
        var d = degrees % 360;
        d = d > 180 ? d - 360 : d <= -180 ? d + 360 : d;
        return Math.Abs(d) < 1e-9 ? 0 : d;
    }

    private static Length Pt(double points) => Length.From(points, LengthUnit.Point);
}
