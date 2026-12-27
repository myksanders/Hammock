using System.Collections.Immutable;
using Hammock.Model.Printing;
using Hammock.Model.Templates;

namespace Hammock.Model;

/// <summary>
/// One game, as one immutable value. Every change produces a new <see cref="Project"/> that shares all
/// unchanged parts with the previous one, which makes keeping every version (for undo) cheap and lets other
/// threads read a version without locks. Change it only through <see cref="Editing.Document"/>.
/// </summary>
public sealed record Project(
    string Name,
    Schema Schema,
    ImmutableList<CardSet> Sets,
    ImmutableSortedDictionary<CardId, Card> Cards)
{
    /// <summary>The card layouts, by ID (so in the order they were made).</summary>
    public ImmutableSortedDictionary<TemplateId, Template> Templates { get; init; } = ImmutableSortedDictionary<TemplateId, Template>.Empty;

    /// <summary>The named colours the templates share, in the order the swatches panel shows them.</summary>
    public ImmutableList<Swatch> Swatches { get; init; } = [];

    /// <summary>The named paragraph looks the templates share, in the order the styles panel shows them (ADR 0029).</summary>
    public ImmutableList<ParagraphStyle> ParagraphStyles { get; init; } = [];

    /// <summary>The symbols card text can show by name, written <c>{Name}</c> (decision M, ADR 0030).</summary>
    public ImmutableList<Symbol> Symbols { get; init; } = [];

    /// <summary>The keyword glossary: words card text styles by itself, with their reminder text (decision O, ADR 0031).</summary>
    public ImmutableList<Keyword> Keywords { get; init; } = [];

    /// <summary>How reminder text looks, for every keyword: italic to start with.</summary>
    public CharacterStyle ReminderStyle { get; init; } = CharacterStyle.ItalicText;

    /// <summary>Pattern rules that style rules text, in the order they apply (ADR 0032).</summary>
    public ImmutableList<TextRule> TextRules { get; init; } = [];

    /// <summary>Where the cards' own art is found: the art folder and the file name pattern (decision E).</summary>
    public ArtSource Art { get; init; } = ArtSource.None;

    /// <summary>The project's own print setups, in the order Print Setup lists them after Hammock's starting ones.</summary>
    public ImmutableList<PrintSetup> PrintSetups { get; init; } = [];

    /// <summary>The light every light node uses unless it is told otherwise (format 15).</summary>
    public GlobalLight Light { get; init; } = GlobalLight.Default;

    /// <summary>The foil and height every card is finished with (format 20).</summary>
    public ProjectFinishes Finishes { get; init; } = ProjectFinishes.Default;

    /// <summary>Every setup the project can print with: Hammock's starting setups, then its own.</summary>
    public IEnumerable<PrintSetup> AllPrintSetups => PrintSetup.Starting.Concat(PrintSetups);

    /// <summary>A new, empty project with one set.</summary>
    public static Project Create(string name, string firstSetName) =>
        new(name, Schema.Empty, [CardSet.Create(firstSetName)], ImmutableSortedDictionary<CardId, Card>.Empty);

    public CardSet? FindSet(SetId id) => Sets.Find(s => s.Id == id);

    public Template? FindTemplate(TemplateId id) => Templates.GetValueOrDefault(id);

    public Swatch? FindSwatch(SwatchId id) => Swatches.Find(s => s.Id == id);

    /// <summary>A setup of the project's own or one of Hammock's starting setups.</summary>
    public PrintSetup? FindPrintSetup(PrintSetupId id) => AllPrintSetups.FirstOrDefault(s => s.Id == id);

    /// <summary>The template used as <paramref name="front"/>'s back (decision X), or null when it has none.</summary>
    public Template? BackOf(Template front) => front?.Back is { } back ? FindTemplate(back) : null;

    /// <summary>Whether a template is some other template's back, and so isn't offered as a card's front.</summary>
    public bool IsBack(TemplateId id) => Templates.Values.Any(t => t.Back == id);

    public ParagraphStyle? FindParagraphStyle(ParagraphStyleId id) => ParagraphStyles.Find(s => s.Id == id);

    public Symbol? FindSymbol(SymbolId id) => Symbols.Find(s => s.Id == id);

    /// <summary>The symbol called <paramref name="name"/>, whatever its capitals, as <c>{name}</c> in card data finds it.</summary>
    public Symbol? FindSymbol(string name) => Symbols.Find(s => string.Equals(s.Name, name, StringComparison.OrdinalIgnoreCase));

    public Keyword? FindKeyword(KeywordId id) => Keywords.Find(k => k.Id == id);

    public TextRule? FindTextRule(TextRuleId id) => TextRules.Find(r => r.Id == id);

    /// <summary>The keyword written <paramref name="word"/>, by its name or a spelling, whatever the capitals.</summary>
    public Keyword? FindKeyword(string word) =>
        Keywords.Find(k => k.Words.Any(w => string.Equals(w, word, StringComparison.OrdinalIgnoreCase)));

    /// <summary>
    /// The template with each linked paragraph showing its paragraph style's look. A link to a style that no longer
    /// exists keeps the paragraph's own look.
    /// </summary>
    public Template ResolveParagraphStyles(Template template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return ParagraphStyles.IsEmpty
            ? template
            : template.MapParagraphs(p => p.Linked is { } id && FindParagraphStyle(id) is { } style && !Equals(style.Style, p.Style)
                ? p with { Style = style.Style }
                : p);
    }

    /// <summary>The colour itself: a swatch's colour for a <see cref="SwatchColour"/>, otherwise the colour unchanged.</summary>
    public Colour Resolve(Colour colour) => colour is SwatchColour s && FindSwatch(s.Swatch) is { } swatch ? swatch.Colour : colour;

    public IEnumerable<Card> CardsIn(SetId set) => Cards.Values.Where(c => c.Set == set);
}
