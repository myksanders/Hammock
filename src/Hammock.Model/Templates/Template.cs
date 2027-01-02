using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>
/// A card layout: layers on a card of <see cref="Size"/>, plus what adapts it to each card: <see cref="Bindings"/>
/// (a layer's property taken from a field), <see cref="ShowConditions"/> (a layer shown only on some cards) and
/// variant rules.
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
    ValueList<VariantRule> Rules,
    ValueList<Binding> Bindings = default,
    ValueList<ShowCondition> ShowConditions = default)
{
    /// <summary>
    /// Whether keywords on cards drawn with this template are followed by their reminder text (decision O, ADR 0031). A
    /// template for players who know the game can turn reminders off; keywords are still styled.
    /// </summary>
    public bool Reminders { get; init; } = true;

    /// <summary>
    /// The template's ruler guides (canvas batch, ADR 0036): lines across the canvas that layers snap to. They help in
    /// designing and never print.
    /// </summary>
    public ValueList<Guide> Guides { get; init; } = [];

    /// <summary>
    /// The template that draws this card's back (decision X), or null for none. A back is a template like any other,
    /// drawn with the same card's fields; it has the front's size, and several fronts may share one back.
    /// </summary>
    public TemplateId? Back { get; init; }

    /// <summary>The layers' looks (Phase 5, ADR 0044): at most one graph per layer.</summary>
    public ValueList<LayerLook> Looks { get; init; } = [];

    /// <summary>3 mm, the usual bleed print shops ask for.</summary>
    public static Length StandardBleed { get; } = Length.Millimetre(3);

    /// <summary>
    /// The bleed a new template of this size starts with: an eighth of an inch for the American sizes, which their printers ask for
    /// to the pixel, and <see cref="StandardBleed"/> for every other.
    /// </summary>
    public static Length BleedFor(PhysicalSize size) =>
        size == PhysicalSize.Cards.UsPoker || size.Rotated == PhysicalSize.Cards.UsPoker || size == PhysicalSize.Cards.Jumbo || size.Rotated == PhysicalSize.Cards.Jumbo ? Length.Inch(0.125m) : StandardBleed;

    /// <summary>3 mm inside the trim, a common safe area.</summary>
    public static Length StandardSafeMargin { get; } = Length.Millimetre(3);

    public static Template Create(string name, PhysicalSize size) =>
        new(TemplateId.New(), name, size, BleedFor(size), StandardSafeMargin, [], []);

    /// <summary>The field a layer's property is bound to, or null when it keeps the template's own value.</summary>
    public FieldId? BindingOf(LayerId layer, BoundProperty property) =>
        Bindings.FirstOrDefault(b => b.Layer == layer && b.Property == property)?.Field;

    /// <summary>
    /// Binds a layer's property to <paramref name="field"/>, replacing any binding it had, or unbinds it when
    /// <paramref name="field"/> is null. A new binding goes after the others, so the file lists them in the order made.
    /// </summary>
    public Template Bind(LayerId layer, BoundProperty property, FieldId? field)
    {
        var index = Bindings.FindIndex(b => b.Layer == layer && b.Property == property);
        return (index, field) switch
        {
            (< 0, null) => this,
            (< 0, { } f) => this with { Bindings = Bindings.Add(new Binding(layer, property, f)) },
            (_, null) => this with { Bindings = Bindings.RemoveAt(index) },
            (_, { } f) => this with { Bindings = Bindings.SetItem(index, new Binding(layer, property, f)) },
        };
    }

    /// <summary>The condition a layer shows on, or null when it shows on every card.</summary>
    public Condition? ShowConditionOf(LayerId layer) => ShowConditions.FirstOrDefault(c => c.Layer == layer)?.When;

    /// <summary>
    /// Shows a layer only on cards matching <paramref name="when"/>, replacing the condition it had, or on every card
    /// again when it is null.
    /// </summary>
    public Template ShowWhen(LayerId layer, Condition? when)
    {
        var index = ShowConditions.FindIndex(c => c.Layer == layer);
        return (index, when) switch
        {
            (< 0, null) => this,
            (< 0, { } w) => this with { ShowConditions = ShowConditions.Add(new ShowCondition(layer, w)) },
            (_, null) => this with { ShowConditions = ShowConditions.RemoveAt(index) },
            (_, { } w) => this with { ShowConditions = ShowConditions.SetItem(index, new ShowCondition(layer, w)) },
        };
    }

    /// <summary>Every layer, depth first, each group before its children.</summary>
    public LookGraph? LookOf(LayerId layer) => Looks.FirstOrDefault(l => l.Layer == layer)?.Graph;

    /// <summary>The template with <paramref name="layer"/>'s look set to <paramref name="graph"/>, or taken away when null.</summary>
    public Template SetLook(LayerId layer, LookGraph? graph)
    {
        var index = Looks.FindIndex(l => l.Layer == layer);
        return (index, graph) switch
        {
            (< 0, null) => this,
            (< 0, { } g) => this with { Looks = Looks.Add(new LayerLook(layer, g)) },
            (_, null) => this with { Looks = Looks.RemoveAt(index) },
            (_, { } g) => this with { Looks = Looks.SetItem(index, new LayerLook(layer, g)) },
        };
    }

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
    /// Removes a layer and everything inside it, with the bindings and show conditions of the removed layers. Variant
    /// rules stop changing them; a rule left with no changes stays, so its condition isn't lost.
    /// </summary>
    public Template RemoveLayer(LayerId id)
    {
        var layer = FindLayer(id) ?? throw new KeyNotFoundException($"Layer {id} doesn't exist.");
        var removed = Flatten([layer]).Select(l => l.Id).ToHashSet();
        var rules = Rules.Select(r => r with { Changes = [.. r.Changes.Where(c => !removed.Contains(c.Layer))] });
        return this with
        {
            Layers = Remove(Layers, id),
            Rules = [.. rules],
            Bindings = [.. Bindings.Where(b => !removed.Contains(b.Layer))],
            ShowConditions = [.. ShowConditions.Where(c => !removed.Contains(c.Layer))],
            Looks = [.. Looks.Where(l => !removed.Contains(l.Layer))],
        };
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

/// <summary>Which way a guide runs.</summary>
public enum GuideAxis
{
    /// <summary>Up and down the card, at a distance from the trim's left edge.</summary>
    Vertical,

    /// <summary>Across the card, at a distance from the trim's top edge.</summary>
    Horizontal,
}

/// <summary>A ruler guide: a line across the canvas at <paramref name="At"/> from the trim's left or top edge.</summary>
public sealed record Guide(GuideAxis Axis, Length At);
