using System.Collections.Immutable;

namespace Hammock.Model;

/// <summary>
/// A value stored in a card's field. An empty field has no value at all (it is absent from the card), so
/// "empty" has exactly one representation. All values compare by content.
/// </summary>
public abstract record FieldValue;

/// <summary>Text for <see cref="FieldType.Text"/> and <see cref="FieldType.MultilineText"/> fields. Never empty.</summary>
public sealed record TextValue(string Text) : FieldValue;

/// <summary>A number for <see cref="FieldType.Number"/> fields. Decimal, so 0.1 stays exactly 0.1.</summary>
public sealed record NumberValue(decimal Number) : FieldValue;

/// <summary>
/// A deliberate "to be decided" in a number field, such as "(x)", kept as written. Designers use these while
/// balancing a game; forcing a number would lose information.
/// </summary>
public sealed record PlaceholderValue(string Text) : FieldValue;

/// <summary>The chosen value of a <see cref="FieldType.Choice"/> field; one of the field's choices.</summary>
public sealed record ChoiceValue(string Choice) : FieldValue;

/// <summary>The chosen values of a <see cref="FieldType.MultiChoice"/> field: distinct, each one of the field's choices.</summary>
public sealed record MultiChoiceValue(ImmutableList<string> Choices) : FieldValue
{
    public bool Equals(MultiChoiceValue? other) => other is not null && Choices.SequenceEqual(other.Choices, StringComparer.Ordinal);

    public override int GetHashCode() => Choices.Count;
}

/// <summary>A <see cref="FieldType.YesNo"/> value.</summary>
public sealed record YesNoValue(bool Value) : FieldValue;
