using System.Collections.Immutable;
using System.Globalization;
using Hammock.Model.Editing;

namespace Hammock.Model.Conversion;

/// <summary>
/// A planned change of a field's type, worked out for every card before anything changes, so the person can
/// see what will happen ("3 values aren't numbers and will be kept as placeholders") and decide.
/// Apply it inside one edit and the whole change is one undo step.
/// </summary>
public sealed class FieldTypeChange
{
    private FieldTypeChange(FieldDef before, FieldDef after, ImmutableSortedDictionary<CardId, FieldValue?> values,
        ImmutableArray<CardId> altered, ImmutableArray<CardId> lost, ImmutableList<ChoiceMerge> suggestions)
    {
        Before = before;
        After = after;
        Values = values;
        Altered = altered;
        Lost = lost;
        Suggestions = suggestions;
    }

    /// <summary>The field as it is.</summary>
    public FieldDef Before { get; }

    /// <summary>The field as it will be: new type, and for choice types the choices collected from the cards.</summary>
    public FieldDef After { get; }

    /// <summary>The new value of every card that has a value now; null where the value can't be kept.</summary>
    public ImmutableSortedDictionary<CardId, FieldValue?> Values { get; }

    /// <summary>Cards whose value is kept, but not exactly: line breaks joined, text kept as a placeholder, spellings unified.</summary>
    public ImmutableArray<CardId> Altered { get; }

    /// <summary>Cards whose value can't be represented in the new type and will be cleared (undo brings it back).</summary>
    public ImmutableArray<CardId> Lost { get; }

    /// <summary>For choice types: spellings that look like the same choice, which the person may merge.</summary>
    public ImmutableList<ChoiceMerge> Suggestions { get; }

    public static FieldTypeChange Plan(Project project, FieldId field, FieldType newType, CultureInfo culture, YesNoWords words)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(words);
        var before = project.Schema.Find(field) ?? throw new KeyNotFoundException($"Field {field} doesn't exist.");
        if (before.Type == newType)
        {
            throw new ArgumentException("The field already has this type.", nameof(newType));
        }

        var values = ImmutableSortedDictionary.CreateBuilder<CardId, FieldValue?>();
        List<CardId> altered = [], lost = [];
        foreach (var card in project.Cards.Values)
        {
            if (card.Get(field) is not { } value)
            {
                continue;
            }

            var (converted, exact) = Convert(value, newType, culture, words);
            values[card.Id] = converted;
            (converted is null ? lost : exact ? null : altered)?.Add(card.Id);
        }

