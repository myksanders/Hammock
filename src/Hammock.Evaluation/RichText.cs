using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation;

/// <summary>
/// Text in a frame, made of runs that each have their own emphasis (ADR 0028). Line breaks are <c>\n</c> inside a
/// run's words. Compares by content, so a card whose text didn't change gives an equal text.
/// </summary>
public sealed record RichText(ValueList<TextRun> Runs)
{
    public static RichText Empty { get; } = new(default(ValueList<TextRun>));

    /// <summary>The words alone, without their emphasis.</summary>
    public string Plain => string.Concat(Runs.Select(r => r.Text));

    /// <summary>Words in the frame's own style.</summary>
    public static RichText Of(string words) => new([new TextRun(words, Emphasis.None)]);

    public override string ToString() => Plain;
}

/// <summary>
/// Words with one emphasis. A run can instead stand for a symbol (<see cref="Symbol"/>, ADR 0030): its text is then the
/// <c>{Name}</c> typed, kept for searching and for showing the card's words as text. A <c>{Name}</c> no symbol has is
/// <see cref="Unknown"/>: it shows as typed, flagged in the caution colour, never dropped.
/// </summary>
public sealed record TextRun(string Text, Emphasis Emphasis)
{
    public InlineSymbol? Symbol { get; init; }

    public bool Unknown { get; init; }
}

/// <summary>
/// A symbol to draw in a line of text: a picture from the project's assets (<see cref="Asset"/>), or a drawing
/// (<see cref="Drawing"/>, in the box from (0, 0) to <see cref="Width"/> × <see cref="Height"/>). In text it is
/// <see cref="Scale"/> times the text size tall, keeping its proportions, placed as <see cref="Placement"/> says, and
/// with <see cref="Tint"/> it takes the text's colour.
/// </summary>
public sealed record InlineSymbol(
    string Name, string? Asset, ValueList<DrawOp> Drawing, Length Width, Length Height, SymbolPlacement Placement, double Scale, bool Tint)
{
    /// <summary>Its width for each unit of height.</summary>
    public double Aspect => Width.Points / Height.Points;
}

/// <summary>
/// How a run differs from its frame's style. <see cref="Strong"/> sets it bold (black when the frame is already
/// bold); <see cref="Italic"/> swaps upright and italic, as typesetters do, so emphasis inside italic text stands
/// upright; <see cref="Strikethrough"/> draws a line through it.
/// </summary>
[Flags]
public enum Emphasis
{
    None = 0,
    Italic = 1,
    Strong = 2,
    Strikethrough = 4,
}
