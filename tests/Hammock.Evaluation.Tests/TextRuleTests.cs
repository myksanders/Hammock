using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

/// <summary>Text rules: patterns that style the words they find (ADR 0032).</summary>
public sealed class TextRuleTests
{
    private static readonly Length Ten = Length.Millimetre(10);
    private static readonly CharacterStyle Bold = CharacterStyle.Bold;
    private static readonly CharacterStyle Italic = CharacterStyle.ItalicText;

    private readonly Sample _s = new();

    private readonly TextRule _brackets = TextRule.Create("Brackets", @"\([^)]*\)", CharacterStyle.ItalicText);
    private readonly TextRule _numbers = TextRule.Create("Numbers", @"[+−-]?\d+", CharacterStyle.Bold);

    public TextRuleTests()
    {
        new TemplateSample(_s).AddTo(_s);
    }

    private Project P => _s.Document.Current;

    private Card Unit => _s.Document.Current.Cards[_s.CardIds[0]];

    private static TextRun Words(string text, Emphasis emphasis = Emphasis.None) => new(text, emphasis);

    private static TextRun Styled(string text, CharacterStyle style, Emphasis emphasis = Emphasis.None) => new(text, emphasis) { Style = style };

    private Template Template(bool rulesText = true) =>
        Model.Templates.Template.Create("T", PhysicalSize.Cards.Poker)
            .AddLayer(TextLayer.Create("Rules", Ten, Ten, Ten, Ten, [new FieldText(_s.Rules.Id)]).WithStyles(s => s with { RulesText = rulesText }));

    private RichText Text(Project project, string rules, bool rulesText = true, Template? template = null)
    {
        template ??= Template(rulesText);
        return CardEvaluator.Evaluate(project, template, Unit.With(_s.Rules.Id, new TextValue(rules))).Ops
            .OfType<TextOp>().Single().Paragraphs[0].Content;
    }

    [Fact]
    public void A_rule_styles_what_its_pattern_finds()
    {
        Assert.Equal(
            new RichText([Words("Draw a card "), Styled("(then discard one)", Italic), Words(".")]),
            Text(P with { TextRules = [_brackets] }, "Draw a card (then discard one)."));
    }

    [Fact]
    public void Rules_apply_only_in_rules_text()
    {
        Assert.Equal(RichText.Of("Draw (one)."), Text(P with { TextRules = [_brackets] }, "Draw (one).", rulesText: false));
    }

    [Fact]
    public void A_later_rule_is_laid_over_an_earlier_one()
    {
        var text = Text(P with { TextRules = [_brackets, _numbers] }, "Gain (+2 strength).");

        Assert.Equal(
            new RichText([Words("Gain "), Styled("(", Italic), Styled("+2", new CharacterStyle(Weight: TextStyle.Bold, Italic: true)), Styled(" strength)", Italic), Words(".")]),
            text);
    }

    [Fact]
    public void A_match_may_span_emphasis_and_keeps_it()
    {
        var text = Text(P with { TextRules = [_brackets] }, "(a **b**)");

        Assert.Equal(new RichText([Styled("(a ", Italic), Styled("b", Italic, Emphasis.Strong), Styled(")", Italic)]), text);
    }

    [Fact]
    public void A_rule_is_laid_over_a_keywords_look()
    {
        var flying = Keyword.Create("Flying") with { ShowReminder = ReminderUse.Never };
        var text = Text(P with { Keywords = [flying], TextRules = [_brackets] }, "(Flying)");

        Assert.Equal(
            new RichText([Styled("(", Italic), Styled("Flying", new CharacterStyle(Weight: TextStyle.Bold, Italic: true)), Styled(")", Italic)]),
            text);
    }

    [Fact]
    public void Code_spans_and_flagged_names_stop_a_match_and_stay_as_they_are()
    {
        var text = Text(P with { TextRules = [_numbers] }, "`12` {Nope}3");

        Assert.True(text.Runs[0].Verbatim);
        Assert.Null(text.Runs[0].Style);
        Assert.True(text.Runs[2].Unknown);
        Assert.Equal(Styled("3", Bold), text.Runs[3]);
    }

