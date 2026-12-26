using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Layouts;

/// <summary>What becomes of one of a layout's fields in the project it goes into.</summary>
public enum MatchKind
{
    /// <summary>No field: the layers that show it are left out.</summary>
    LeftOut,

    /// <summary>One of the project's fields takes its place.</summary>
    Existing,

    /// <summary>The project gets a new field like it.</summary>
    NewField,
}

/// <summary>A layout's field and what it is matched with; <see cref="To"/> is set for <see cref="MatchKind.Existing"/> only.</summary>
public sealed record FieldMatch(FieldDef Field, MatchKind Kind, FieldId? To = null);

/// <summary>
/// Pairs a layout's fields with a project's (ADR 0056): by name first, then by other words games use for the same thing
/// (Title for Name, Mana for Cost), then by kind where only one field could be meant. What finds no partner is left out. A
/// project with no fields at all gets the layout's.
/// </summary>
public static class FieldMatching
{
    // Words that mean the same on a card, most usual first. They are matched against field names, never shown.
    private static readonly string[][] SameMeaning =
    [
        ["name", "title", "cardname", "cardtitle"],
        ["cost", "manacost", "mana", "energycost", "energy", "playcost", "castingcost", "resourcecost", "price"],
        ["type", "cardtype", "kind", "category", "supertype"],
        ["rules", "rulestext", "text", "cardtext", "effect", "effects", "effecttext", "ability", "abilities", "abilitytext", "description", "body", "bodytext"],
        ["flavour", "flavourtext", "flavor", "flavortext", "quote", "lore", "story"],
        ["attack", "atk", "power", "strength", "offence", "offense", "damage"],
        ["health", "hp", "hitpoints", "toughness", "defence", "defense", "def", "life"],
        ["realm", "element", "colour", "color", "faction", "house", "clan", "suit", "affinity", "domain", "class", "school", "attribute", "tribe"],
        ["chapter1", "chapteri", "chapterone"],
        ["chapter2", "chapterii", "chaptertwo"],
        ["chapter3", "chapteriii", "chapterthree"],
    ];

    /// <summary>A match for each of the layout's fields, in the layout's order. No field of the project is used twice.</summary>
    public static IReadOnlyList<FieldMatch> Suggest(StartingLayout layout, Schema schema)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(schema);
        if (schema.Fields.IsEmpty)
        {
            return [.. layout.Fields.Select(f => new FieldMatch(f, MatchKind.NewField))];
        }

        var found = new Dictionary<FieldId, FieldId>();
        var free = schema.Fields.ToList();
        void Pair(Func<FieldDef, FieldDef?> partner)
        {
            foreach (var field in layout.Fields.Where(f => !found.ContainsKey(f.Id)))
            {
                if (partner(field) is { } to)
                {
                    found[field.Id] = to.Id;
                    free.Remove(to);
                }
            }
        }

        // Every name first, so a field called Text is never taken for Rules when the layout has a Text of its own.
        Pair(f => free.Find(p => Plain(p.Name) == Plain(f.Name) && Accepts(layout, f.Id, p.Type)));
        Pair(f => SameMeaning.FirstOrDefault(words => words.Contains(Plain(f.Name)))?
            .Select(word => free.Find(p => Plain(p.Name) == word && Accepts(layout, f.Id, p.Type)))
            .FirstOrDefault(p => p is not null));

        // The first field of plain text is what names a card everywhere in Hammock; the only field of long text is its rules.
        Pair(f => IsWord(f, 0) ? free.Find(p => p.Type is FieldType.Text) is { } first && first.Id == schema.Fields.Find(p => p.Type is FieldType.Text)?.Id ? first : null : null);
        Pair(f => IsWord(f, 3) && free.Where(p => p.Type is FieldType.MultilineText).ToList() is [var only] ? only : null);

        return [.. layout.Fields.Select(f => found.TryGetValue(f.Id, out var to)
            ? new FieldMatch(f, MatchKind.Existing, to)
            : new FieldMatch(f, MatchKind.LeftOut))];
    }

    /// <summary>
    /// <see cref="Suggest"/> for a game being made, where there is nothing to spoil and an all-one-colour set would be a dull start:
    /// <paramref name="name"/> is the field the person said names the cards, and a colour nothing was found for follows
    /// the type, or another field with a few choices.
    /// </summary>
    public static IReadOnlyList<FieldMatch> SuggestForNew(StartingLayout layout, Schema schema, FieldId? name = null)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var matches = Suggest(layout, schema).ToList();
        if (name is { } named && schema.Find(named) is { } title && matches.FindIndex(m => IsWord(m.Field, 0)) is >= 0 and var at && Accepts(layout, matches[at].Field.Id, title.Type))
        {
            matches = [.. matches.Select((m, i) => i == at ? m with { Kind = MatchKind.Existing, To = named } : m.To == named ? new FieldMatch(m.Field, MatchKind.LeftOut) : m)];
        }

        var colours = layout.Project.Templates.Values.SelectMany(t => t.Bindings).Where(b => LayoutUses.IsColour(b.Property)).Select(b => b.Field).ToHashSet();
        var telling = schema.Fields.Where(f => f.Type is FieldType.Choice && f.Choices.Count is > 1 and <= ChoiceColours.Most)
            .OrderByDescending(f => SameMeaning[2].Contains(Plain(f.Name))).FirstOrDefault();
        return telling is null
            ? matches
            : [.. matches.Select(m => m.Kind == MatchKind.LeftOut && colours.Contains(m.Field.Id) && Accepts(layout, m.Field.Id, telling.Type)
                ? new FieldMatch(m.Field, MatchKind.Existing, telling.Id) : m)];
    }

    /// <summary>
    /// Whether a field of this type can take the place of one of the layout's: text shows any field, but one that also
    /// colours a layer must hold words, and one that sets an opacity must hold numbers.
    /// </summary>
    public static bool Accepts(StartingLayout layout, FieldId field, FieldType type)
    {
        ArgumentNullException.ThrowIfNull(layout);
        return layout.Project.Templates.Values.SelectMany(t => t.Bindings).Where(b => b.Field == field).All(b => Binding.Accepts(b.Property, type));
    }

    private static bool IsWord(FieldDef field, int group) => SameMeaning[group].Contains(Plain(field.Name));

    // Letters and digits only, in small letters: "Rules text", "rules_text" and "RulesText" are the same name.
    private static string Plain(string name) => new([.. name.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);
}
