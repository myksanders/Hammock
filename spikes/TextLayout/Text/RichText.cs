namespace Hammock.Spikes.TextLayout.Text;

/// <summary>What a run of text *is*, decided by Text Rules. Rendering styles derive from the role.</summary>
public enum TextRole
{
    Body,
    Reminder,
    Keyword,
    CardReference,
    BrokenCardReference,
    Flavor,
    Attribution,
}

/// <summary>Character-level styling after rules have run.</summary>
public readonly record struct CharStyle(TextRole Role, bool Bold, bool Italic, bool SmallCaps)
{
    public static CharStyle Body { get; } = new(TextRole.Body, false, false, false);

    /// <summary>Roles that later rules must not re-process (they are already "claimed").</summary>
    public bool IsLocked => Role is TextRole.Keyword or TextRole.CardReference or TextRole.BrokenCardReference;
}

/// <summary>One piece of a paragraph: either text or an inline symbol.</summary>
public abstract record Inline(CharStyle Style);

public sealed record TextInline(string Text, CharStyle Style) : Inline(Style);

public sealed record SymbolInline(string SymbolId, CharStyle Style) : Inline(Style);

public enum ParagraphAlign
{
    Start,
    End,
}

public sealed record RichParagraph(IReadOnlyList<Inline> Inlines, ParagraphAlign Align = ParagraphAlign.Start, bool RuleAbove = false);

/// <summary>Something a rule noticed that the designer should know about (feeds a future Problems panel).</summary>
public sealed record Diagnostic(string Severity, string Message);
