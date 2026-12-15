using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Hammock.Spikes.TextLayout.Text;

/// <summary>Inputs every rule may consult.</summary>
public sealed class RuleContext
{
    public required IReadOnlyCollection<string> CardNames { get; init; }
    public required IReadOnlyCollection<string> Keywords { get; init; }
    public required IReadOnlyDictionary<string, string> SymbolTokens { get; init; }
    public required ISet<string> KnownSymbols { get; init; }
    public List<Diagnostic> Diagnostics { get; } = [];
}

/// <summary>A Text Rule transforms a list of inlines into a new list. Rules run in order.</summary>
public interface ITextRule
{
    string Name { get; }
    IReadOnlyList<Inline> Apply(IReadOnlyList<Inline> inlines, RuleContext context);
}

/// <summary>
/// Base for rules that match a regex inside unlocked text and replace each match with new inlines.
/// This is the "for each occurrence of X, do Y" building block the node graph will later expose.
/// </summary>
public abstract partial class RegexRule : ITextRule
{
    protected abstract Regex Pattern { get; }
    public abstract string Name { get; }

    protected abstract IEnumerable<Inline> Replace(Match match, CharStyle baseStyle, RuleContext context);

    public IReadOnlyList<Inline> Apply(IReadOnlyList<Inline> inlines, RuleContext context)
    {
        var result = new List<Inline>(inlines.Count);
        foreach (var inline in inlines)
        {
            if (inline is not TextInline text || text.Style.IsLocked)
            {
                result.Add(inline);
                continue;
            }

            var last = 0;
            foreach (Match m in Pattern.Matches(text.Text))
            {
                if (m.Index > last)
                {
                    result.Add(text with { Text = text.Text[last..m.Index] });
                }

                result.AddRange(Replace(m, text.Style, context));
                last = m.Index + m.Length;
            }

            if (last < text.Text.Length)
            {
                result.Add(text with { Text = text.Text[last..] });
            }
        }

        return result;
    }
}

/// <summary>Trim and collapse runs of spaces (the sheet has plenty of stray whitespace).</summary>
public sealed partial class NormalizeWhitespaceRule : ITextRule
{
    public string Name => "Normalize whitespace";

    [GeneratedRegex(@"[ \t]{2,}")]
    private static partial Regex Spaces();

    public IReadOnlyList<Inline> Apply(IReadOnlyList<Inline> inlines, RuleContext context) =>
        inlines.Select(i => i is TextInline t ? t with { Text = Spaces().Replace(t.Text, " ") } : i).ToList();
}

/// <summary>Text in parentheses that reads like words becomes italic reminder text.</summary>
public sealed partial class ReminderTextRule : RegexRule
{
    public override string Name => "Reminder text in parentheses → italic";

    [GeneratedRegex(@"\([^()]*\p{L}{3,}[^()]*\)")]
    private static partial Regex Rx();

    protected override Regex Pattern => Rx();

    protected override IEnumerable<Inline> Replace(Match match, CharStyle baseStyle, RuleContext context)
    {
        yield return new TextInline(match.Value, baseStyle with { Role = TextRole.Reminder, Italic = true });
    }
}

/// <summary>Design-time placeholders: (x), ( x ), (x ), a lone X → the placeholder symbol.</summary>
public sealed partial class PlaceholderRule : RegexRule
{
    public override string Name => "Placeholder X → symbol";

    [GeneratedRegex(@"\(\s*[xX]\s*\)|(?<![\p{L}\p{N}])[xX](?![\p{L}\p{N}])")]
    private static partial Regex Rx();

    protected override Regex Pattern => Rx();

    protected override IEnumerable<Inline> Replace(Match match, CharStyle baseStyle, RuleContext context)
    {
        yield return new SymbolInline("placeholder", baseStyle);
    }
}

/// <summary>Tokens such as ATK or {Flying} → inline symbols from the symbol library.</summary>
public sealed partial class SymbolRule : RegexRule
{
    public override string Name => "Symbol tokens → inline graphics";

    [GeneratedRegex(@"\{([^{}]+)\}|\b(ATK|REP|DMG)\b")]
    private static partial Regex Rx();

    protected override Regex Pattern => Rx();

    protected override IEnumerable<Inline> Replace(Match match, CharStyle baseStyle, RuleContext context)
    {
        var token = match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value;
        if (context.SymbolTokens.TryGetValue(token, out var id) && context.KnownSymbols.Contains(id))
        {
            yield return new SymbolInline(id, baseStyle);
        }
        else
        {
            context.Diagnostics.Add(new Diagnostic("warning", $"Unknown symbol '{match.Value}'"));
            yield return new TextInline(match.Value, baseStyle);
        }
    }
}

