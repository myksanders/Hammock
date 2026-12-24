using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Evaluation;

/// <summary>
/// Styles the glossary's keywords in one card's text and adds their reminder text (decision O, ADR 0031). One is made
/// for each card, and the card's paragraphs pass through it in reading order, so "after the first use" means the first
/// on the card.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>In paragraphs that look for keywords, a keyword's name or spelling is found as whole words, whatever the
/// capitals; where two could match, the longer wins ("First strike" before "First"). Only plain words are searched:
/// never a symbol, a flagged <c>{Name}</c>, a Markdown code span, or another keyword or reminder.</item>
/// <item>A <c>{Name}</c> that no symbol has but a keyword does shows as that keyword, braces dropped, in any paragraph:
/// the braces ask for it.</item>
/// <item>The keyword keeps the emphasis typed around it and takes its own style on top. Its reminder follows in
/// brackets, in the glossary's reminder style, read as card data is (Markdown and symbols), unless the template turns
/// reminders off, or the card's own words already explain it in brackets there: a card never explains it twice.</item>
/// </list>
/// </remarks>
public sealed class KeywordStyler
{
    // What finds a glossary's words, made once per glossary: a project's list is the same object until it is edited, and
    // every card drawn in between shares it.
    private static readonly ConditionalWeakTable<IReadOnlyList<Keyword>, Finder> Finders = [];

    private readonly Regex? _pattern;
    private readonly IReadOnlyDictionary<string, Keyword> _byWord;
    private readonly Dictionary<KeywordId, CharacterStyle> _styles = [];
    private readonly CharacterStyle _reminderStyle;
    private readonly bool _reminders;
    private readonly Func<string, InlineSymbol?>? _symbols;
    private readonly HashSet<KeywordId> _reminded = [];

    /// <param name="keywords">The glossary.</param>
    /// <param name="reminderStyle">How reminder text looks.</param>
    /// <param name="reminders">Whether the template shows reminder text at all.</param>
    /// <param name="resolve">Turns a swatch into its colour.</param>
    /// <param name="symbols">The symbols reminder text may show, as card data finds them.</param>
    public KeywordStyler(
        IReadOnlyList<Keyword> keywords, CharacterStyle reminderStyle, bool reminders, Func<Colour, Colour> resolve, Func<string, InlineSymbol?>? symbols)
    {
        ArgumentNullException.ThrowIfNull(keywords);
        ArgumentNullException.ThrowIfNull(reminderStyle);
        ArgumentNullException.ThrowIfNull(resolve);
        foreach (var keyword in keywords)
        {
            _styles[keyword.Id] = keyword.Style.MapColours(resolve);
        }

        var finder = Finders.GetValue(keywords, k => new Finder(k));
        (_pattern, _byWord) = (finder.Pattern, finder.ByWord);
        _reminderStyle = reminderStyle.MapColours(resolve);
        _reminders = reminders;
        _symbols = symbols;
    }

    /// <summary>Whether there are keywords to find at all.</summary>
    public bool IsEmpty => _byWord.Count == 0;

    /// <summary>
    /// The runs with keywords styled and reminders added. <paramref name="findWords"/> is the paragraph's choice to look
    /// for keywords among its words; a keyword in braces is shown either way.
    /// </summary>
    public RichText Apply(RichText text, bool findWords)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (IsEmpty)
        {
            return text;
        }

        var runs = new List<TextRun>();
        var changed = false;
        for (var i = 0; i < text.Runs.Count; i++)
        {
            var run = text.Runs[i];
            var after = i + 1 < text.Runs.Count && text.Runs[i + 1] is { IsWords: true } next ? next.Text : string.Empty;
            if (run.Unknown && Braced(run.Text) is { } inner && _byWord.TryGetValue(Spaced(inner), out var named))
            {
                Styled(runs, named, new TextRun(inner, run.Emphasis), IsExplained(after));
                changed = true;
            }
            else if (findWords && run.IsWords && !run.Verbatim && run.Style is null && _pattern is not null)
            {
                changed |= Words(runs, run, after);
            }
            else
            {
                TextRun.Append(runs, run);
            }
        }

