using Hammock.Spikes.TextLayout.Cards;
using Hammock.Spikes.TextLayout.Text;
using SkiaSharp;

namespace Hammock.Spikes.TextLayout.Render;

/// <summary>Print-related options for rendering a card.</summary>
public sealed record CardRenderOptions
{
    /// <summary>How far background art extends past the trim, in mm (0 for screen previews).</summary>
    public float BleedMm { get; init; }

    /// <summary>Supplies the card's artwork, or null for a grey placeholder.</summary>
    public Func<Card, SKImage?>? Art { get; init; }

    /// <summary>Adds the demo finishes: a glow behind the name and a foil border on the name bar.</summary>
    public bool Finishes { get; init; }

    public static CardRenderOptions Screen { get; } = new();
}

/// <summary>
/// A hard-coded stand-in for a Hammock template: a poker-size card (63 × 88 mm) with a name bar,
/// art window, type line and rules box. Deck picks the frame swatch (a stand-in for a variant rule).
/// Frame colours are CMYK swatches, as a print designer would define them.
/// </summary>
public static class CardTemplate
{
    public const float MmToPt = 72f / 25.4f;
    public static readonly SKSize CardSize = new(63 * MmToPt, 88 * MmToPt);

    private static readonly CmykInk Cream = new(0.02f, 0.04f, 0.10f, 0);
    private static readonly CmykInk RulesPaper = new(0.01f, 0.02f, 0.05f, 0);
    private static readonly CmykInk ArtGrey = new(0.30f, 0.20f, 0.20f, 0.10f);
    private static readonly SpotInk Foil = new("Foil", new CmykInk(0.20f, 0.30f, 0.70f, 0.05f));
    private static readonly CmykInk GlowGold = new(0, 0.25f, 0.90f, 0);

    private static SKRect Mm(float left, float top, float right, float bottom) =>
        new(left * MmToPt, top * MmToPt, right * MmToPt, bottom * MmToPt);

    public static CmykInk DeckSwatch(string deck) => deck.Trim().ToUpperInvariant() switch
    {
        "RECON" or "SCOUT" => new CmykInk(0.75f, 0.15f, 0.85f, 0.35f),
        "SUPPORT" => new CmykInk(0.90f, 0.55f, 0.05f, 0.15f),
        "SNIPER" => new CmykInk(0.65f, 0.85f, 0.05f, 0.10f),
        "HEAVY" or "GUARD" => new CmykInk(0.15f, 0.90f, 0.95f, 0.30f),
        _ => new CmykInk(0.55f, 0.40f, 0.35f, 0.45f),
    };

    public sealed record Rendered(DisplayList List, TextFrameResult Rules, TextFrameResult Name, IReadOnlyList<Diagnostic> Diagnostics);

