using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>When a keyword's reminder text follows it on a card (decision O, ADR 0031).</summary>
public enum ReminderUse
{
    /// <summary>The keyword is styled, never explained.</summary>
    Never,

    /// <summary>After its first use on a card only; later uses on the same card are styled without it.</summary>
    FirstUse,

    /// <summary>After every use.</summary>
    EveryUse,
}

/// <summary>
/// How some words differ from the paragraph they are in (ADR 0031): what is set here replaces the paragraph's, what is
/// null keeps it. Emphasis typed in card data (<c>**bold**</c>, <c>*italic*</c>) still applies on top, as it does to
/// the paragraph's own words.
/// </summary>
/// <param name="FontFamily">Another family, or null for the paragraph's.</param>
/// <param name="Weight">100 thin to 900 black, or null for the paragraph's.</param>
/// <param name="Italic">True for italic, false for upright, null for the paragraph's.</param>
/// <param name="Colour">Another colour, or null for the paragraph's.</param>
public sealed record CharacterStyle(string? FontFamily = null, int? Weight = null, bool? Italic = null, Colour? Colour = null)
{
    /// <summary>This style laid over <paramref name="below"/>: what this one sets wins, the rest comes from below.</summary>
    public CharacterStyle Over(CharacterStyle? below) =>
        below is null ? this : new(FontFamily ?? below.FontFamily, Weight ?? below.Weight, Italic ?? below.Italic, Colour ?? below.Colour);

    /// <summary>Changes nothing.</summary>
    public static CharacterStyle None { get; } = new();

    /// <summary>Bold, as keywords start out.</summary>
    public static CharacterStyle Bold { get; } = new(Weight: TextStyle.Bold);

    /// <summary>Italic, as reminder text starts out.</summary>
    public static CharacterStyle ItalicText { get; } = new(Italic: true);

    /// <summary>The colours in it, mapped (e.g. swatches resolved to what they are).</summary>
    public CharacterStyle MapColours(Func<Colour, Colour> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return Colour is { } colour && map(colour) is var mapped && !Equals(mapped, colour) ? this with { Colour = mapped } : this;
    }
}

/// <summary>
/// A word of the game's rules that card text styles by itself wherever a paragraph looks for keywords (ADR 0031), and
/// may follow with its reminder text: "Flying (This can't be blocked except by Flying or Reach.)". It is found by its
/// <see cref="Name"/> or any of its <see cref="Spellings"/>, as whole words, whatever the capitals.
/// </summary>
public sealed record Keyword(KeywordId Id, string Name, CharacterStyle Style)
{
    /// <summary>Other ways the cards write it ("flies", "First-strike"); the name itself needn't be here.</summary>
    public ValueList<string> Spellings { get; init; } = [];

    /// <summary>
    /// What the keyword means, written as card data is (Markdown and <c>{Symbols}</c>), without brackets: Hammock puts it
    /// in brackets after the keyword, in the glossary's reminder style. Empty for none.
    /// </summary>
    public string Reminder { get; init; } = string.Empty;

    /// <summary>When the reminder follows the keyword.</summary>
    public ReminderUse ShowReminder { get; init; } = ReminderUse.FirstUse;

    /// <summary>A new keyword, bold, with no reminder yet.</summary>
    public static Keyword Create(string name) => new(KeywordId.New(), name, CharacterStyle.Bold);

    /// <summary>The name, then the other spellings: every way card text may write it.</summary>
    public IEnumerable<string> Words => Spellings.Prepend(Name);

    /// <summary>
    /// Whether <paramref name="word"/> can be a keyword's name or spelling: some words on one line, without braces
    /// (which name symbols) and without spaces around them.
    /// </summary>
    public static bool IsValidWord(string word) =>
        !string.IsNullOrWhiteSpace(word) && word == word.Trim() && word.IndexOfAny(['{', '}', '\n', '\r', '\t']) < 0;
}
