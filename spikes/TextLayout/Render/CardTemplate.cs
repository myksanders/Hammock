using Hammock.Spikes.TextLayout.Cards;
using Hammock.Spikes.TextLayout.Text;
using SkiaSharp;

namespace Hammock.Spikes.TextLayout.Render;

/// <summary>
/// A hard-coded stand-in for a Hammock template: a poker-size card (63 × 88 mm) with a name bar,
/// art window, type line and rules box. Deck picks the frame colour (a stand-in for a variant rule).
/// </summary>
public static class CardTemplate
{
    public const float MmToPt = 72f / 25.4f;
    public static readonly SKSize CardSize = new(63 * MmToPt, 88 * MmToPt);

    private static SKRect Mm(float left, float top, float right, float bottom) =>
        new(left * MmToPt, top * MmToPt, right * MmToPt, bottom * MmToPt);

    private static SKColor DeckColor(string deck) => deck.Trim().ToUpperInvariant() switch
    {
        "RECON" or "SCOUT" => new SKColor(0x2f, 0x6b, 0x3a),
        "SUPPORT" => new SKColor(0x23, 0x55, 0x8f),
        "SNIPER" => new SKColor(0x5b, 0x3a, 0x86),
        "HEAVY" or "GUARD" => new SKColor(0x96, 0x2d, 0x22),
        _ => new SKColor(0x55, 0x5b, 0x63),
    };

    public sealed record Rendered(DisplayList List, TextFrameResult Rules, TextFrameResult Name, IReadOnlyList<Diagnostic> Diagnostics);

    public static Rendered Render(Card card, ITextLayoutRoute route, RuleContext context, IReadOnlyList<ITextRule> rules)
    {
        var list = new DisplayList(CardSize);
        var deck = DeckColor(card.Deck);
        var cream = new SKColor(0xf4, 0xef, 0xe4);

        list.Add(new RectOp(new SKRect(0, 0, CardSize.Width, CardSize.Height), deck, 3 * MmToPt));
        list.Add(new RectOp(Mm(3, 3, 60, 85), cream, 1.5f * MmToPt));
        list.Add(new RectOp(Mm(4.5f, 4.5f, 58.5f, 10.5f), deck.WithAlpha(0x40), 1 * MmToPt, deck, 0.6f));
        list.Add(new RectOp(Mm(5, 11.5f, 58, 46.5f), new SKColor(0x9a, 0xa4, 0xa8), 0, deck, 0.6f));
        list.Add(new RectOp(Mm(4.5f, 47.5f, 58.5f, 53.2f), deck.WithAlpha(0x30), 1 * MmToPt, deck, 0.6f));
        list.Add(new RectOp(Mm(5, 54.3f, 58, 82.6f), new SKColor(0xfb, 0xf8, 0xf1), 0.6f * MmToPt, deck, 0.6f));

        var diagnostics = new List<Diagnostic>();
        RichParagraph Plain(string text, CharStyle style, ParagraphAlign align = ParagraphAlign.Start, bool ruleAbove = false) =>
            new([new TextInline(text.Trim(), style)], align, ruleAbove);

        var name = route.Layout(
            [Plain(card.Name, CharStyle.Body with { Bold = true })],
            new TextFrameSpec(Mm(6, 5, 57, 10), 10.5f, 6f, SingleLine: true));
        list.AddRange(name.Ops);

        var art = string.IsNullOrWhiteSpace(card.Art) ? "no art" : $"art {card.Art}";
        list.AddRange(route.Layout([Plain(art, CharStyle.Body with { Italic = true })], new TextFrameSpec(Mm(6, 26, 57, 32), 8, 6, SingleLine: true)).Ops);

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
            list.Add(new RectOp(Mm(55, 80.5f, 58, 83.5f), new SKColor(0xc0, 0x10, 0x10), 0.4f * MmToPt));
        }

        var footer = $"#{card.Number}  ·  {route.Name[..1]}  ·  {rulesResult.FontSize:0.0} pt";
        list.AddRange(route.Layout([Plain(footer, CharStyle.Body)], new TextFrameSpec(Mm(5, 85.2f, 58, 87.8f), 5.5f, 4f, SingleLine: true, CenterVertically: false)).Ops
            .Select(op => op is GlyphRunOp g ? g with { Color = SKColors.White } : op));

        return new Rendered(list, rulesResult, name, diagnostics);
    }
}
