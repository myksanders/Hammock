using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>A piece of a text frame's content: fixed words, or a card's field.</summary>
public abstract record TextPart;

/// <summary>Words that are the same on every card, e.g. "Level ".</summary>
public sealed record LiteralText(string Text) : TextPart;

/// <summary>The value of a field on each card, e.g. its name or cost. This is how text is bound to card data.</summary>
public sealed record FieldText(FieldId Field) : TextPart;

public enum TextAlignment
{
    Left,
    Centre,
    Right,
    Justify,
}

public enum VerticalAlignment
{
    Top,
    Middle,
    Bottom,
}

/// <summary>
/// How a text frame's text looks: one style for the whole frame in Phase 2 (decision G). <see cref="Leading"/>
/// is the line height as a multiple of the font size. When <see cref="MinimumSize"/> is set, text that doesn't fit
/// shrinks, but never below it.
/// </summary>
public sealed record TextStyle(
    string FontFamily,
    Length Size,
    Colour Colour,
    TextAlignment Alignment = TextAlignment.Left,
    VerticalAlignment VerticalAlignment = VerticalAlignment.Top,
    double Leading = 1.2,
    Length? MinimumSize = null)
{
    public static TextStyle Default { get; } = new("Arial", Length.Point(9), RgbColour.Black);
}
