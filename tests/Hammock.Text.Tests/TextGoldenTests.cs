using Avalonia.Headless.XUnit;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Tests.Shared;
using static Hammock.Text.Tests.Fonts;

namespace Hammock.Text.Tests;

/// <summary>
/// A reference card of text frames, laid out by the engine and drawn by the renderer, compared with its approved
/// picture (ADR 0018): a change in how text sets or draws shows up here.
/// </summary>
public sealed class TextGoldenTests
{
    private static readonly TextFit Middle = new(VerticalAlignment.Middle);
    private static readonly TextFit Bottom = new(VerticalAlignment.Bottom);

    [AvaloniaFact]
    public void The_text_reference_card_looks_as_approved()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var ink = new CmykColour(0, 0, 0, 100);
        var red = new CmykColour(0, 90, 85, 0);
        var frame = (double x, double y, double w, double h, string text, TextStyle style, TextFit? fit) =>
            (DrawOp)TextOp.Of(Transform.At(Pt(x), Pt(y)), RichText.Of(text), style, Pt(w), Pt(h), fit);
        var outline = (double x, double y, double w, double h) => (DrawOp)new ShapeOp(Transform.At(Pt(x), Pt(y)), 1,
            new RectangleOutline(Pt(w), Pt(h), Length.Zero), null, new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 25)), Pt(0.5)));

        var ops = new List<DrawOp>
        {
            outline(12, 12, 155, 26),
            frame(12, 12, 155, 26, "Ember Drake", new TextStyle(Petch, Pt(16), ink, TextAlignment.Centre, Weight: TextStyle.Bold), Middle),
            outline(12, 44, 155, 16),
            frame(12, 44, 155, 16, "A name far too long for its frame", new TextStyle(Petch, Pt(12), red, Weight: 600), new TextFit(VerticalAlignment.Middle, 5.0 / 12)),
            outline(12, 66, 155, 92),
            frame(12, 66, 155, 92, "When this enters play, deal 2 damage to each other unit.\nGuard: units next to it can't be attacked.", new TextStyle(PlexMono, Pt(8), ink, Leading: 1.3), null),
            outline(12, 162, 155, 40),
            frame(12, 162, 155, 40, "\u201CNo fire burns forever, but this one tries.\u201D", new TextStyle(PlexMono, Pt(7.5), ink, TextAlignment.Right, Italic: true), Bottom),
            outline(12, 206, 60, 20),
            frame(12, 206, 60, 20, "Overset text that cannot fit and may not shrink", new TextStyle(PlexMono, Pt(8), ink), null),
            outline(130, 206, 37, 20),
            frame(130, 206, 37, 20, "12", new TextStyle(Petch, Pt(14), ink, TextAlignment.Right, Weight: TextStyle.Bold), Middle),
        };
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [.. ops]);

        using var image = SkiaRenderer.Render(list, 200, withBleed: false, new EngineSources(engine));

        GoldenImage.Check("text-reference", image);
    }

    [AvaloniaFact]
    public void The_rich_text_reference_card_looks_as_approved()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var ink = new CmykColour(0, 0, 0, 100);
        var frame = (double x, double y, double w, double h, string markdown, TextStyle style, TextFit? fit) =>
            (DrawOp)TextOp.Of(Transform.At(Pt(x), Pt(y)), new RichText([.. CardMarkdown.Read(markdown)]), style, Pt(w), Pt(h), fit);
        var outline = (double x, double y, double w, double h) => (DrawOp)new ShapeOp(Transform.At(Pt(x), Pt(y)), 1,
            new RectangleOutline(Pt(w), Pt(h), Length.Zero), null, new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 25)), Pt(0.5)));

        var ops = new List<DrawOp>
        {
            outline(12, 12, 155, 60),
            frame(12, 12, 155, 60, "Gain **+5 ATK** and *1 Movement*, or gain ***+5 Movement*** and +1 ATK. ~~Discard~~ your hand.", new TextStyle(PlexMono, Pt(8), ink, Leading: 1.3), null),
            outline(12, 78, 155, 30),
            frame(12, 78, 155, 30, "When *this* enters play\\\ndraw **two** cards.", new TextStyle(PlexMono, Pt(8), ink, TextAlignment.Centre), Middle),
            outline(12, 114, 155, 40),
            frame(12, 114, 155, 40, "\u201CWhy do I have to *choose*?\u201D", new TextStyle(PlexMono, Pt(8), ink, TextAlignment.Right, Italic: true), Bottom),
            outline(12, 160, 155, 22),
            frame(12, 160, 155, 22, "**Shrinks** together: *every* run of this sentence gets smaller to fit the frame.", new TextStyle(Petch, Pt(10), ink, Weight: 500), new TextFit(ShrinkTo: 0.4)),
            outline(12, 188, 155, 30),
            frame(12, 188, 155, 30, "Strong in a **bold** frame, and a `**code**` span", new TextStyle(Petch, Pt(9), ink, Weight: TextStyle.Bold), null),
        };
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [.. ops]);

        using var image = SkiaRenderer.Render(list, 200, withBleed: false, new EngineSources(engine));

        GoldenImage.Check("rich-text-reference", image);
    }

    // Two cards rather than one: a card full of small type differs across systems in enough smoothed pixels to pass
    // the allowance, though nothing moved.
    [AvaloniaTheory]
    [InlineData("bullet-reference")]
    [InlineData("bullet-indent-reference")]
    public void The_bullet_reference_cards_look_as_approved(string name)
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var ink = new CmykColour(0, 0, 0, 100);
        var gold = new CmykColour(0, 25, 90, 10);
        var outline = (double x, double y, double w, double h) => (DrawOp)new ShapeOp(Transform.At(Pt(x), Pt(y)), 1,
            new RectangleOutline(Pt(w), Pt(h), Length.Zero), null, new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 25)), Pt(0.5)));
        ParagraphOp P(string markdown, TextStyle style, bool continues = false, bool bulleted = false) =>
            new(new RichText([.. CardMarkdown.Read(markdown)]), style) { Continues = continues, Bulleted = bulleted };
        var frame = (double x, double y, double w, double h, ParagraphOp[] paragraphs) =>
            (DrawOp)new TextOp(Transform.At(Pt(x), Pt(y)), 1, [.. paragraphs], TextFit.Default, Pt(w), Pt(h));

        var heading = new TextStyle(Petch, Pt(9), ink, Weight: TextStyle.Bold) { SpaceAfter = Pt(4) };
        var body = new TextStyle(PlexMono, Pt(7.5), ink, Leading: 1.2) { SpaceBetween = Pt(2.5), SpaceAfter = Pt(6) };
        var tight = body with { SpaceBetween = Length.Zero };
        var hung = body with { Bullet = "▸", BulletIndent = Pt(14), Alignment = TextAlignment.Justify };
        DrawOp[] ops = name == "bullet-reference"
            ?
            [
                // Spaced paragraphs of one value, bullets with the automatic indent, a plain paragraph after them, and
                // a line broken inside a paragraph.
                outline(12, 12, 155, 100),
                frame(12, 12, 155, 100,
                [
                    P("Choose one", heading),
                    P("When this enters play, choose one:", body),
                    P("Deal **2 damage** to a unit, even one that can't be attacked.", body, continues: true, bulleted: true),
                    P("Draw a card.", body, continues: true, bulleted: true),
                    P("Then discard a card.", body, continues: true),
                    P("Line one\\\nline two of the same paragraph.", body),
                ]),
            ]
            :
            [
                // No space between, and a set indent with another bullet, justified.
                outline(12, 12, 155, 110),
                frame(12, 12, 155, 110,
                [
                    P("Tight", heading),
                    P("One paragraph.", tight),
                    P("Another, straight after.", tight, continues: true),
                    P("A triangle hanging in a set indent, the words justified across the lines that wrap.", hung with { Colour = gold }, bulleted: true),
                    P("And another.", hung, continues: true, bulleted: true),
                ]),
            ];
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [.. ops]);

        using var image = SkiaRenderer.Render(list, 200, withBleed: false, new EngineSources(engine));

        GoldenImage.Check(name, image);
    }

    [AvaloniaFact]
    public void The_paragraph_reference_card_looks_as_approved()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var ink = new CmykColour(0, 0, 0, 100);
        var grey = new CmykColour(0, 0, 0, 60);
        var gold = new CmykColour(0, 25, 90, 10);
        var outline = (double x, double y, double w, double h) => (DrawOp)new ShapeOp(Transform.At(Pt(x), Pt(y)), 1,
            new RectangleOutline(Pt(w), Pt(h), Length.Zero), null, new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 25)), Pt(0.5)));
        var frame = (double x, double y, double w, double h, TextFit? fit, (string Markdown, TextStyle Style)[] paragraphs) =>
            (DrawOp)new TextOp(Transform.At(Pt(x), Pt(y)), 1,
                [.. paragraphs.Select(p => new ParagraphOp(new RichText([.. CardMarkdown.Read(p.Markdown)]), p.Style))],
                fit ?? TextFit.Default, Pt(w), Pt(h));

        var keyword = new TextStyle(Petch, Pt(9), ink, Weight: TextStyle.Bold) { SpaceAfter = Pt(2) };
        var body = new TextStyle(PlexMono, Pt(7.5), ink, TextAlignment.Justify, 1.25) { SpaceAfter = Pt(3) };
        var flavour = new TextStyle(PlexMono, Pt(7), grey, TextAlignment.Right, Italic: true)
        {
            SpaceBefore = Pt(8),
            Divider = new ParagraphDivider(gold, Pt(0.75), Pt(20)),
        };
        (string, TextStyle)[] rules =
        [
            ("Flying · Guard", keyword),
            ("When this enters play, deal **2 damage** to each other unit.", body),
            ("Units next to it can't be attacked.", body),
            ("\u201CNo fire burns forever, but this one tries.\u201D", flavour),
        ];
        var ops = new List<DrawOp>
        {
            outline(12, 12, 155, 110),
            frame(12, 12, 155, 110, null, rules),
            outline(12, 128, 155, 60),
            frame(12, 128, 155, 60, new TextFit(VerticalAlignment.Bottom, 0.3), rules),
            outline(12, 194, 155, 34),
            frame(12, 194, 155, 34, new TextFit(VerticalAlignment.Middle), [("Centred", keyword with { Alignment = TextAlignment.Centre, SpaceAfter = Length.Zero }), ("down the frame", body with { Alignment = TextAlignment.Centre })]),
        };
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [.. ops]);

        using var image = SkiaRenderer.Render(list, 200, withBleed: false, new EngineSources(engine));

        GoldenImage.Check("paragraph-reference", image);
    }

    [AvaloniaFact]
    public void The_symbol_reference_card_looks_as_approved()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var ink = new CmykColour(0, 0, 0, 100);
        var red = new CmykColour(0, 90, 85, 10);

        // Invented symbols, drawn in code: a gold coin with a ring, kept in its own colours, and an arrow that takes the text's.
        var coin = Symbol.Create("Mana", new DrawnArt(
        [
            EllipseLayer.Create("Coin", Pt(0), Pt(0), Pt(10), Pt(10), new SolidPaint(new CmykColour(0, 25, 90, 10)), new Stroke(new SolidPaint(new CmykColour(30, 50, 100, 40)), Pt(1))),
            EllipseLayer.Create("Shine", Pt(2.5), Pt(2), Pt(3), Pt(2.5), new SolidPaint(new RgbColour(255, 255, 255))),
        ]), Pt(10), Pt(10)) with { Scale = 1.1 };
        var arrow = Symbol.Create("Tap", new DrawnArt(
        [
            new PathLayer(LayerId.New(), "Arrow", Transform.Identity, 1, true, false, new SolidPaint(new RgbColour(0, 0, 0)), null,
                new PathGeometry([new PathFigure(new LengthPoint(Pt(0), Pt(3)), [new LineSegment(new LengthPoint(Pt(7), Pt(3))), new LineSegment(new LengthPoint(Pt(7), Pt(0))), new LineSegment(new LengthPoint(Pt(12), Pt(5))), new LineSegment(new LengthPoint(Pt(7), Pt(10))), new LineSegment(new LengthPoint(Pt(7), Pt(7))), new LineSegment(new LengthPoint(Pt(0), Pt(7)))], Closed: true)])),
        ]), Pt(12), Pt(10)) with { Placement = SymbolPlacement.Centred, Scale = 0.8, Tint = true };
        var library = new Dictionary<string, InlineSymbol>(StringComparer.OrdinalIgnoreCase)
        {
            ["Mana"] = CardEvaluator.Inline(coin),
            ["Tap"] = CardEvaluator.Inline(arrow),
        };
        var outline = (double x, double y, double w, double h) => (DrawOp)new ShapeOp(Transform.At(Pt(x), Pt(y)), 1,
            new RectangleOutline(Pt(w), Pt(h), Length.Zero), null, new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 25)), Pt(0.5)));
        var frame = (double x, double y, double w, double h, TextFit? fit, (string Markdown, TextStyle Style)[] paragraphs) =>
            (DrawOp)new TextOp(Transform.At(Pt(x), Pt(y)), 1,
                [.. paragraphs.Select(p => new ParagraphOp(new RichText([.. CardMarkdown.Read(p.Markdown, n => library.GetValueOrDefault(n))]), p.Style))],
                fit ?? TextFit.Default, Pt(w), Pt(h));

        var body = new TextStyle(PlexMono, Pt(8), ink, Leading: 1.3) { SpaceAfter = Pt(4) };
        (string, TextStyle)[] rules =
        [
            ("{Mana}{Mana}, {Tap}: deal **2 damage** to a unit.", body),
            ("{tap}: this unit gains *Flying* until your turn ends.", body with { Colour = red }),
            ("Pay {Mana} or lose {Flying}.", body),
        ];
        var ops = new List<DrawOp>
        {
            outline(12, 12, 155, 100),
            frame(12, 12, 155, 100, null, rules),
            outline(12, 120, 155, 40),
            frame(12, 120, 155, 40, new TextFit(VerticalAlignment.Top, 0.3), rules),
            outline(12, 168, 60, 20),
            frame(12, 168, 60, 20, null, [("{Mana}{Tap}{Mana}", body with { Alignment = TextAlignment.Centre, Size = Pt(14) })]),
        };
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [.. ops]);

        using var image = SkiaRenderer.Render(list, 200, withBleed: false, new EngineSources(engine));

        GoldenImage.Check("symbol-reference", image);
    }

    [AvaloniaFact]
    public void The_keyword_reference_card_looks_as_approved()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var ink = new CmykColour(0, 0, 0, 100);
        var red = new CmykColour(0, 90, 85, 10);
        var grey = new CmykColour(0, 0, 0, 65);

        // An invented glossary: a bold red keyword with a spelling and a reminder after its first use, a black-weight one
        // reminded every time with a symbol in its reminder, and one in another family, never reminded.
        var arrow = Symbol.Create("Tap", new DrawnArt(
        [
            new PathLayer(LayerId.New(), "Arrow", Transform.Identity, 1, true, false, new SolidPaint(new RgbColour(0, 0, 0)), null,
                new PathGeometry([new PathFigure(new LengthPoint(Pt(0), Pt(3)), [new LineSegment(new LengthPoint(Pt(7), Pt(3))), new LineSegment(new LengthPoint(Pt(7), Pt(0))), new LineSegment(new LengthPoint(Pt(12), Pt(5))), new LineSegment(new LengthPoint(Pt(7), Pt(10))), new LineSegment(new LengthPoint(Pt(7), Pt(7))), new LineSegment(new LengthPoint(Pt(0), Pt(7)))], Closed: true)])),
        ]), Pt(12), Pt(10)) with { Placement = SymbolPlacement.Centred, Scale = 0.8, Tint = true };
        Keyword[] glossary =
        [
            Keyword.Create("Flying") with { Style = new CharacterStyle(Weight: TextStyle.Bold, Colour: red), Spellings = ["flies"], Reminder = "It can't be blocked except by units with *Reach*." },
            Keyword.Create("Reach") with { Style = new CharacterStyle(Weight: 900), Reminder = "It can block {Tap} units with Flying.", ShowReminder = ReminderUse.EveryUse },
            Keyword.Create("First strike") with { Style = new CharacterStyle(Petch, TextStyle.Bold), ShowReminder = ReminderUse.Never },
        ];
        var reminder = new CharacterStyle(Italic: true, Colour: grey);
        var library = (string n) => string.Equals(n, "Tap", StringComparison.OrdinalIgnoreCase) ? CardEvaluator.Inline(arrow) : null;
        var outline = (double x, double y, double w, double h) => (DrawOp)new ShapeOp(Transform.At(Pt(x), Pt(y)), 1,
            new RectangleOutline(Pt(w), Pt(h), Length.Zero), null, new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 25)), Pt(0.5)));

        // One styler per frame here, as each frame stands for a card of its own.
        var frame = (double x, double y, double w, double h, TextFit? fit, bool reminders, (string Markdown, TextStyle Style)[] paragraphs) =>
        {
            var styler = new KeywordStyler(glossary, reminder, reminders, c => c, library);
            return (DrawOp)new TextOp(Transform.At(Pt(x), Pt(y)), 1,
                [.. paragraphs.Select(p => new ParagraphOp(styler.Apply(new RichText([.. CardMarkdown.Read(p.Markdown, library)]), p.Style.RulesText), p.Style))],
                fit ?? TextFit.Default, Pt(w), Pt(h));
        };

        var title = new TextStyle(PlexMono, Pt(10), ink, Weight: TextStyle.Bold) { SpaceAfter = Pt(3) };
        var body = new TextStyle(PlexMono, Pt(8), ink, Leading: 1.3) { SpaceAfter = Pt(4), RulesText = true };
        (string, TextStyle)[] card =
        [
            ("Flying Fox", title),
            ("Flying. When this unit attacks, each unit that flies gets **+1 ATK**.", body),
            ("*First strike*, Reach. Gains {Flying} and `Reach` until your turn ends.", body),
        ];
        var ops = new List<DrawOp>
        {
            outline(12, 12, 155, 110),
            frame(12, 12, 155, 110, null, true, card),
            outline(12, 130, 155, 30),
            frame(12, 130, 155, 30, new TextFit(VerticalAlignment.Top, 0.3), true, card),
            outline(12, 168, 155, 40),
            frame(12, 168, 155, 40, null, false, card),
        };
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [.. ops]);

        using var image = SkiaRenderer.Render(list, 200, withBleed: false, new EngineSources(engine));

        GoldenImage.Check("keyword-reference", image);
    }

    [AvaloniaFact]
    public void The_text_rule_reference_card_looks_as_approved()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var ink = new CmykColour(0, 0, 0, 100);
        var red = new CmykColour(0, 90, 85, 10);
        var blue = new CmykColour(85, 50, 0, 0);

        // Invented rules: text in brackets italic, +N and −N black in red, capitals in another family and blue; the second
        // laid over the first where both find words, and a keyword's bold kept under them.
        TextRule[] rules =
        [
            TextRule.Create("Brackets", @"\([^()]*\)", CharacterStyle.ItalicText),
            TextRule.Create("Plus and minus", @"(?<![\p{L}\p{N}])[+−-]\d+(?![\p{L}\p{N}])", new CharacterStyle(Weight: 900, Colour: red)),
            TextRule.Create("Capitals", @"\b\p{Lu}{2,}\b", new CharacterStyle(Petch, TextStyle.Bold, Colour: blue)),
        ];
        Keyword[] glossary = [Keyword.Create("Guard") with { ShowReminder = ReminderUse.Never }];
        var template = TemplateId.New();
        var outline = (double x, double y, double w, double h) => (DrawOp)new ShapeOp(Transform.At(Pt(x), Pt(y)), 1,
            new RectangleOutline(Pt(w), Pt(h), Length.Zero), null, new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 25)), Pt(0.5)));
        var frame = (double x, double y, double w, double h, (string Markdown, TextStyle Style)[] paragraphs) =>
        {
            var keywords = new KeywordStyler(glossary, CharacterStyle.ItalicText, true, c => c, null);
            var styler = new TextRuleStyler(rules, template, c => c);
            return (DrawOp)new TextOp(Transform.At(Pt(x), Pt(y)), 1,
                [.. paragraphs.Select(p =>
                {
                    var text = keywords.Apply(new RichText([.. CardMarkdown.Read(p.Markdown, null)]), p.Style.RulesText);
                    return new ParagraphOp(p.Style.RulesText ? styler.Apply(text) : text, p.Style);
                })],
                TextFit.Default, Pt(w), Pt(h));
        };

        var title = new TextStyle(PlexMono, Pt(10), ink, Weight: TextStyle.Bold) { SpaceAfter = Pt(3) };
        var body = new TextStyle(PlexMono, Pt(8), ink, Leading: 1.3) { SpaceAfter = Pt(4), RulesText = true };
        (string, TextStyle)[] card =
        [
            ("Shield Wall (+2)", title),
            ("Guard. Each ally gets +1 DEF (and −1 ATK while it has Guard).", body),
            ("**Gain +3** until END of turn. (`+3` is shown as typed.)", body),
        ];
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [outline(12, 12, 155, 110), frame(12, 12, 155, 110, card)]);

        using var image = SkiaRenderer.Render(list, 200, withBleed: false, new EngineSources(engine));

        GoldenImage.Check("text-rule-reference", image);
    }

    private sealed class EngineSources(TextEngine engine) : IRenderSources
    {
        public SourceImage? Asset(string asset) => null;

        public SourceImage? Art(CardId card) => null;

        public LaidOutText? Text(TextOp text) => engine.Layout(text);
    }
}
