using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

/// <summary>Keywords styled by themselves and their reminder text (decision O, ADR 0031).</summary>
public sealed class KeywordTests
{
    private static readonly Length Ten = Length.Millimetre(10);
    private static readonly CharacterStyle Reminder = CharacterStyle.ItalicText;
    private static readonly CharacterStyle Bold = CharacterStyle.Bold;

    private readonly Sample _s = new();

    private readonly Keyword _flying = Keyword.Create("Flying") with { Spellings = ["flies"], Reminder = "It can't be blocked." };

    public KeywordTests()
    {
        new TemplateSample(_s).AddTo(_s);
    }

    private Project P => _s.Document.Current with { Keywords = [_flying] };

    private Card Unit => _s.Document.Current.Cards[_s.CardIds[0]];

    private static TextRun Words(string text, Emphasis emphasis = Emphasis.None) => new(text, emphasis);

    private static TextRun Styled(string text, CharacterStyle style, Emphasis emphasis = Emphasis.None) => new(text, emphasis) { Style = style };

    private static TextLayer Frame(string name, Length y, bool keywords, params TextPart[] content) =>
        TextLayer.Create(name, Ten, y, Ten, Ten, [.. content]).WithStyles(s => s with { RulesText = keywords });

    // The words of each frame of the template drawn for a card whose rules say `rules`.
    private IReadOnlyList<RichText> Texts(Project project, Template template, string rules) =>
        [.. CardEvaluator.Evaluate(project, template, Unit.With(_s.Rules.Id, new TextValue(rules))).Ops
            .OfType<TextOp>().Select(op => op.Paragraphs[0].Content)];

    private RichText Text(Project project, string rules, bool keywords = true, bool reminders = true)
    {
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(Frame("Rules", Ten, keywords, new FieldText(_s.Rules.Id))) with { Reminders = reminders };
        return Texts(project, template, rules)[0];
    }

    [Fact]
    public void A_keyword_is_styled_and_its_reminder_follows_its_first_use_only()
    {
        Assert.Equal(
            new RichText(
            [
                Styled("Flying", Bold), Styled(" (It can't be blocked.)", Reminder), Words(". It "), Styled("flies", Bold), Words(" again."),
            ]),
            Text(P, "Flying. It flies again."));
    }

    [Fact]
    public void A_paragraph_that_doesnt_look_for_keywords_keeps_its_words_plain()
    {
        Assert.Equal(RichText.Of("Flying Fox"), Text(P, "Flying Fox", keywords: false));
    }

    [Fact]
    public void Keywords_are_found_as_whole_words_whatever_their_capitals()
    {
        var text = Text(P with { Keywords = [_flying with { ShowReminder = ReminderUse.Never }] }, "Overflying, FLYING_fast, fLyInG!");

        Assert.Equal(new RichText([Words("Overflying, FLYING_fast, "), Styled("fLyInG", Bold), Words("!")]), text);
    }

    [Fact]
    public void The_longest_keyword_wins_and_a_space_in_one_matches_a_line_break()
    {
        var first = Keyword.Create("First") with { ShowReminder = ReminderUse.Never };
        var strike = Keyword.Create("First strike") with { ShowReminder = ReminderUse.Never, Style = CharacterStyle.ItalicText };

        var text = Text(P with { Keywords = [first, strike] }, "First\\\nstrike, then First.");

        Assert.Equal(
            new RichText([Styled("First\nstrike", CharacterStyle.ItalicText), Words(", then "), Styled("First", Bold), Words(".")]),
            text);
    }

    [Fact]
    public void Code_spans_and_symbols_are_never_searched()
    {
        var symbol = Symbol.Create("Flying", new PictureArt("symbols/wing.png"), Ten, Ten);
        var project = P with { Symbols = [symbol] };

        var text = Text(project, "`Flying` {Flying}");

        Assert.Equal(3, text.Runs.Count);
        Assert.True(text.Runs[0].Verbatim);
        Assert.Null(text.Runs[0].Style);
        Assert.NotNull(text.Runs[2].Symbol); // a symbol of the name wins over the keyword
        Assert.Null(text.Runs[2].Style);
    }

    [Fact]
    public void A_keyword_in_braces_shows_as_the_keyword_even_where_keywords_arent_looked_for()
    {
        var text = Text(P, "Gains *{ flying }*.", keywords: false);

        Assert.Equal(
            new RichText([Words("Gains "), Styled("flying", Bold, Emphasis.Italic), Styled(" (It can't be blocked.)", Reminder), Words(".")]),
            text);
        Assert.DoesNotContain(text.Runs, r => r.Unknown);
    }

