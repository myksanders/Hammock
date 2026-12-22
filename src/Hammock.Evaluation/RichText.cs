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

    /// <summary>
    /// How the words differ from their paragraph: a keyword's look, or the reminder text's (ADR 0031), its colours already
    /// resolved. Null for the paragraph's own look.
    /// </summary>
    public CharacterStyle? Style { get; init; }

    /// <summary>Words from a Markdown code span: shown as typed, and never searched for keywords (ADR 0031).</summary>
    public bool Verbatim { get; init; }

    /// <summary>
    /// Where a new paragraph of a field's value starts (decision S, ADR 0035), and whether it is a bullet. Such a run holds
    /// only a line end, so the text still reads line by line; the evaluator splits the paragraph there.
    /// </summary>
    public ParagraphMark? Mark { get; init; }

    /// <summary>Whether it is words (not a symbol, a flagged <c>{Name}</c> or a paragraph mark), which may join the words beside them.</summary>
    public bool IsWords => Symbol is null && !Unknown && Mark is null;

    /// <summary>The start of a new paragraph, a plain one or a bullet.</summary>
    public static TextRun Paragraph(ParagraphMark mark) => new("\n", Emphasis.None) { Mark = mark };

    /// <summary>
    /// Adds <paramref name="run"/> to <paramref name="runs"/>, joined to the last run when both are words that look alike,
    /// so text built in pieces compares equal to text built at once. Empty words add nothing.
    /// </summary>
    public static void Append(List<TextRun> runs, TextRun run)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(run);
        if (run.Text.Length == 0)
        {
            return;
        }

        if (runs.Count > 0 && runs[^1] is var last && last.IsWords && run.IsWords
            && last.Emphasis == run.Emphasis && last.Verbatim == run.Verbatim && Equals(last.Style, run.Style))
        {
            runs[^1] = last with { Text = last.Text + run.Text };
        }
        else
        {
            runs.Add(run);
        }
    }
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

/// <summary>How a paragraph of a field's value starts: as a paragraph, or as a bullet (a Markdown list item).</summary>
public enum ParagraphMark
{
    Paragraph,
    Bullet,
}