        return changed ? new RichText([.. runs]) : text;
    }

    // The run's words, each keyword in them styled; whether there was one.
    private bool Words(List<TextRun> runs, TextRun run, string after)
    {
        var from = 0;
        var found = false;
        foreach (Match match in _pattern!.Matches(run.Text))
        {
            if (!_byWord.TryGetValue(Spaced(match.Value), out var keyword))
            {
                continue;
            }

            TextRun.Append(runs, run with { Text = run.Text[from..match.Index] });
            from = match.Index + match.Length;
            Styled(runs, keyword, run with { Text = match.Value }, IsExplained(string.IsNullOrWhiteSpace(run.Text[from..]) ? after : run.Text[from..]));
            found = true;
        }

        TextRun.Append(runs, found ? run with { Text = run.Text[from..] } : run);
        return found;
    }

    // Whether what follows a keyword is a reminder typed on the card itself: brackets with a few words in them.
    private static bool IsExplained(string after)
    {
        var text = after.AsSpan().TrimStart();
        if (text.IsEmpty || text[0] != '(')
        {
            return false;
        }

        var end = text.IndexOf(')');
        return (end < 0 ? text : text[..end]).Count(' ') >= 2;
    }

    // The keyword in its style, then its reminder when it is due and the card doesn't give it itself.
    private void Styled(List<TextRun> runs, Keyword keyword, TextRun words, bool explained)
    {
        TextRun.Append(runs, words with { Style = _styles[keyword.Id] });
        var due = keyword.ShowReminder switch
        {
            ReminderUse.EveryUse => true,
            ReminderUse.FirstUse => _reminded.Add(keyword.Id),
            _ => false,
        };
        if (!_reminders || !due || explained || string.IsNullOrWhiteSpace(keyword.Reminder))
        {
            return;
        }

        TextRun.Append(runs, new TextRun(" (", Emphasis.None) { Style = _reminderStyle });
        foreach (var run in CardMarkdown.Read(keyword.Reminder.Trim(), _symbols))
        {
            TextRun.Append(runs, run with { Style = _reminderStyle });
        }

        TextRun.Append(runs, new TextRun(")", Emphasis.None) { Style = _reminderStyle });
    }

    /// <summary>Every way the glossary's keywords are written, and a pattern that finds them as whole words.</summary>
    private sealed class Finder
    {
        public Finder(IReadOnlyList<Keyword> keywords)
        {
            var byWord = new Dictionary<string, Keyword>(StringComparer.OrdinalIgnoreCase);
            foreach (var keyword in keywords)
            {
                foreach (var word in keyword.Words.Where(Keyword.IsValidWord))
                {
                    byWord.TryAdd(Spaced(word), keyword);
                }
            }

            ByWord = byWord;
            if (byWord.Count > 0)
            {
                // Longest first, as a regular expression takes the first alternative that matches. A space in a keyword
                // matches any run of spaces or a line break, as text wraps.
                var alternatives = byWord.Keys
                    .OrderByDescending(w => w.Length)
                    .ThenBy(w => w, StringComparer.Ordinal)
                    .Select(w => Regex.Escape(w).Replace("\\ ", "\\s+", StringComparison.Ordinal));
                Pattern = new Regex(
                    $"(?<![\\p{{L}}\\p{{N}}_])(?:{string.Join('|', alternatives)})(?![\\p{{L}}\\p{{N}}_])",
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant,
                    TimeSpan.FromSeconds(1));
            }
        }

        public IReadOnlyDictionary<string, Keyword> ByWord { get; }

        public Regex? Pattern { get; }
    }

    // "{ Flying }" → "Flying".
    private static string? Braced(string text) =>
        text.Length > 2 && text[0] == '{' && text[^1] == '}' ? text[1..^1].Trim() : null;

    // Words with each run of spaces as one space, as matched text and keywords are compared.
    private static string Spaced(string words) => string.Join(' ', words.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}
