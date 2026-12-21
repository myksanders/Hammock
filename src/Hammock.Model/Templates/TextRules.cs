using System.Text.RegularExpressions;

namespace Hammock.Model.Templates;

/// <summary>
/// A pattern rule (ADR 0032), like InDesign's GREP styles: wherever its <see cref="Pattern"/>, a regular expression, finds
/// words in rules text, they take its <see cref="Style"/>. The project's rules apply in their order, a later one's style
/// on top of an earlier one's, after keywords; each applies on the templates it names, or on all of them.
/// </summary>
/// <param name="Name">What the rule is for, as the panel lists it: "Text in brackets in italic".</param>
/// <param name="Pattern">.NET regular expression syntax (much like InDesign's GREP and Python's <c>re</c>).</param>
public sealed record TextRule(TextRuleId Id, string Name, string Pattern, CharacterStyle Style)
{
    /// <summary>Whether capitals are ignored when matching.</summary>
    public bool IgnoreCase { get; init; }

    /// <summary>Whether it applies. A rule switched off is kept, but styles nothing.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>
    /// The templates it applies on, or null for every template (new ones too). A list that loses its last template, when
    /// that template is deleted, applies on none.
    /// </summary>
    public ValueList<TemplateId>? Templates { get; init; }

    public static TextRule Create(string name, string pattern, CharacterStyle style) => new(TextRuleId.New(), name, pattern, style);

    /// <summary>Whether it applies on cards drawn with <paramref name="template"/>.</summary>
    public bool AppliesTo(TemplateId template) => Enabled && (Templates is not { } chosen || chosen.Contains(template));

    /// <summary>
    /// Why <paramref name="pattern"/> can't be used, or null when it can. An empty pattern, or one that matches the empty
    /// text (as <c>x*</c> does), would style nothing, so it can't either.
    /// </summary>
    public static PatternProblem? Check(string pattern, bool ignoreCase = false)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return new(PatternProblemKind.Empty, null);
        }

        try
        {
            var regex = new Regex(pattern, Options(ignoreCase), TimeSpan.FromMilliseconds(250));
            return regex.IsMatch(string.Empty) ? new(PatternProblemKind.MatchesNothing, null) : null;
        }
        catch (RegexParseException e)
        {
            return new(PatternProblemKind.Unreadable, e.Offset);
        }
        catch (ArgumentException)
        {
            return new(PatternProblemKind.Unreadable, null);
        }
        catch (RegexMatchTimeoutException)
        {
            return new(PatternProblemKind.TooSlow, null);
        }
    }

    /// <summary>The pattern as used to match, or null when it can't be (see <see cref="Check"/>).</summary>
    public Regex? Compile() =>
        Check(Pattern, IgnoreCase) is null ? new Regex(Pattern, Options(IgnoreCase), TimeSpan.FromSeconds(1)) : null;

    /// <summary>How rules' patterns are read: culture-free, capitals ignored when asked.</summary>
    public static RegexOptions Options(bool ignoreCase) =>
        RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None);
}

public enum PatternProblemKind
{
    /// <summary>There is no pattern.</summary>
    Empty,

    /// <summary>It isn't a regular expression .NET can read.</summary>
    Unreadable,

    /// <summary>It matches the empty text, so it would mark no words.</summary>
    MatchesNothing,

    /// <summary>It took too long to try.</summary>
    TooSlow,
}

/// <summary>Why a pattern can't be used, and where in it the trouble starts when that is known.</summary>
public sealed record PatternProblem(PatternProblemKind Kind, int? Offset);
