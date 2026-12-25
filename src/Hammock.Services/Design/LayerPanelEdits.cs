using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>Where a dragged layer lands in the layers panel, relative to the row it is dropped on.</summary>
public enum DropPlace
{
    /// <summary>Just above the row: drawn over it, beside it in the same group or folder.</summary>
    Above,

    /// <summary>Just below the row: drawn under it, beside it.</summary>
    Below,

    /// <summary>Inside the row, which is a group or folder, on top of what it holds.</summary>
    Into,
}

/// <summary>
/// What the layers panel does to a template (ADR 0027): moving layers by dragging, duplicating, and folders. Like
/// <see cref="TemplateEdits"/>, each is a pure function; the caller makes it one undoable edit.
/// </summary>
public static class LayerPanelEdits
{
    /// <summary>
    /// Moves layers to where they are dropped in the layers panel, keeping their order among themselves and their
    /// places on the card. A group can't go inside itself, and a clipping group keeps its mask at the bottom:
    /// a drop that would break either is refused with <see cref="InvalidOperationException"/>.
    /// </summary>
    public static Template Move(Template template, IReadOnlyCollection<LayerId> ids, LayerId target, DropPlace place)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(ids);
        if (template.FindLayer(target) is not { } onto)
        {
            throw new KeyNotFoundException($"Layer {target} doesn't exist.");
        }

        if (place == DropPlace.Into && onto is not GroupLayer)
        {
            throw new InvalidOperationException("Only a group or folder can take layers inside it.");
        }

        var chosen = ids.ToHashSet();
        if (chosen.Contains(target) || TemplateEdits.Ancestors(template, target).Any(chosen.Contains))
        {
            throw new InvalidOperationException("A group can't be moved into itself.");
        }

        if (chosen.Any(id => template.ParentOf(id) is { Clips: true } g && g.Layers[0].Id == id))
        {
            throw new InvalidOperationException("A clipping mask stays at the bottom of its group; release the mask to move it.");
        }

        // Bottom of the drawing first: the order the layers are put back in.
        var order = template.AllLayers().Select(l => l.Id).ToList();
        var members = TemplateEdits.Outermost(template, chosen).OrderBy(order.IndexOf).ToList();
        if (members.Count == 0)
        {
            return template;
        }

        var parent = place == DropPlace.Into ? target : template.ParentOf(target)?.Id;
        var parentToCard = parent is { } p ? LayerGeometry.ToCard(template, p) : Affine.Identity;
        var fromCard = parentToCard.Invert() ?? throw new InvalidOperationException("The group is squashed flat, so nothing can go inside it.");

        var result = template;
        var previous = (LayerId?)null;
        foreach (var id in members)
        {
            // A layer that changes group keeps its place on the card.
            var layer = result.FindLayer(id)!;
            if (result.ParentOf(id)?.Id != parent)
            {
                var transform = TemplateEdits.Decompose(LayerGeometry.ToCard(result, id).Then(fromCard))
                    ?? throw new InvalidOperationException("This layer would have to be skewed to keep its shape there.");
                result = result.UpdateLayer(id, l => l with { Transform = transform });
                layer = result.FindLayer(id)!;
            }

            var siblings = (parent is { } g ? ((GroupLayer)result.FindLayer(g)!).Layers : result.Layers).Where(l => l.Id != id).ToList();
            var index = (place, previous) switch
            {
                (_, { } before) => siblings.FindIndex(l => l.Id == before) + 1,
                (DropPlace.Into, null) => siblings.Count,
                (DropPlace.Above, null) => siblings.FindIndex(l => l.Id == target) + 1,
                _ => siblings.FindIndex(l => l.Id == target),
            };
            result = result.MoveLayer(layer.Id, parent, index);
            previous = id;
        }

        var masks = template.AllLayers().OfType<GroupLayer>().Where(g => g.Clips).ToDictionary(g => g.Id, g => g.Layers[0].Id);
        if (result.AllLayers().OfType<GroupLayer>().Any(g => g.Clips && g.Layers[0].Id != masks[g.Id]))
        {
            throw new InvalidOperationException("Nothing can go beneath a clipping mask in its group.");
        }

