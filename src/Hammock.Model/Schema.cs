using System.Collections.Immutable;

namespace Hammock.Model;

/// <summary>What kind of data a field holds.</summary>
public enum FieldType
{
    /// <summary>One line of text, e.g. a card name.</summary>
    Text,

    /// <summary>Text with line breaks, e.g. rules text (rich text arrives in Phase 3).</summary>
    MultilineText,

    /// <summary>A number, or a placeholder such as "(x)" while it's undecided.</summary>
    Number,

    /// <summary>One value from a list, e.g. a card type or class.</summary>
    Choice,

    /// <summary>Any number of values from a list, e.g. keywords or tags.</summary>
    MultiChoice,

    /// <summary>Yes or no.</summary>
    YesNo,
}

/// <summary>
/// One field of the game's schema. <see cref="Choices"/> lists the allowed values of choice fields and is
/// empty for every other type.
/// </summary>
public sealed record FieldDef(FieldId Id, string Name, FieldType Type, ImmutableList<string> Choices)
{
    public static FieldDef Create(string name, FieldType type, params IEnumerable<string> choices) =>
        new(FieldId.New(), name, type, [.. choices]);

    public bool HasChoices => Type is FieldType.Choice or FieldType.MultiChoice;

    public bool Equals(FieldDef? other) =>
        other is not null && Id == other.Id && Name == other.Name && Type == other.Type
        && Choices.SequenceEqual(other.Choices, StringComparer.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Id, Name, Type);
}

/// <summary>The game's card fields, in display order.</summary>
public sealed record Schema(ImmutableList<FieldDef> Fields)
{
    public static Schema Empty { get; } = new([]);

    public FieldDef? Find(FieldId id) => Fields.Find(f => f.Id == id);

    public FieldDef? FindByName(string name) =>
        Fields.Find(f => string.Equals(f.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

    public int IndexOf(FieldId id) => Fields.FindIndex(f => f.Id == id);

    public bool Equals(Schema? other) => other is not null && Fields.SequenceEqual(other.Fields);

    public override int GetHashCode() => Fields.Count;
}
