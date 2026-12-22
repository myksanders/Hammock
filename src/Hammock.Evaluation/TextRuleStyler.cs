using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Evaluation;

/// <summary>
/// Styles the words a project's text rules find (ADR 0032), after keywords, in paragraphs of rules text.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>A pattern is matched against the paragraph's words as one text, so it may span emphasis and keywords. A symbol,
/// a flagged <c>{Name}</c> and a Markdown code span each stand in it as one object replacement character (U+FFFC): a
/// pattern for words or numbers stops there, though one such as <c>[^)]*</c> may step over it.</item>
/// <item>Rules apply in the project's order, each laid over the ones before it, and over a keyword's or reminder's own
/// look. A symbol inside a match takes its colour when the symbol is tinted; code spans and flagged names never change.</item>
/// <item>A rule whose pattern can't be used, or that takes too long on a text, styles nothing there.</item>
/// </list>
/// </remarks>
public sealed class TextRuleStyler
{
    /// <summary>What stands for a symbol, a flagged name or a code span in the text a pattern sees.</summary>
    public const char Stand = '\uFFFC';

    // Each rule list's patterns, read once: a project's list is the same object until it is edited.
    private static readonly ConditionalWeakTable<IReadOnlyList<TextRule>, Dictionary<TextRuleId, Regex?>> Compiled = [];

    private readonly (TextRuleId Id, Regex Pattern, CharacterStyle Style)[] _rules;
    private readonly ISet<TextRuleId>? _matched;

    /// <param name="rules">The project's rules, in order.</param>
    /// <param name="template">The template the card is drawn with; only rules for it apply.</param>
    /// <param name="resolve">Turns a swatch into its colour.</param>
    /// <param name="matched">Collects the rules that find something, for counting the cards each touches.</param>
    public TextRuleStyler(IReadOnlyList<TextRule> rules, TemplateId template, Func<Colour, Colour> resolve, ISet<TextRuleId>? matched = null)
    {
        ArgumentNullException.ThrowIfNull(rules);
        ArgumentNullException.ThrowIfNull(resolve);
        var patterns = Compiled.GetValue(rules, r => r.ToDictionary(x => x.Id, x => x.Compile()));
        _rules = [.. rules
            .Where(r => r.AppliesTo(template) && patterns.GetValueOrDefault(r.Id) is not null)
            .Select(r => (r.Id, patterns[r.Id]!, r.Style.MapColours(resolve)))];
        _matched = matched;
    }

    /// <summary>Whether no rule applies on the template.</summary>
    public bool IsEmpty => _rules.Length == 0;

    /// <summary>The runs with the rules' matches styled.</summary>
    public RichText Apply(RichText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (IsEmpty || text.Runs.IsEmpty)
        {
            return text;
        }

        // The text a pattern sees, and where each run starts in it.
        var seen = new StringBuilder();
        var starts = new int[text.Runs.Count];
        for (var i = 0; i < text.Runs.Count; i++)
        {
            starts[i] = seen.Length;
            var run = text.Runs[i];
            if (Styleable(run) && run.Symbol is null)
            {
                seen.Append(run.Text);
            }
            else
            {
                // A new paragraph reads as a line end, so a pattern for one line stops there.
                seen.Append(run.Mark is null ? Stand : '\n');
            }
        }

        var plain = seen.ToString();
        var looks = new CharacterStyle?[plain.Length];
        var found = false;
        foreach (var (id, pattern, style) in _rules)
        {
            if (Matches(pattern, plain) is not { Count: > 0 } matches)
            {
                continue;
            }

            _matched?.Add(id);
            found = true;
            foreach (var (index, length) in matches)
            {
                for (var at = index; at < index + length; at++)
                {
                    looks[at] = style.Over(looks[at]);
                }
            }
        }

        if (!found)
        {
            return text;
        }

        var runs = new List<TextRun>();
        for (var i = 0; i < text.Runs.Count; i++)
        {
            var run = text.Runs[i];
            if (!Styleable(run))
            {
                TextRun.Append(runs, run);
            }
            else if (run.Symbol is not null)
            {
                TextRun.Append(runs, looks[starts[i]] is { } look ? run with { Style = look.Over(run.Style) } : run);
            }
            else
            {
                // Split where the look changes.
                var from = 0;
                for (var at = 1; at <= run.Text.Length; at++)
                {
                    if (at == run.Text.Length || !Equals(looks[starts[i] + at], looks[starts[i] + from]))
                    {
                        var piece = run with { Text = run.Text[from..at] };
                        TextRun.Append(runs, looks[starts[i] + from] is { } look ? piece with { Style = look.Over(run.Style) } : piece);
                        from = at;
                    }
                }
            }
        }

        return new RichText([.. runs]);
    }

    // Symbols and words may be styled; a flagged name, a code span or a paragraph mark never is.
    private static bool Styleable(TextRun run) => !run.Unknown && !run.Verbatim && run.Mark is null;

    // Where the pattern matches, empty matches left out; none when it takes too long.
    private static List<(int Index, int Length)>? Matches(Regex pattern, string text)
    {
        try
        {
            return [.. pattern.Matches(text).Where(m => m.Length > 0).Select(m => (m.Index, m.Length))];
        }
        catch (RegexMatchTimeoutException)
        {
            return null;
        }
    }
}