    [Fact]
    public void A_symbol_inside_a_match_takes_its_look()
    {
        var mana = Symbol.Create("Mana", new PictureArt("symbols/mana.png"), Ten, Ten);
        var rule = TextRule.Create("Costs", "\\[[^\\]]*\\]", CharacterStyle.Bold);

        var text = Text(P with { Symbols = [mana], TextRules = [rule] }, "[2{Mana}] Draw.");

        Assert.Equal(4, text.Runs.Count);
        Assert.All(text.Runs.Take(3), r => Assert.Equal(Bold, r.Style));
        Assert.NotNull(text.Runs[1].Symbol);
        Assert.Equal(Words(" Draw."), text.Runs[3]);
    }

    [Fact]
    public void A_rule_switched_off_or_for_other_templates_styles_nothing()
    {
        var template = Template();
        var off = _brackets with { Enabled = false };
        var elsewhere = _brackets with { Templates = [TemplateId.New()] };
        var here = _brackets with { Templates = [template.Id] };

        Assert.Equal(RichText.Of("(a)"), Text(P with { TextRules = [off] }, "(a)", template: template));
        Assert.Equal(RichText.Of("(a)"), Text(P with { TextRules = [elsewhere] }, "(a)", template: template));
        Assert.Equal(new RichText([Styled("(a)", Italic)]), Text(P with { TextRules = [here] }, "(a)", template: template));
    }

    [Fact]
    public void A_pattern_that_cant_be_used_styles_nothing()
    {
        var broken = TextRule.Create("Broken", "(unclosed", Bold);
        var empty = TextRule.Create("Empty", "x*", Bold);

        Assert.Equal(RichText.Of("(unclosed x"), Text(P with { TextRules = [broken, empty] }, "(unclosed x"));
    }

    [Fact]
    public void Ignoring_capitals_is_the_rules_choice()
    {
        var rule = TextRule.Create("Tap", "tap", Bold);

        Assert.Equal(RichText.Of("TAP"), Text(P with { TextRules = [rule] }, "TAP"));
        Assert.Equal(new RichText([Styled("TAP", Bold)]), Text(P with { TextRules = [rule with { IgnoreCase = true }] }, "TAP"));
    }

    [Fact]
    public void A_rules_swatch_colour_is_resolved()
    {
        var gold = Swatch.Create("Gold", new RgbColour(200, 160, 0));
        var rule = _numbers with { Style = new CharacterStyle(Colour: new SwatchColour(gold.Id)) };

        var text = Text(P with { Swatches = [gold], TextRules = [rule] }, "3");

        Assert.Equal(gold.Colour, text.Runs[0].Style!.Colour);
    }

    [Fact]
    public void The_rules_that_touch_a_card_are_counted()
    {
        var template = Template();
        _s.Document.Edit("Rules frame", t =>
        {
            t.AddTemplate(template);
            t.UpdateSet(t.Project.FindSet(Unit.Set)! with { Template = template.Id });
        });
        var project = P with { TextRules = [_brackets, _numbers] };

        var matched = CardEvaluator.MatchedRules(project, Unit.With(_s.Rules.Id, new TextValue("Deal 3.")));

        Assert.Equal([_numbers.Id], matched);
    }

    [Fact]
    public void A_pattern_problem_says_what_is_wrong()
    {
        Assert.Null(TextRule.Check(@"\d+"));
        Assert.Equal(PatternProblemKind.Empty, TextRule.Check("")!.Kind);
        Assert.Equal(PatternProblemKind.MatchesNothing, TextRule.Check("a?")!.Kind);
        var unreadable = TextRule.Check("ab(")!;
        Assert.Equal(PatternProblemKind.Unreadable, unreadable.Kind);
        Assert.NotNull(unreadable.Offset);
    }
}
