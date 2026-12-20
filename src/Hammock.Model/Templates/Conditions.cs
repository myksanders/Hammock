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
