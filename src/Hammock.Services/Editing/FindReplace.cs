using System.Text.RegularExpressions;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Editing;

/// <summary>What to find and what to put in its place (Phase 3 step 7).</summary>
/// <param name="Find">The words to find; with <paramref name="UsePattern"/>, a regular expression as in text rules.</param>
/// <param name="Replace">What goes in their place; with a pattern, <c>$1</c> and the like reuse what was found.</param>
/// <param name="MatchCase">Whether capitals must match.</param>
/// <param name="WholeWord">Whether only whole words match: "art" doesn't find "start".</param>
/// <param name="UsePattern">Whether <paramref name="Find"/> is a regular expression.</param>
public sealed record FindOptions(string Find, string Replace, bool MatchCase = false, bool WholeWord = false, bool UsePattern = false);

/// <summary>One field of one card that would change: what it holds, what it would hold, and how many matches.</summary>
public sealed record TextChange(CardId Card, FieldId Field, string Before, string After, int Matches);

/// <summary>
/// Finds and replaces words in cards' text fields. Only text and multi-line text fields are searched: numbers, choices and
/// yes/no values have their own editors, and a choice is renamed everywhere at once in the fields editor.
/// </summary>
public static class FindReplace
{
    /// <summary>How long one field's text may take to search before the pattern is called too slow.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(1);

    /// <summary>Why <paramref name="options"/> can't be used, or null. Plain words are always fine once there are some.</summary>
    public static PatternProblem? Check(FindOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrEmpty(options.Find))
        {
            return new(PatternProblemKind.Empty, null);
        }

        return options.UsePattern ? TextRule.Check(options.Find, !options.MatchCase) : null;
    }

    /// <summary>Whether a field's values can be searched and replaced.</summary>
    public static bool CanSearch(FieldDef field)
    {
        ArgumentNullException.ThrowIfNull(field);
        return field.Type is FieldType.Text or FieldType.MultilineText;
    }

    /// <summary>
    /// Every change replacing would make in <paramref name="fields"/> of <paramref name="cards"/>, in the cards' order
    /// then the fields' order. Empty when the options can't be used (see <see cref="Check"/>). A pattern that takes too
    /// long on some text throws <see cref="RegexMatchTimeoutException"/>.
    /// </summary>
    public static IReadOnlyList<TextChange> Changes(
        Project project, IEnumerable<CardId> cards, IReadOnlyList<FieldId> fields, FindOptions options, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(fields);
        if (Regex(options) is not { } regex)
        {
            return [];
        }

        var searched = fields.Where(f => project.Schema.Find(f) is { } def && CanSearch(def)).ToList();
        var replacement = Replacement(options);
        var changes = new List<TextChange>();
        foreach (var id in cards)
        {
            cancel.ThrowIfCancellationRequested();
            if (!project.Cards.TryGetValue(id, out var card))
            {
                continue;
            }

            foreach (var field in searched)
            {
                if (card.Get(field) is not TextValue { Text: var before })
                {
                    continue;
                }

                var matches = regex.Count(before);
                if (matches == 0)
                {
                    continue;
                }

                var after = regex.Replace(before, replacement);
                if (after != before)
                {
                    changes.Add(new TextChange(id, field, before, after, matches));
                }
            }
        }

        return changes;
    }

    /// <summary>
    /// Where the first match in <paramref name="text"/> starts and how long it is, for showing it in context; null when
    /// there is none.
    /// </summary>
    public static (int Start, int Length)? FirstMatch(string text, FindOptions options)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Regex(options)?.Match(text) is { Success: true } m ? (m.Index, m.Length) : null;
    }

    // The find text as one regular expression: escaped when it's plain words, held to whole words when asked.
    private static Regex? Regex(FindOptions options)
    {
        if (Check(options) is not null)
        {
            return null;
        }

        var pattern = options.UsePattern ? $"(?:{options.Find})" : System.Text.RegularExpressions.Regex.Escape(options.Find);
        if (options.WholeWord)
        {
            pattern = $@"(?<!\w){pattern}(?!\w)";
        }

        return new Regex(pattern, TextRule.Options(!options.MatchCase), Limit);
    }

    // Plain replacement words are taken as they are: a "$" in them is a dollar sign, not a reference to what was found.
    private static string Replacement(FindOptions options) =>
        options.UsePattern ? options.Replace : options.Replace.Replace("$", "$$", StringComparison.Ordinal);
}