        return result;
    }

    /// <summary>
    /// Copies layers, each just above its original, with new IDs throughout. The copies take their originals'
    /// bindings, show conditions and variant rule changes, so they look the same on every card. Returns the copies'
    /// IDs, in the order the originals were given.
    /// </summary>
    public static (Template Template, IReadOnlyList<LayerId> Copies) Duplicate(Template template, IEnumerable<LayerId> ids, Func<string, string> copyName)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(copyName);
        var originals = TemplateEdits.Outermost(template, ids).ToList();
        var newIds = new Dictionary<LayerId, LayerId>();
        var result = template;
        var copies = new List<LayerId>();
        foreach (var id in originals)
        {
            var original = result.FindLayer(id)!;
            var copy = Renew(original, newIds) with { Name = copyName(original.Name) };
            var parent = result.ParentOf(id)?.Id;
            var siblings = parent is { } p ? ((GroupLayer)result.FindLayer(p)!).Layers : result.Layers;
            result = result.AddLayer(copy, parent, siblings.FindIndex(l => l.Id == id) + 1);
            copies.Add(copy.Id);
        }

        return (result with
        {
            Bindings = [.. result.Bindings, .. result.Bindings.Where(b => newIds.ContainsKey(b.Layer)).Select(b => b with { Layer = newIds[b.Layer] })],
            ShowConditions = [.. result.ShowConditions, .. result.ShowConditions.Where(c => newIds.ContainsKey(c.Layer)).Select(c => c with { Layer = newIds[c.Layer] })],
            Looks = [.. result.Looks, .. result.Looks.Where(l => newIds.ContainsKey(l.Layer)).Select(l => l with { Layer = newIds[l.Layer] })],
            Rules = [.. result.Rules.Select(r => r with
            {
                Changes = [.. r.Changes, .. r.Changes.Where(c => newIds.ContainsKey(c.Layer)).Select(c => c with { Layer = newIds[c.Layer] })],
            })],
        }, copies);
    }

    /// <summary>
    /// A copy of a whole template under a new ID and name, with new IDs for its layers: its looks, rules, bindings, show
    /// conditions and guides come too, and it shares the original's back.
    /// </summary>
    public static Template CopyOf(Template template, TemplateId id, string name)
    {
        ArgumentNullException.ThrowIfNull(template);
        var newIds = new Dictionary<LayerId, LayerId>();
        return template with
        {
            Id = id,
            Name = name,
            Layers = [.. template.Layers.Select(l => Renew(l, newIds))],
            Bindings = [.. template.Bindings.Select(b => b with { Layer = newIds[b.Layer] })],
            ShowConditions = [.. template.ShowConditions.Select(c => c with { Layer = newIds[c.Layer] })],
            Looks = [.. template.Looks.Select(l => l with { Layer = newIds[l.Layer] })],
            Rules = [.. template.Rules.Select(r => r with { Changes = [.. r.Changes.Select(c => c with { Layer = newIds[c.Layer] })] })],
        };
    }

    /// <summary>
    /// Puts layers that sit side by side into a new folder where the topmost of them was, or adds an empty folder on
    /// top when none are given. Returns the folder's ID.
    /// </summary>
    public static (Template Template, LayerId Folder) NewFolder(Template template, IReadOnlyCollection<LayerId> ids, string name)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(ids);
        if (ids.Count == 0)
        {
            var folder = GroupLayer.Folder(name);
            return (template.AddLayer(folder), folder.Id);
        }

        var (grouped, id) = TemplateEdits.Group(template, ids, name);
        return (grouped.UpdateLayer(id, l => ((GroupLayer)l) with { IsFolder = true }), id);
    }

    /// <summary>A copy of <paramref name="layer"/> with new IDs throughout, each recorded in <paramref name="newIds"/>.</summary>
    internal static Layer Renew(Layer layer, Dictionary<LayerId, LayerId> newIds)
    {
        var id = LayerId.New();
        newIds[layer.Id] = id;
        return layer is GroupLayer g
            ? g with { Id = id, Layers = [.. g.Layers.Select(l => Renew(l, newIds))] }
            : layer with { Id = id };
    }
}