/// <summary>Glossary keywords → bold, wherever they appear as whole words.</summary>
public sealed class KeywordRule : ITextRule
{
    public string Name => "Keywords → bold";

    public IReadOnlyList<Inline> Apply(IReadOnlyList<Inline> inlines, RuleContext context)
    {
        if (context.Keywords.Count == 0)
        {
            return inlines;
        }

        var alternation = string.Join('|', context.Keywords.OrderByDescending(k => k.Length).Select(Regex.Escape));
        var rule = new DelegateRegexRule(
            Name,
            new Regex($@"(?<![\p{{L}}])({alternation})(?![\p{{L}}])", RegexOptions.CultureInvariant),
            (m, style) => [new TextInline(m.Value, style with { Role = TextRole.Keyword, Bold = true })]);
        return rule.Apply(inlines, context);
    }

    private sealed class DelegateRegexRule(string name, Regex rx, Func<Match, CharStyle, IEnumerable<Inline>> replace) : RegexRule
    {
        public override string Name => name;
        protected override Regex Pattern => rx;
        protected override IEnumerable<Inline> Replace(Match match, CharStyle baseStyle, RuleContext context) => replace(match, baseStyle);
    }
}

/// <summary>
/// "Quoted names" that match another card → small caps reference; no match → flagged as broken,
/// with the closest card name suggested. Lists like "A, B, and C" are split into separate references.
/// </summary>
public sealed partial class CardReferenceRule : RegexRule
{
    public override string Name => "Quoted card names → references";

    [GeneratedRegex("[\"“”]([^\"“”]+)[\"“”]")]
    private static partial Regex Rx();

    [GeneratedRegex(@"(,\s*and\s+|,\s*|\s+and\s+)")]
    private static partial Regex ListSeparators();

    protected override Regex Pattern => Rx();

    protected override IEnumerable<Inline> Replace(Match match, CharStyle baseStyle, RuleContext context)
    {
        var body = match.Groups[1].Value;
        var parts = ListSeparators().Split(body);
        var result = new List<Inline> { new TextInline("“", baseStyle) };
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            if (i % 2 == 1)
            {
                result.Add(new TextInline(part, baseStyle)); // a separator kept as plain text
                continue;
            }

            result.Add(Classify(part, baseStyle, context));
        }

        result.Add(new TextInline("”", baseStyle));
        return result;
    }

    private static TextInline Classify(string name, CharStyle baseStyle, RuleContext context)
    {
        if (context.Keywords.Any(k => string.Equals(k, name.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return new TextInline(name, baseStyle with { Role = TextRole.Keyword, Bold = true });
        }

        var key = Key(name);
        var exact = context.CardNames.FirstOrDefault(n => n.Trim() == name.Trim());
        if (exact is not null)
        {
            return new TextInline(name, baseStyle with { Role = TextRole.CardReference, SmallCaps = true });
        }

        var loose = context.CardNames.FirstOrDefault(n => Key(n) == key);
        var suggestion = loose ?? context.CardNames.MinBy(n => Levenshtein(Key(n), key));
        context.Diagnostics.Add(new Diagnostic(
            "error",
            loose is not null
                ? $"Card reference “{name}” doesn't exactly match “{loose.Trim()}” (case or punctuation differs)"
                : $"Card reference “{name}” matches no card (closest: “{suggestion?.Trim()}”)"));
        return new TextInline(name, baseStyle with { Role = TextRole.BrokenCardReference, SmallCaps = true });
    }

    private static string Key(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.Normalize(NormalizationForm.FormKD))
        {
            if (char.IsLetterOrDigit(c))
            {
                sb.Append(char.ToLower(c, CultureInfo.InvariantCulture));
            }
        }

        return sb.ToString();
    }

    private static int Levenshtein(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (var i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (var j = 0; j <= b.Length; j++) d[0, j] = j;
        for (var i = 1; i <= a.Length; i++)
        {
            for (var j = 1; j <= b.Length; j++)
            {
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
            }
        }

        return d[a.Length, b.Length];
    }
}

/// <summary>The ordered rule set used for rules text in this spike.</summary>
public static class TextRulePipeline
{
    public static IReadOnlyList<ITextRule> Default { get; } =
    [
        new NormalizeWhitespaceRule(),
        new ReminderTextRule(),
        new PlaceholderRule(),
        new SymbolRule(),
        new KeywordRule(),
        new CardReferenceRule(),
    ];

    public static IReadOnlyList<Inline> Run(string text, IReadOnlyList<ITextRule> rules, RuleContext context)
    {
        IReadOnlyList<Inline> inlines = [new TextInline(text.Trim(), CharStyle.Body)];
        foreach (var rule in rules)
        {
            inlines = rule.Apply(inlines, context);
        }

        return inlines.Where(i => i is not TextInline { Text.Length: 0 }).ToList();
    }
}
