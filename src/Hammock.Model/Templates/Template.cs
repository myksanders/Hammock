using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>
/// A card layout: layers on a card of <see cref="Size"/>, plus the variant rules that adapt it to each card.
/// <see cref="Layers"/> are in drawing order: the first is at the bottom, as the last item of a layers panel.
/// <see cref="Bleed"/> is how far the artwork reaches past the trim edge; <see cref="SafeMargin"/> is how far
/// inside the trim edge important content should stay. Both are shown as guides.
/// </summary>
public sealed record Template(
    TemplateId Id,
    string Name,
    PhysicalSize Size,
    Length Bleed,
    Length SafeMargin,
    ValueList<Layer> Layers,
    ValueList<VariantRule> Rules)
{
    /// <summary>3 mm, the usual bleed print shops ask for.</summary>
    public static Length StandardBleed { get; } = Length.Millimetre(3);

    /// <summary>3 mm inside the trim, a common safe area.</summary>
    public static Length StandardSafeMargin { get; } = Length.Millimetre(3);

    public static Template Create(string name, PhysicalSize size) =>
        new(TemplateId.New(), name, size, StandardBleed, StandardSafeMargin, [], []);

    /// <summary>Every layer, depth first, each group before its children.</summary>
    public IEnumerable<Layer> AllLayers() => Flatten(Layers);

    public Layer? FindLayer(LayerId id) => AllLayers().FirstOrDefault(l => l.Id == id);

    /// <summary>The group holding a layer, or null when it sits at the top level (or doesn't exist).</summary>
    public GroupLayer? ParentOf(LayerId id) =>
        AllLayers().OfType<GroupLayer>().FirstOrDefault(g => g.Layers.Any(l => l.Id == id));

    /// <summary>Replaces a layer with what <paramref name="change"/> makes of it. The layer keeps its ID.</summary>
    public Template UpdateLayer(LayerId id, Func<Layer, Layer> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var found = false;
        var layers = Map(Layers, layer =>
        {
            if (layer.Id != id)
            {
                return layer;
            }

            found = true;
            var changed = change(layer);
            return changed.Id == id ? changed : throw new InvalidOperationException("A layer's ID can't change.");
        });
        return found ? this with { Layers = layers } : throw new KeyNotFoundException($"Layer {id} doesn't exist.");
    }

    /// <summary>
    /// Adds a layer inside <paramref name="parent"/> (a group), or at the top level when it's null, at
    /// <paramref name="index"/> in drawing order, or on top when that's null.
    /// </summary>
    public Template AddLayer(Layer layer, LayerId? parent = null, int? index = null)
    {
        ArgumentNullException.ThrowIfNull(layer);
        if (Flatten([layer]).Any(l => FindLayer(l.Id) is not null))
        {
            throw new ArgumentException($"Layer {layer.Id} already exists.", nameof(layer));
        }

        if (parent is not { } p)
        {
            return this with { Layers = Insert(Layers, layer, index) };
        }

        return UpdateLayer(p, l => l is GroupLayer g
            ? g with { Layers = Insert(g.Layers, layer, index) }
            : throw new InvalidOperationException($"Layer {p} isn't a group."));
    }

    /// <summary>
    /// Removes a layer and everything inside it. Variant rules stop changing the removed layers; a rule left with
    /// no changes stays, so its condition isn't lost.
    /// </summary>
    public Template RemoveLayer(LayerId id)
    {
        var layer = FindLayer(id) ?? throw new KeyNotFoundException($"Layer {id} doesn't exist.");
        var removed = Flatten([layer]).Select(l => l.Id).ToHashSet();
        var rules = Rules.Select(r => r with { Changes = [.. r.Changes.Where(c => !removed.Contains(c.Layer))] });
        return this with { Layers = Remove(Layers, id), Rules = [.. rules] };
    }

    /// <summary>Moves a layer into <paramref name="parent"/> (or the top level) at <paramref name="index"/>, counted after it is taken out.</summary>
    public Template MoveLayer(LayerId id, LayerId? parent, int index)
    {
        var layer = FindLayer(id) ?? throw new KeyNotFoundException($"Layer {id} doesn't exist.");
        if (parent is { } p && Flatten([layer]).Any(l => l.Id == p))
        {
            throw new InvalidOperationException("A group can't be moved into itself.");
        }

        var without = this with { Layers = Remove(Layers, id) };
        if (parent is not { } target)
        {
            return without with { Layers = Insert(without.Layers, layer, index) };
        }

        return without.UpdateLayer(target, l => l is GroupLayer g
            ? g with { Layers = Insert(g.Layers, layer, index) }
            : throw new InvalidOperationException($"Layer {target} isn't a group."));
    }

    private static IEnumerable<Layer> Flatten(IEnumerable<Layer> layers)
    {
        foreach (var layer in layers)
        {
            yield return layer;
            foreach (var child in Flatten(layer.Children))
            {
                yield return child;
            }
        }
    }

    // Applies a change to every layer, rebuilding only the groups whose contents changed.
    private static ValueList<Layer> Map(ValueList<Layer> layers, Func<Layer, Layer> change)
    {
        var result = layers;
        for (var i = 0; i < layers.Count; i++)
        {
            var layer = change(layers[i]);
            if (layer is GroupLayer g)
            {
                var children = Map(g.Layers, change);
                if (children != g.Layers)
                {
                    layer = g with { Layers = children };
                }
            }

            if (!ReferenceEquals(layer, layers[i]))
            {
                result = result.SetItem(i, layer);
            }
        }

        return result;
    }

    private static ValueList<Layer> Remove(ValueList<Layer> layers, LayerId id)
    {
        var index = layers.FindIndex(l => l.Id == id);
        if (index >= 0)
        {
            return layers.RemoveAt(index);
        }

        var result = layers;
        for (var i = 0; i < layers.Count; i++)
        {
            if (layers[i] is GroupLayer g)
            {
                var children = Remove(g.Layers, id);
                if (children != g.Layers)
                {
                    result = result.SetItem(i, g with { Layers = children });
                }
            }
        }

        return result;
    }

    private static ValueList<Layer> Insert(ValueList<Layer> layers, Layer layer, int? index) =>
        index is { } i ? layers.Insert(i, layer) : layers.Add(layer);
}