    [Fact]
    public void A_keyword_keeps_the_emphasis_typed_around_it()
    {
        var text = Text(P with { Keywords = [_flying with { ShowReminder = ReminderUse.Never }] }, "**Flying units**");

        Assert.Equal(new RichText([Styled("Flying", Bold, Emphasis.Strong), Words(" units", Emphasis.Strong)]), text);
    }

    [Fact]
    public void Every_use_reminds_each_time_and_never_doesnt_remind()
    {
        var every = Text(P with { Keywords = [_flying with { ShowReminder = ReminderUse.EveryUse }] }, "Flying, Flying");
        var never = Text(P with { Keywords = [_flying with { ShowReminder = ReminderUse.Never }] }, "Flying, Flying");

        Assert.Equal(2, every.Runs.Count(r => r.Style == Reminder));
        Assert.DoesNotContain(never.Runs, r => r.Style == Reminder);
    }

    [Fact]
    public void A_template_with_reminders_off_still_styles_keywords()
    {
        Assert.Equal(new RichText([Styled("Flying", Bold)]), Text(P, "Flying", reminders: false));
    }

    [Fact]
    public void Reminder_text_reads_markdown_and_symbols_in_the_reminder_style()
    {
        var mana = Symbol.Create("Mana", new PictureArt("symbols/mana.png"), Ten, Ten);
        var project = P with { Symbols = [mana], Keywords = [_flying with { Reminder = "Pay {Mana}: it **flies**." }] };

        var text = Text(project, "Flying");

        Assert.Equal("Flying (Pay {Mana}: it flies.)", text.Plain);
        Assert.All(text.Runs.Skip(1), r => Assert.Equal(Reminder, r.Style));
        Assert.Contains(text.Runs, r => r.Symbol is not null);
        Assert.Contains(text.Runs, r => r.Text == "flies" && r.Emphasis == Emphasis.Strong); // never styled as a keyword again
    }

    [Fact]
    public void The_first_use_is_counted_once_per_card_in_reading_order()
    {
        // The lower frame comes first in the layer list, but the upper one is read first.
        var lower = Frame("Lower", Length.Millimetre(50), true, new LiteralText("Flying"));
        var upper = Frame("Upper", Ten, true, new FieldText(_s.Rules.Id));
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(lower).AddLayer(upper);

        var texts = Texts(P, template, "Flying");

        Assert.Equal(new RichText([Styled("Flying", Bold)]), texts[0]);
        Assert.Equal("Flying (It can't be blocked.)", texts[1].Plain);
    }

    [Fact]
    public void A_hidden_frame_doesnt_use_up_the_reminder()
    {
        var hidden = Frame("Hidden", Length.Zero, true, new LiteralText("Flying")) with { Visible = false };
        var shown = Frame("Shown", Ten, true, new FieldText(_s.Rules.Id));
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(hidden).AddLayer(shown);

        Assert.Equal("Flying (It can't be blocked.)", Assert.Single(Texts(P, template, "Flying")).Plain);
    }

    [Fact]
    public void A_keywords_swatch_colour_is_resolved()
    {
        var gold = Swatch.Create("Gold", new RgbColour(200, 160, 0));
        var project = P with { Swatches = [gold], Keywords = [_flying with { Style = Bold with { Colour = new SwatchColour(gold.Id) } }] };

        var text = Text(project, "Flying");

        Assert.Equal(gold.Colour, text.Runs[0].Style!.Colour);
    }

    [Theory]
    [InlineData("Flying (Nothing on the ground can touch it.)")]
    [InlineData("**Flying** (Nothing on the ground can touch it.)")]
    [InlineData("{Flying} (Nothing on the ground can touch it.)")]
    public void A_card_that_explains_the_keyword_itself_isnt_given_a_second_reminder(string rules)
    {
        var text = Text(P, rules);

        Assert.Contains(text.Runs, r => r.Text == "Flying" && r.Style == Bold);
        Assert.EndsWith("Flying (Nothing on the ground can touch it.)", text.Plain, StringComparison.Ordinal);
    }

    [Fact]
    public void Brackets_that_explain_nothing_dont_keep_the_reminder_away() =>
        Assert.Contains("It can't be blocked.", Text(P, "Flying (2)").Plain, StringComparison.Ordinal);
}
