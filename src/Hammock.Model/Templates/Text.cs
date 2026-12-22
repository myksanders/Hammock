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
/// How a paragraph's text looks (ADR 0029). <see cref="FontFamily"/>, <see cref="Weight"/> (100 thin to 900 black, 400
/// regular, 700 bold) and <see cref="Italic"/> pick the face. <see cref="Leading"/> is the line height as a multiple of the
/// font size. <see cref="SpaceBefore"/> and <see cref="SpaceAfter"/> separate it from its neighbours (the larger of the
/// two between paragraphs, as InDesign does); a <see cref="Divider"/> draws a rule above it when a paragraph comes before it.
/// </summary>
public sealed record TextStyle(
    string FontFamily,
    Length Size,
    Colour Colour,
    TextAlignment Alignment = TextAlignment.Left,
    double Leading = 1.2,
    int Weight = TextStyle.Regular,
    bool Italic = false)
{
    public const int Regular = 400;

    public const int Bold = 700;

    public static TextStyle Default { get; } = new("Arial", Length.Point(9), RgbColour.Black);

    public Length SpaceBefore { get; init; } = Length.Zero;

    public Length SpaceAfter { get; init; } = Length.Zero;

    public ParagraphDivider? Divider { get; init; }

    /// <summary>
    /// The space between the paragraphs a field's value holds, one per line of the value (decision S, ADR 0035), as
    /// InDesign's "space between paragraphs using the same style". <see cref="SpaceBefore"/> and <see cref="SpaceAfter"/>
    /// keep to the outside of them all.
    /// </summary>
    public Length SpaceBetween { get; init; } = Length.Zero;

    /// <summary>The mark before a bulleted paragraph (a Markdown list item, <c>- </c>), in the paragraph's own face.</summary>
    public string Bullet { get; init; } = DefaultBullet;

    /// <summary>
    /// How far a bulleted paragraph's lines start in from the frame, the bullet hanging in that space. Null sets them
    /// just after the bullet and a space, at whatever size the text is.
    /// </summary>
    public Length? BulletIndent { get; init; }

    public const string DefaultBullet = "•";

    /// <summary>
    /// Whether this paragraph is rules text: the glossary's keywords are looked for in its words and styled (ADR 0031), and
    /// the project's text rules apply to it (ADR 0032). Off by default, so a card called "Flying Fox" keeps a plain title.
    /// </summary>
    public bool RulesText { get; init; }
}

/// <summary>A thin rule above a paragraph, inset from the frame's sides, centred in the space between it and the paragraph before.</summary>
public sealed record ParagraphDivider(Colour Colour, Length Thickness, Length Inset = default);

/// <summary>
/// One paragraph of a text frame: its words, with fields in braces, and how it looks. When <see cref="Linked"/> names one
/// of the project's paragraph styles, that style's look is used and <see cref="Style"/> is what it looked like when it was
/// last linked or changed, kept so the paragraph keeps its look if the style is deleted.
/// </summary>
public sealed record TextParagraph(ValueList<TextPart> Content, TextStyle Style)
{
    public ParagraphStyleId? Linked { get; init; }
}

/// <summary>
/// How a frame fits its paragraphs: where they sit down the frame, and how far they may shrink to fit. With
/// <see cref="ShrinkTo"/> set (a fraction, 0.6 for 60 %), text that doesn't fit is made smaller, every paragraph in
/// proportion, but never below that fraction of its size.
/// </summary>
public sealed record TextFit(VerticalAlignment VerticalAlignment = VerticalAlignment.Top, double? ShrinkTo = null)
{
    public static TextFit Default { get; } = new();
}

/// <summary>A named paragraph look the project's templates share, like a swatch for colours (ADR 0029).</summary>
public sealed record ParagraphStyle(ParagraphStyleId Id, string Name, TextStyle Style)
{
    public static ParagraphStyle Create(string name, TextStyle style) => new(ParagraphStyleId.New(), name, style);
}