    public static Rendered Render(Card card, ITextLayoutRoute route, RuleContext context, IReadOnlyList<ITextRule> rules, CardRenderOptions? options = null)
    {
        options ??= CardRenderOptions.Screen;
        var list = new DisplayList(CardSize);
        var deck = DeckSwatch(card.Deck);
        var b = options.BleedMm;

        // Background runs into the bleed so trimming never leaves a white sliver.
        list.Add(new RectOp(Mm(-b, -b, 63 + b, 88 + b), deck, b > 0 ? 0 : 3 * MmToPt));
        list.Add(new RectOp(Mm(3, 3, 60, 85), Cream, 1.5f * MmToPt));
        list.Add(new RectOp(Mm(4.5f, 4.5f, 58.5f, 10.5f), deck.Tint(0.25f), 1 * MmToPt, deck, 0.6f));
        var artRect = Mm(5, 11.5f, 58, 46.5f);
        if (options.Art?.Invoke(card) is { } art)
        {
            list.Add(new ImageOp(art, artRect));
            list.Add(new RectOp(artRect, null, 0, deck, 0.6f));
        }
        else
        {
            list.Add(new RectOp(artRect, ArtGrey, 0, deck, 0.6f));
        }

        list.Add(new RectOp(Mm(4.5f, 47.5f, 58.5f, 53.2f), deck.Tint(0.2f), 1 * MmToPt, deck, 0.6f));
        list.Add(new RectOp(Mm(5, 54.3f, 58, 82.6f), RulesPaper, 0.6f * MmToPt, deck, 0.6f));

        var diagnostics = new List<Diagnostic>();
        RichParagraph Plain(string text, CharStyle style, ParagraphAlign align = ParagraphAlign.Start, bool ruleAbove = false) =>
            new([new TextInline(text.Trim(), style)], align, ruleAbove);

        var name = route.Layout(
            [Plain(card.Name, CharStyle.Body with { Bold = true })],
            new TextFrameSpec(Mm(6, 5, 57, 10), 10.5f, 6f, SingleLine: true));
        if (options.Finishes)
        {
            list.Add(new GlowOp(name.Ops, GlowGold, 0.8f * MmToPt));
            list.Add(new RectOp(Mm(4.5f, 4.5f, 58.5f, 10.5f), null, 1 * MmToPt, Foil, 1.2f));
        }

        list.AddRange(name.Ops);

        if (options.Art is null)
        {
            var artLabel = string.IsNullOrWhiteSpace(card.Art) ? "no art" : $"art {card.Art}";
            list.AddRange(route.Layout([Plain(artLabel, CharStyle.Body with { Italic = true })], new TextFrameSpec(Mm(6, 26, 57, 32), 8, 6, SingleLine: true)).Ops);
        }

        var typeLine = string.Join(" — ", new[] { card.Type, card.Target }.Where(s => s.Length > 0));
        list.AddRange(route.Layout([Plain(typeLine, CharStyle.Body with { Bold = true })], new TextFrameSpec(Mm(6, 48, 44, 52.7f), 8, 5.5f, SingleLine: true)).Ops);
        list.AddRange(route.Layout([Plain(card.Deck, CharStyle.Body with { Italic = true }, ParagraphAlign.End)], new TextFrameSpec(Mm(44, 48, 57, 52.7f), 7.5f, 5f, SingleLine: true)).Ops);

        // The rules box: effect text through the Text Rules pipeline, then flavour and attribution.
        var paragraphs = new List<RichParagraph>();
        foreach (var line in card.Effect.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var before = context.Diagnostics.Count;
            paragraphs.Add(new RichParagraph(TextRulePipeline.Run(line, rules, context)));
            diagnostics.AddRange(context.Diagnostics.Skip(before));
        }

        if (!string.IsNullOrWhiteSpace(card.Flavor))
        {
            var flavorStyle = new CharStyle(TextRole.Flavor, false, true, false);
            paragraphs.Add(Plain(card.Flavor, flavorStyle, ruleAbove: paragraphs.Count > 0));
            if (!string.IsNullOrWhiteSpace(card.Attribution))
            {
                paragraphs.Add(Plain("— " + card.Attribution.Trim(), flavorStyle with { Role = TextRole.Attribution }, ParagraphAlign.End));
            }
        }

        if (paragraphs.Count == 0)
        {
            diagnostics.Add(new Diagnostic("warning", "Card has no rules text"));
        }

        var rulesResult = route.Layout(paragraphs, new TextFrameSpec(Mm(6.5f, 55.4f, 56.5f, 81.6f), 9f, 5.5f));
        list.AddRange(rulesResult.Ops);
        if (rulesResult.Overset)
        {
            diagnostics.Add(new Diagnostic("error", $"Rules text overset even at {rulesResult.FontSize:0.#} pt"));
            list.Add(new RectOp(Mm(55, 80.5f, 58, 83.5f), new CmykInk(0, 1, 1, 0.1f), 0.4f * MmToPt));
        }

        var footer = $"#{card.Number}  ·  {route.Name[..1]}  ·  {rulesResult.FontSize:0.0} pt";
        list.AddRange(route.Layout([Plain(footer, CharStyle.Body)], new TextFrameSpec(Mm(5, 85.2f, 58, 87.8f), 5.5f, 4f, SingleLine: true, CenterVertically: false)).Ops
            .Select(op => op is GlyphRunOp g ? g with { Color = CmykInk.Paper } : op));

        return new Rendered(list, rulesResult, name, diagnostics);
    }
}
