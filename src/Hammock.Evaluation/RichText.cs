using Hammock.Model;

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

/// <summary>Words with one emphasis.</summary>
public sealed record TextRun(string Text, Emphasis Emphasis);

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
