using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Editing;

/// <summary>The template that cards with one value of a field are drawn with, e.g. Spell → Spell frame.</summary>
public sealed record ValueTemplate(FieldValue Value, TemplateId Template);

/// <summary>A template to make with <see cref="TemplateCommands.ChooseTemplates"/>: a copy of another, or an empty one.</summary>
public sealed record TemplateCopy(TemplateId Id, TemplateId? Of, string Name);

/// <summary>
/// Which template each card of a set is drawn with, as the Templates for cards window shows it (ADR 0054): exceptions
/// first, from the top down; then one template per value of a field, normally Type; then one for every other card. A set
/// keeps it as its template and its template rules (ADR 0017), which this reads and writes without changing what any card
/// is drawn with.
/// </summary>
public sealed record TemplateUse(TemplateId? EveryOther, FieldId? ChooseBy, ValueList<ValueTemplate> ByValue, ValueList<TemplateRule> Exceptions)
{
    /// <summary>Whether templates can be chosen by this field: a card has one value of it at most, from a short list.</summary>
    public static bool CanChooseBy(FieldDef field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Type is FieldType.Choice or FieldType.YesNo;
    }

    /// <summary>
    /// The field to offer first: one whose name speaks of a type, else the first that can be chosen by; null with none.
    /// </summary>
    public static FieldId? FieldToStartWith(Schema schema)
    {
        ArgumentNullException.ThrowIfNull(schema);
        var fields = schema.Fields.Where(f => f.Type == FieldType.Choice && f.Choices.Count > 0).ToList();
        return (fields.FirstOrDefault(f => f.Name.Contains("type", StringComparison.OrdinalIgnoreCase)) ?? fields.FirstOrDefault())?.Id;
    }

    /// <summary>The values of a field templates can be chosen by, in the order its cards' values are offered.</summary>
    public static IReadOnlyList<FieldValue> ValuesOf(FieldDef field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Type switch
        {
            FieldType.Choice => [.. field.Choices.Select(c => new ChoiceValue(c))],
            FieldType.YesNo => [new YesNoValue(true), new YesNoValue(false)],
            _ => [],
        };
    }

    /// <summary>
    /// Reads a set's rules: the last ones, as long as each asks only for a value of one same field, are templates by that
    /// field; any before them are exceptions. A rule every card meets is the template for every other card, whatever comes
    /// after it.
    /// </summary>
    public static TemplateUse Of(CardSet set, Schema schema)
    {
        ArgumentNullException.ThrowIfNull(set);
        ArgumentNullException.ThrowIfNull(schema);
        var every = set.TemplateRules.FindIndex(r => r.When.AllOf.IsEmpty);
        var rules = every < 0 ? set.TemplateRules : [.. set.TemplateRules.Take(every)];
        var first = rules.Count;
        FieldId? by = null;
        while (first > 0 && OneValueOf(rules[first - 1].When, schema) is { } clause && (by is null || by == clause.Field))
        {
            by = clause.Field;
            first--;
        }

        // The first rule for a value wins, as when a card is drawn.
        var byValue = new List<ValueTemplate>();
        foreach (var rule in rules.Skip(first))
        {
            foreach (var value in rule.When.AllOf[0].Values.Where(v => byValue.All(b => b.Value != v)))
            {
                byValue.Add(new ValueTemplate(value, rule.Template));
            }
        }

        return new TemplateUse(every < 0 ? set.Template : set.TemplateRules[every].Template, by, [.. byValue], [.. rules.Take(first)]);
    }

    /// <summary>The set choosing its templates this way.</summary>
    public CardSet Apply(CardSet set)
    {
        ArgumentNullException.ThrowIfNull(set);
        var byValue = ChooseBy is { } field
            ? ByValue.Select(b => new TemplateRule(Condition.Where(Clause.Is(field, b.Value)), b.Template))
            : [];
        return set with { Template = EveryOther, TemplateRules = [.. Exceptions, .. byValue] };
    }

    private static Clause? OneValueOf(Condition when, Schema schema) =>
        when.AllOf is [{ Test: Test.Is or Test.IsOneOf } only] && schema.Find(only.Field) is { } field && CanChooseBy(field) ? only : null;
}
