using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>
/// Layers taken from a template to paste into it or another of the project's (ADR 0054), with everything the template says
/// about them: the fields they follow, the cards they show on, their looks, and the variant rules that change them.
/// </summary>
public sealed record CopiedLayers(
    ValueList<Layer> Layers,
    ValueList<Binding> Bindings,
    ValueList<ShowCondition> ShowConditions,
    ValueList<LayerLook> Looks,
    ValueList<VariantRule> Rules)
{
    /// <summary>
    /// The layers alone, for a drawn symbol, which looks the same on every card: no fields, conditions, looks or rules.
    /// </summary>
    public CopiedLayers Plain() => new(Layers, [], [], [], []);

    /// <summary>Whether it holds text or an art frame, which a symbol can't.</summary>
    public bool HasCardContent => Layers.Any(HoldsCardContent);

    private static bool HoldsCardContent(Layer layer) => layer is TextLayer or ArtFrameLayer || layer.Children.Any(HoldsCardContent);
}

/// <summary>Copying layers and pasting them, as pure functions; the caller makes a paste one undoable edit.</summary>
public static class LayerClipboard
{
    /// <summary>
    /// Copies layers in drawing order, placed as they are on the card, whatever group they come from. Refuses, with
    /// <see cref="InvalidOperationException"/>, a layer whose group skews it: on its own it couldn't keep its shape.
    /// </summary>
    public static CopiedLayers Copy(Template template, IEnumerable<LayerId> ids)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(ids);
        var chosen = TemplateEdits.Outermost(template, ids).ToHashSet();
        var layers = template.AllLayers().Where(l => chosen.Contains(l.Id)).Select(l => template.ParentOf(l.Id) is null ? l : l with
        {
            Transform = TemplateEdits.Decompose(LayerGeometry.ToCard(template, l.Id))
                ?? throw new InvalidOperationException("This layer would have to be skewed to keep its shape outside its group."),
        }).ToList();
        var copied = layers.SelectMany(Flatten).Select(l => l.Id).ToHashSet();
        return new CopiedLayers(
            [.. layers],
            [.. template.Bindings.Where(b => copied.Contains(b.Layer))],
            [.. template.ShowConditions.Where(c => copied.Contains(c.Layer))],
            [.. template.Looks.Where(l => copied.Contains(l.Layer))],
            [.. template.Rules
                .Select(r => r with { Changes = [.. r.Changes.Where(c => copied.Contains(c.Layer))] })
                .Where(r => !r.Changes.IsEmpty)]);
    }

    /// <summary>
    /// Pastes copies on top, where the originals were on the card: inside <paramref name="parent"/> when a group is being
    /// worked in. A copy whose name is taken gets the one <paramref name="copyName"/> gives. Returns the pasted layers.
    /// </summary>
    public static (Template Template, IReadOnlyList<LayerId> Pasted) Paste(Template template, CopiedLayers copied, LayerId? parent, Func<string, string> copyName)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(copied);
        ArgumentNullException.ThrowIfNull(copyName);
        var taken = template.AllLayers().Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var newIds = new Dictionary<LayerId, LayerId>();
        var pasted = new List<LayerId>();
        var result = template;
        foreach (var original in copied.Layers)
        {
            var copy = LayerPanelEdits.Renew(original, newIds);
            copy = taken.Contains(copy.Name) ? copy with { Name = copyName(copy.Name) } : copy;
            result = TemplateEdits.AddInside(result, copy, parent);
            pasted.Add(copy.Id);
        }

        return (result with
        {
            Bindings = [.. result.Bindings, .. copied.Bindings.Select(b => b with { Layer = newIds[b.Layer] })],
            ShowConditions = [.. result.ShowConditions, .. copied.ShowConditions.Select(c => c with { Layer = newIds[c.Layer] })],
            Looks = [.. result.Looks, .. copied.Looks.Select(l => l with { Layer = newIds[l.Layer] })],
            Rules = AddRules(result.Rules, copied.Rules, newIds),
        }, pasted);
    }

    // A rule the template already has for the same cards takes the copies' changes; others are added after. The copied rules
    // keep their order, since a later one wins.
    private static ValueList<VariantRule> AddRules(ValueList<VariantRule> rules, ValueList<VariantRule> copied, Dictionary<LayerId, LayerId> newIds)
    {
        var result = rules.ToList();
        var from = 0;
        foreach (var rule in copied)
        {
            var changes = rule.Changes.Select(c => c with { Layer = newIds[c.Layer] });
            var same = result.FindIndex(from, r => r.When == rule.When);
            if (same < 0)
            {
                same = result.Count;
                result.Add(new VariantRule(rule.When, []));
            }

            result[same] = result[same] with { Changes = [.. result[same].Changes, .. changes] };
            from = same + 1;
        }

        return [.. result];
    }

    private static IEnumerable<Layer> Flatten(Layer layer) => layer.Children.SelectMany(Flatten).Prepend(layer);
}
