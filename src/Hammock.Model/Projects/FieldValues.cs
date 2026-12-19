namespace Hammock.Model.Projects;

/// <summary>
/// The kind of data a field holds. Phase 1 step 5 completes the list (multi-line text, multi-choice,
/// yes/no, number placeholders such as "(x)"); this step needs only enough to exercise editing and undo.
/// </summary>
public enum FieldType
{
    Text,
    Number,
    Choice,
}

/// <summary>One card's value for one field. Values compare by content.</summary>
public abstract record FieldValue
{
    /// <summary>Whether this value is the right kind for a field of type <paramref name="type"/>.</summary>
    public abstract bool Fits(FieldType type);
}

public sealed record TextValue(string Text) : FieldValue
{
    public string Text { get; init; } = Text ?? throw new ArgumentNullException(nameof(Text));

    public override bool Fits(FieldType type) => type == FieldType.Text;
}

/// <summary>A number, held as a decimal so that 0.1 stays 0.1.</summary>
public sealed record NumberValue(decimal Number) : FieldValue
{
    public override bool Fits(FieldType type) => type == FieldType.Number;
}

public sealed record ChoiceValue(string Choice) : FieldValue
{
    public string Choice { get; init; } = Choice ?? throw new ArgumentNullException(nameof(Choice));

    public override bool Fits(FieldType type) => type == FieldType.Choice;
}