        var after = before with { Type = newType, Choices = [] };
        var plan = new FieldTypeChange(before, after, values.ToImmutable(), [.. altered], [.. lost], []);
        return after.HasChoices ? plan.CollectChoices(before.HasChoices ? before.Choices : []) : plan;
    }

    /// <summary>The same plan with the given spellings merged: cards using a "From" spelling get "Into".</summary>
    public FieldTypeChange WithMerges(IEnumerable<ChoiceMerge> merges)
    {
        ArgumentNullException.ThrowIfNull(merges);
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var merge in merges)
        {
            foreach (var from in merge.From)
            {
                map[from] = merge.Into;
            }
        }

        string Map(string choice) => map.GetValueOrDefault(choice, choice);
        var values = Values.ToImmutableSortedDictionary(kv => kv.Key, kv => kv.Value switch
        {
            ChoiceValue c => new ChoiceValue(Map(c.Choice)),
            MultiChoiceValue m => new MultiChoiceValue([.. m.Choices.Select(Map).Distinct(StringComparer.Ordinal)]),
            var other => other,
        });
        var changed = values.Where(kv => !Equals(kv.Value, Values[kv.Key])).Select(kv => kv.Key);
        var after = After with { Choices = [.. After.Choices.Select(Map).Distinct(StringComparer.Ordinal)] };
        var suggestions = Suggestions
            .Select(s => s with { Into = Map(s.Into), From = [.. s.From.Where(f => !map.ContainsKey(f))] })
            .Where(s => s.From.Count > 0)
            .ToImmutableList();
        return new FieldTypeChange(Before, after, values, [.. Altered.Union(changed).Order()], Lost, suggestions);
    }

    /// <summary>Changes the field and every card's value. Call inside a <see cref="Document.Edit"/>.</summary>
    public void Apply(Transaction transaction)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        transaction.UpdateField(After);
        foreach (var (card, value) in Values)
        {
            transaction.SetValue(card, After.Id, value);
        }
    }

    // Choices are the field's old choices (if any) then each new spelling in card order. Spellings that differ
    // only in letter case must become one choice (a field can't have both); other look-alikes are suggestions.
    private FieldTypeChange CollectChoices(ImmutableList<string> existing)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var choice in Values.Values.SelectMany(ChoicesOf))
        {
            counts[choice] = counts.GetValueOrDefault(choice) + 1;
        }

        var byCase = existing.Concat(counts.Keys)
            .GroupBy(c => c, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Distinct(StringComparer.Ordinal).Count() > 1)
            .Select(g =>
            {
                var spellings = g.Distinct(StringComparer.Ordinal).ToList();
                var into = spellings.FirstOrDefault(existing.Contains) ?? spellings.OrderByDescending(counts.GetValueOrDefault).First();
                return new ChoiceMerge(into, [.. spellings.Where(s => s != into)]);
            })
            .ToList();

        var withChoices = new FieldTypeChange(Before, After with { Choices = [.. existing.Concat(counts.Keys).Distinct(StringComparer.Ordinal)] },
            Values, Altered, Lost, []).WithMerges(byCase);
        var remaining = withChoices.After.Choices
            .Select(c => new KeyValuePair<string, int>(c, counts.GetValueOrDefault(c) + byCase.Where(m => m.Into == c).Sum(m => m.From.Sum(counts.GetValueOrDefault))))
            .ToList();
        return new FieldTypeChange(withChoices.Before, withChoices.After, withChoices.Values, withChoices.Altered, withChoices.Lost,
            [.. ChoiceSuggestions.Find(remaining)]);
    }

    private static IEnumerable<string> ChoicesOf(FieldValue? value) => value switch
    {
        ChoiceValue c => [c.Choice],
        MultiChoiceValue m => m.Choices,
        _ => [],
    };

    // Every conversion goes through text, so any type can become any other. Returns null when nothing usable
    // is left, and exact = false when the value is kept in a different form.
    private static (FieldValue? Value, bool Exact) Convert(FieldValue value, FieldType type, CultureInfo culture, YesNoWords words)
    {
        var text = ValueText.ToText(value, culture, words);
        switch (type)
        {
            case FieldType.Text:
                var line = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
                return (line.Length == 0 ? null : new TextValue(line), line == text);
            case FieldType.MultilineText:
                return (new TextValue(text), true);
            case FieldType.Number:
                if (value is YesNoValue y)
                {
                    return (new NumberValue(y.Value ? 1 : 0), true);
                }

                return ValueText.TryParseNumber(text, culture, out var number)
                    ? (new NumberValue(number), true)
                    : string.IsNullOrWhiteSpace(text) ? (null, false) : (new PlaceholderValue(text.Trim()), value is PlaceholderValue);
            case FieldType.Choice:
                var choice = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)).Trim();
                return (choice.Length == 0 ? null : new ChoiceValue(choice), choice == text && value is not MultiChoiceValue { Choices.Count: > 1 });
            case FieldType.MultiChoice:
                var choices = value is ChoiceValue single ? [single.Choice] : ValueText.SplitChoices(text);
                return (choices.Count == 0 ? null : new MultiChoiceValue([.. choices]), true);
            case FieldType.YesNo:
                if (value is NumberValue n)
                {
                    return (new YesNoValue(n.Number != 0), n.Number is 0 or 1);
                }

                return ValueText.TryParseYesNo(text, words, out var yes) ? (new YesNoValue(yes), true) : (null, false);
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, null);
        }
    }
}
