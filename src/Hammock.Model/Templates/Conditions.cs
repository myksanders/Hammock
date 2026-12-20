using System.Globalization;

namespace Hammock.Model.Templates;

/// <summary>What a <see cref="Clause"/> checks about a field's value.</summary>
public enum Test
{
    /// <summary>The value is the given one. Text compares ignoring capitals.</summary>
    Is,

    /// <summary>The value is anything but the given one, or empty.</summary>
    IsNot,

    /// <summary>The value is any of the given ones.</summary>
    IsOneOf,

    /// <summary>Text contains the given words (ignoring capitals); a multi-choice field includes the given choice.</summary>
    Contains,

    IsEmpty,

    IsNotEmpty,

    /// <summary>A number is below the given one. A placeholder such as "(x)" is no number and never matches.</summary>
    LessThan,

    LessOrEqual,

    GreaterThan,

    GreaterOrEqual,
}

/// <summary>
/// One check on one field of a card, e.g. Type is Attack, Cost greater than 3, Target is empty.
/// <see cref="Values"/> holds what the field is compared with, in the field's own kind of value.
/// </summary>
public sealed record Clause(FieldId Field, Test Test, ValueList<FieldValue> Values)
{
    public static Clause Is(FieldId field, FieldValue value) => new(field, Test.Is, [value]);

    public static Clause IsEmpty(FieldId field) => new(field, Test.IsEmpty, []);

    public bool Matches(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var value = card.Get(Field);
        return Test switch
        {
            Test.IsEmpty => value is null,
            Test.IsNotEmpty => value is not null,
            Test.Is => value is not null && Values.Count == 1 && Same(value, Values[0]),
            Test.IsNot => !(value is not null && Values.Count == 1 && Same(value, Values[0])),
            Test.IsOneOf => value is not null && Values.Any(v => Same(value, v)),
            Test.Contains => Values.Count == 1 && Contains(value, Values[0]),
            Test.LessThan => Compare(value) is < 0,
            Test.LessOrEqual => Compare(value) is <= 0,
            Test.GreaterThan => Compare(value) is > 0,
            Test.GreaterOrEqual => Compare(value) is >= 0,
            _ => false,
        };
    }

    // Null when either side isn't a number, so comparisons with placeholders or empty fields never match.
    private int? Compare(FieldValue? value) =>
        value is NumberValue n && Values.Count == 1 && Values[0] is NumberValue limit ? n.Number.CompareTo(limit.Number) : null;

    /// <summary>
    /// Why this clause can't test <paramref name="field"/> (a test that doesn't apply to its type, the wrong number
    /// of values, a value it can't hold), or null when it can.
    /// </summary>
    public string? ProblemWith(FieldDef field)
    {
        ArgumentNullException.ThrowIfNull(field);
        if (!TestsFor(field.Type).Contains(Test))
        {
            return string.Create(CultureInfo.InvariantCulture, $"\"{Test}\" doesn't apply to a {field.Type} field.");
        }

        var count = Values.Count;
        var countOk = Test switch
        {
            Test.IsEmpty or Test.IsNotEmpty => count == 0,
            Test.IsOneOf => count >= 1,
            _ => count == 1,
        };
        if (!countOk)
        {
            return "it compares with the wrong number of values.";
        }

        foreach (var value in Values)
        {
            var fits = (field.Type, value, Test) switch
            {
                (FieldType.Text or FieldType.MultilineText, TextValue t, _) => t.Text.Length > 0,
                (FieldType.Number, NumberValue, _) => true,
                (FieldType.Number, PlaceholderValue p, Test.Is or Test.IsNot or Test.IsOneOf) => !string.IsNullOrWhiteSpace(p.Text),
                (FieldType.Choice or FieldType.MultiChoice, ChoiceValue c, _) => field.Choices.Contains(c.Choice, StringComparer.Ordinal),
                (FieldType.YesNo, YesNoValue, _) => true,
                _ => false,
            };
            if (!fits)
            {
                return $"{Describe(value)} isn't a value this field can have.";
            }
        }

        return null;
    }

    /// <summary>The tests that apply to a field of this type, in the order the rules editor offers them.</summary>
    public static IReadOnlyList<Test> TestsFor(FieldType type) => type switch
    {
        FieldType.Text or FieldType.MultilineText => [Test.Is, Test.IsNot, Test.IsOneOf, Test.Contains, Test.IsEmpty, Test.IsNotEmpty],
        FieldType.Number => [Test.Is, Test.IsNot, Test.IsOneOf, Test.IsEmpty, Test.IsNotEmpty, Test.LessThan, Test.LessOrEqual, Test.GreaterThan, Test.GreaterOrEqual],
        FieldType.Choice => [Test.Is, Test.IsNot, Test.IsOneOf, Test.IsEmpty, Test.IsNotEmpty],
        FieldType.MultiChoice => [Test.Contains, Test.IsEmpty, Test.IsNotEmpty],
        FieldType.YesNo => [Test.Is, Test.IsEmpty, Test.IsNotEmpty],
        _ => [],
    };

    private static string Describe(FieldValue value) => value switch
    {
        TextValue t => $"\"{t.Text}\"",
        NumberValue n => n.Number.ToString(CultureInfo.InvariantCulture),
        PlaceholderValue p => $"\"{p.Text}\"",
        ChoiceValue c => $"\"{c.Choice}\"",
        YesNoValue y => y.Value ? "yes" : "no",
        _ => value.GetType().Name,
    };

    private static bool Same(FieldValue value, FieldValue other) => (value, other) switch
    {
        (TextValue a, TextValue b) => string.Equals(a.Text, b.Text, StringComparison.OrdinalIgnoreCase),
        (PlaceholderValue a, PlaceholderValue b) => string.Equals(a.Text.Trim(), b.Text.Trim(), StringComparison.OrdinalIgnoreCase),
        _ => value.Equals(other),
    };

    private static bool Contains(FieldValue? value, FieldValue wanted) => (value, wanted) switch
    {
        (TextValue t, TextValue w) => t.Text.Contains(w.Text, StringComparison.OrdinalIgnoreCase),
        (MultiChoiceValue m, ChoiceValue c) => m.Choices.Contains(c.Choice, StringComparer.Ordinal),
        _ => false,
    };
}

/// <summary>Checks on a card that must all hold. With no clauses, it holds for every card.</summary>
public sealed record Condition(ValueList<Clause> AllOf)
{
    public static Condition Always { get; } = new([]);

    public static Condition Where(params ReadOnlySpan<Clause> clauses) => new([.. clauses]);

    public bool Matches(Card card) => AllOf.All(c => c.Matches(card));

    /// <summary>The fields this condition looks at.</summary>
    public IEnumerable<FieldId> Fields => AllOf.Select(c => c.Field);
}
