using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Layouts;

/// <summary>
/// Points a layout's template at another project's fields. A field without a partner is taken out as if every card left it
/// empty: what showed only when it was filled in goes, so no empty badge is left behind, and what showed only when it was
/// empty stays for good.
/// </summary>
internal static class LayoutFields
{
    /// <summary>
    /// The template reading the fields <paramref name="partners"/> gives in place of its own. A field missing there has none.
    /// </summary>
    public static Template Replace(Template template, IReadOnlyDictionary<FieldId, FieldId> partners)
    {
        var conditions = new List<ShowCondition>();
        var gone = new HashSet<LayerId>();
        foreach (var condition in template.ShowConditions)
        {
            if (Replace(condition.When, partners) is not { } when)
            {
                gone.Add(condition.Layer);
            }
            else if (!when.AllOf.IsEmpty)
            {
                conditions.Add(condition with { When = when });
            }
        }

        var result = template with
        {
            ShowConditions = [.. conditions],
            Bindings = [.. template.Bindings.Where(b => partners.ContainsKey(b.Field)).Select(b => b with { Field = partners[b.Field] })],
            Rules = [.. template.Rules.Select(r => Replace(r.When, partners) is { } when ? r with { When = when } : null).OfType<VariantRule>()],
            Looks =
            [
                .. template.Looks.Select(l => l with
                {
                    Graph = l.Graph
                        .KeepSettings(s => s.Value is not FieldSetting f || partners.ContainsKey(f.Field))
                        .MapSettings(v => v is FieldSetting f ? new FieldSetting(partners[f.Field]) : v),
                }),
            ],
        };

        foreach (var layer in template.Layers.SelectMany(l => Emptied(l, partners, gone)))
        {
            if (result.FindLayer(layer) is not null)
            {
                result = result.RemoveLayer(layer);
            }
        }

        foreach (var text in result.AllLayers().OfType<TextLayer>().Where(t => t.Parts.Any(p => p is FieldText)).ToList())
        {
            result = result.UpdateLayer(text.Id, _ => text with { Paragraphs = [.. text.Paragraphs.Select(p => Replace(p, partners)).OfType<TextParagraph>()] });
        }

        return result;
    }

    // The layers to take out: those told to go, text frames left with none of their fields, and a group or folder whose
    // words all went, with the badge or ribbon they sat on. One that also holds art or a picture stays.
    private static HashSet<LayerId> Emptied(Layer layer, IReadOnlyDictionary<FieldId, FieldId> partners, HashSet<LayerId> gone)
    {
        if (gone.Contains(layer.Id) || (layer is TextLayer && Fields(layer).Any() && !Fields(layer).Any(partners.ContainsKey)))
        {
            return [layer.Id];
        }

        if (layer is not GroupLayer group)
        {
            return [];
        }

        var inside = group.Layers.SelectMany(l => Emptied(l, partners, gone)).ToHashSet();
        var left = group.Layers.Where(l => !inside.Contains(l.Id)).ToList();
        var lostItsWords = inside.Count > 0 && Fields(group).Any()
            && !left.SelectMany(All).Any(l => !inside.Contains(l.Id) && (l is ArtFrameLayer or ImageLayer || (l is TextLayer && Fields(l).Any(partners.ContainsKey))));
        var lostItsMask = group.Clips && inside.Contains(group.Layers[0].Id);
        return (inside.Count > 0 && left.Count == 0) || lostItsWords || lostItsMask ? [group.Id] : inside;
    }

    private static IEnumerable<Layer> All(Layer layer) => layer.Children.SelectMany(All).Prepend(layer);

    private static IEnumerable<FieldId> Fields(Layer layer) =>
        All(layer).OfType<TextLayer>().SelectMany(t => t.Parts).OfType<FieldText>().Select(f => f.Field);

    // The paragraph without the fields that have no partner; null when it held fields and none are left. The words that
    // joined such a field to its neighbour go too, so "Type · Realm" without a realm reads "Type".
    private static TextParagraph? Replace(TextParagraph paragraph, IReadOnlyDictionary<FieldId, FieldId> partners)
    {
        var fields = paragraph.Content.OfType<FieldText>().ToList();
        if (fields.Count == 0)
        {
            return paragraph;
        }

        if (!fields.Any(f => partners.ContainsKey(f.Field)))
        {
            return null;
        }

        var parts = new List<TextPart>();
        var skipWords = false;
        foreach (var part in paragraph.Content)
        {
            switch (part)
            {
                case FieldText f when partners.TryGetValue(f.Field, out var to):
                    parts.Add(new FieldText(to));
                    skipWords = false;
                    break;
                case FieldText:
                    if (parts is [.., LiteralText])
                    {
                        parts.RemoveAt(parts.Count - 1);
                    }
                    else
                    {
                        skipWords = parts.Count == 0;
                    }

                    break;
                default:
                    if (!skipWords)
                    {
                        parts.Add(part);
                    }

                    skipWords = false;
                    break;
            }
        }

        return paragraph with { Content = [.. parts] };
    }

    // The condition on the partners. A check on a field without one is settled now, as on a card that leaves it empty:
    // null when it could never hold, dropped when it always would.
    private static Condition? Replace(Condition when, IReadOnlyDictionary<FieldId, FieldId> partners)
    {
        var clauses = new List<Clause>();
        foreach (var clause in when.AllOf)
        {
            if (partners.TryGetValue(clause.Field, out var to))
            {
                clauses.Add(clause with { Field = to });
            }
            else if (clause.Test is not (Test.IsEmpty or Test.IsNot))
            {
                return null;
            }
        }

        return new Condition([.. clauses]);
    }
}
