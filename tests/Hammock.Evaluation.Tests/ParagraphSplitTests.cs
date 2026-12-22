using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

/// <summary>A field's value drawn as paragraphs and bullets in its frame paragraph's style (decision S, ADR 0035).</summary>
public sealed class ParagraphSplitTests
{
    private static readonly Length Ten = Length.Millimetre(10);

    private readonly Sample _s = new();

    public ParagraphSplitTests()
    {
        new TemplateSample(_s).AddTo(_s);
    }

    private Card Unit => _s.Document.Current.Cards[_s.CardIds[0]];

    private static string Words(ParagraphOp p) => string.Concat(p.Content.Runs.Select(r => r.Text));

    // The paragraphs drawn for a frame of a fixed heading, then the rules, then fixed words.
    private IReadOnlyList<ParagraphOp> Drawn(Project project, string rules)
    {
        var frame = TextLayer.Create("Rules", Ten, Ten, Ten, Ten, [new LiteralText("Heading")]);
        frame = frame with
        {
            Paragraphs =
            [
                frame.Paragraphs[0],
                frame.Paragraphs[0] with { Content = [new FieldText(_s.Rules.Id)] },
                frame.Paragraphs[0] with { Content = [new LiteralText("Footer\nstill one")] },
            ],
        };
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(frame);
        return [.. CardEvaluator.Evaluate(project, template, Unit.With(_s.Rules.Id, new TextValue(rules))).Ops.OfType<TextOp>().Single().Paragraphs];
    }

    [Fact]
    public void Each_line_of_a_value_is_a_paragraph_that_carries_on_the_frame_paragraph()
    {
        var drawn = Drawn(_s.Document.Current, "Choose one:\n- Draw a card\n- Gain 2\nThen discard.");

        Assert.Equal(
            [("Heading", false, false), ("Choose one:", false, false), ("Draw a card", true, true), ("Gain 2", true, true), ("Then discard.", true, false), ("Footer\nstill one", false, false)],
            drawn.Select(p => (Words(p), p.Continues, p.Bulleted)));
        Assert.All(drawn.Skip(1).Take(4), p => Assert.Equal(drawn[1].Style, p.Style));
    }

    [Fact]
    public void A_value_that_starts_with_a_bullet_has_no_empty_paragraph_before_it()
    {
        var drawn = Drawn(_s.Document.Current, "- One\n- Two");

        Assert.Equal([("Heading", false, false), ("One", false, true), ("Two", true, true), ("Footer\nstill one", false, false)], drawn.Select(p => (Words(p), p.Continues, p.Bulleted)));
    }

    [Fact]
    public void Keywords_see_the_value_whole_and_are_styled_in_whichever_paragraph_they_fall()
    {
        var flying = Keyword.Create("Flying") with { Reminder = "It can't be blocked.", ShowReminder = ReminderUse.FirstUse };
        var project = _s.Document.Current with { Keywords = [flying] };
        var frame = TextLayer.Create("Rules", Ten, Ten, Ten, Ten, [new FieldText(_s.Rules.Id)]).WithStyles(s => s with { RulesText = true });
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(frame);

        var drawn = CardEvaluator.Evaluate(project, template, Unit.With(_s.Rules.Id, new TextValue("Flying.\n- Flying again."))).Ops.OfType<TextOp>().Single().Paragraphs;

        Assert.Equal(["Flying (It can't be blocked.).", "Flying again."], drawn.Select(Words));
        Assert.All(drawn, p => Assert.Contains(p.Content.Runs, r => r.Text == "Flying" && r.Style is not null));
    }
}
