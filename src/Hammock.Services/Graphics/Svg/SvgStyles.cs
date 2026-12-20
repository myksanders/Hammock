using System.Text.RegularExpressions;
using System.Xml.Linq;
using Hammock.Model.Templates;

namespace Hammock.Services.Graphics.Svg;

/// <summary>
/// The properties an element ends up with after inheritance: what it's painted with and how its outline looks.
/// Lengths are in the element's own user units.
/// </summary>
internal sealed record SvgStyle(
    SvgPaint Fill, double FillOpacity, FillRule FillRule,
    SvgPaint Stroke, double StrokeWidth, double StrokeOpacity, LineJoin Join, LineCap Cap, IReadOnlyList<double> Dashes,
    ColourPaint Colour, bool Visible, FillRule ClipRule)
{
    /// <summary>What an element has before it inherits anything: a black fill and no outline.</summary>
    public static SvgStyle Initial { get; } = new(
        new ColourPaint(RgbColour.Black), 1, FillRule.NonZero,
        SvgPaint.None, 1, 1, LineJoin.Miter, LineCap.Butt, [],
        new ColourPaint(RgbColour.Black), true, FillRule.NonZero);

    /// <summary>This style, as inherited by an element that declares <paramref name="own"/>.</summary>
    public SvgStyle With(IReadOnlyDictionary<string, string> own, double percentOf)
    {
        var style = this;
        foreach (var (property, raw) in own)
        {
            var value = raw.Trim();
            if (value.Equals("inherit", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            style = property switch
            {
                "fill" => SvgColours.Paint(value) is { } fill ? style with { Fill = fill } : style,
                "stroke" => SvgColours.Paint(value) is { } stroke ? style with { Stroke = stroke } : style,
                "color" => SvgColours.Colour(value) is { } colour ? style with { Colour = colour } : style,
                "fill-opacity" => Opacity(value) is { } o ? style with { FillOpacity = o } : style,
                "stroke-opacity" => Opacity(value) is { } o ? style with { StrokeOpacity = o } : style,
                "fill-rule" => style with { FillRule = Rule(value) },
                "clip-rule" => style with { ClipRule = Rule(value) },
                "stroke-width" => SvgLengths.Parse(value, percentOf) is { } w and >= 0 ? style with { StrokeWidth = w } : style,
                "stroke-linejoin" => style with { Join = value switch { "round" => LineJoin.Round, "bevel" => LineJoin.Bevel, _ => LineJoin.Miter } },
                "stroke-linecap" => style with { Cap = value switch { "round" => LineCap.Round, "square" => LineCap.Square, _ => LineCap.Butt } },
                "stroke-dasharray" => style with { Dashes = DashList(value, percentOf) },
                "visibility" => style with { Visible = value is not ("hidden" or "collapse") },
                _ => style,
            };
        }

        return style;
    }

    /// <summary>An opacity from 0 to 1, written as a number or a percentage.</summary>
    public static double? Opacity(string value)
    {
        var fraction = SvgLengths.Fraction(value);
        return fraction is { } f ? Math.Clamp(f, 0, 1) : null;
    }

    private static FillRule Rule(string value) => value == "evenodd" ? FillRule.EvenOdd : FillRule.NonZero;

    /// <summary>Dash and gap lengths; an odd list repeats once to make pairs; nonsense means a solid line.</summary>
    private static List<double> DashList(string value, double percentOf)
    {
        if (value == "none")
        {
            return [];
        }

        var parts = value.Split([',', ' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        var dashes = new List<double>();
        foreach (var part in parts)
        {
            if (SvgLengths.Parse(part, percentOf) is not { } d || d < 0)
            {
                return [];
            }

            dashes.Add(d);
        }

        if (dashes.All(d => d == 0))
        {
            return [];
        }

        return dashes.Count % 2 == 1 ? [.. dashes, .. dashes] : dashes;
    }
}

/// <summary>
/// The CSS rules in the file's <c>&lt;style&gt;</c> elements, as Illustrator writes them (<c>.st0{fill:#FFF}</c>):
/// type, class and id selectors, alone, combined (<c>path.st0</c>) or in lists. Rules with selectors this can't
/// match exactly (descendants, attributes, pseudo-classes) are left out rather than applied to the wrong elements.
/// </summary>
internal sealed partial class SvgStyleSheet
{
    /// <summary>The properties that may be given as attributes as well as in CSS.</summary>
    private static readonly HashSet<string> PresentationAttributes =
    [
        "fill", "fill-opacity", "fill-rule", "stroke", "stroke-width", "stroke-opacity", "stroke-linejoin", "stroke-linecap",
        "stroke-dasharray", "opacity", "display", "visibility", "color", "clip-path", "clip-rule", "mask", "filter",
        "stop-color", "stop-opacity",
    ];

    private readonly List<Rule> _rules = [];

    public SvgStyleSheet(IEnumerable<string> sheets)
    {
        foreach (var sheet in sheets)
        {
            Read(sheet);
        }
    }

    /// <summary>
    /// The properties <paramref name="element"/> declares itself: its presentation attributes, overridden by the
    /// style sheet's rules in order of specificity, overridden by its own <c>style</c> attribute.
    /// </summary>
    public Dictionary<string, string> Declarations(XElement element)
    {
        var declared = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var attribute in element.Attributes())
        {
            if (attribute.Name.Namespace == XNamespace.None && PresentationAttributes.Contains(attribute.Name.LocalName))
            {
                declared[attribute.Name.LocalName] = attribute.Value;
            }
        }

        var classes = ((string?)element.Attribute("class"))?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        var id = (string?)element.Attribute("id");
        foreach (var rule in _rules.Where(r => r.Selector.Matches(element.Name.LocalName, id, classes)).OrderBy(r => r.Selector.Specificity).ThenBy(r => r.Order))
        {
            foreach (var (property, value) in rule.Declarations)
            {
                declared[property] = value;
            }
        }

        foreach (var (property, value) in Parse((string?)element.Attribute("style") ?? string.Empty))
        {
            declared[property] = value;
        }

        return declared;
    }

    /// <summary>The declarations in a CSS block (<c>fill:#FFF; stroke:none</c>), in order, without <c>!important</c>.</summary>
    public static List<(string Property, string Value)> Parse(string block)
    {
        var declarations = new List<(string, string)>();
        foreach (var part in block.Split(';'))
        {
            var colon = part.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
            {
                continue;
            }

            var property = part[..colon].Trim().ToLowerInvariant();
            var value = part[(colon + 1)..].Replace("!important", string.Empty, StringComparison.OrdinalIgnoreCase).Trim();
            if (property.Length > 0 && value.Length > 0)
            {
                declarations.Add((property, value));
            }
        }

        return declarations;
    }

    private void Read(string css)
    {
        css = Comment().Replace(css, " ");
        var at = 0;
        while (at < css.Length)
        {
            var open = css.IndexOf('{', at);
            if (open < 0)
            {
                return;
            }

            var prelude = css[at..open].Trim();
            var close = MatchingBrace(css, open);
            if (close < 0)
            {
                return;
            }

            // At-rules (@media, @font-face…) are skipped whole.
            if (!prelude.StartsWith('@'))
            {
                var declarations = Parse(css[(open + 1)..close]);
                foreach (var text in prelude.Split(','))
                {
                    if (Selector.TryParse(text.Trim()) is { } selector)
                    {
                        _rules.Add(new Rule(selector, declarations, _rules.Count));
                    }
                }
            }

            at = close + 1;
        }
    }

    private static int MatchingBrace(string css, int open)
    {
        var depth = 0;
        for (var i = open; i < css.Length; i++)
        {
            depth += css[i] switch { '{' => 1, '}' => -1, _ => 0 };
            if (depth == 0)
            {
                return i;
            }
        }

        return -1;
    }

    [GeneratedRegex(@"/\*.*?\*/", RegexOptions.Singleline)]
    private static partial Regex Comment();

    private sealed record Rule(Selector Selector, List<(string Property, string Value)> Declarations, int Order);

    /// <summary>One compound selector: an optional type (or *), then any number of #id and .class parts.</summary>
    private sealed partial record Selector(string? Type, string? Id, string[] Classes)
    {
        public int Specificity => ((Id is null ? 0 : 1) * 10000) + (Classes.Length * 100) + (Type is null ? 0 : 1);

        public bool Matches(string type, string? id, string[] classes) =>
            (Type is null || Type == type) && (Id is null || Id == id) && Classes.All(c => classes.Contains(c, StringComparer.Ordinal));

        public static Selector? TryParse(string text)
        {
            var match = Compound().Match(text);
            if (!match.Success)
            {
                return null;
            }

            var type = match.Groups["type"].Success && match.Groups["type"].Value != "*" ? match.Groups["type"].Value : null;
            string? id = null;
            var classes = new List<string>();
            foreach (Capture part in match.Groups["part"].Captures)
            {
                if (part.Value[0] == '#')
                {
                    if (id is not null)
                    {
                        return null;
                    }

                    id = part.Value[1..];
                }
                else
                {
                    classes.Add(part.Value[1..]);
                }
            }

            return type is null && id is null && classes.Count == 0 && match.Groups["type"].Value != "*" ? null : new Selector(type, id, [.. classes]);
        }

        [GeneratedRegex(@"^(?<type>\*|[A-Za-z][\w-]*)?(?<part>[.#][\w-]+)*$", RegexOptions.CultureInvariant)]
        private static partial Regex Compound();
    }
}

/// <summary>The few things read straight from an element's declarations, which children don't inherit.</summary>
internal static class SvgOwnProperties
{
    public static double Opacity(IReadOnlyDictionary<string, string> declared) =>
        declared.TryGetValue("opacity", out var o) && SvgStyle.Opacity(o) is { } value ? value : 1;

    public static bool Displayed(IReadOnlyDictionary<string, string> declared) =>
        !(declared.TryGetValue("display", out var d) && d.Trim().Equals("none", StringComparison.OrdinalIgnoreCase));

    /// <summary>The id a <c>url(#id)</c> property points at, or null.</summary>
    public static string? Reference(IReadOnlyDictionary<string, string> declared, string property)
    {
        if (!declared.TryGetValue(property, out var value))
        {
            return null;
        }

        value = value.Trim();
        if (!value.StartsWith("url(", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var close = value.IndexOf(')', StringComparison.Ordinal);
        return close < 0 ? null : SvgReferences.Id(value[4..close]);
    }
}
