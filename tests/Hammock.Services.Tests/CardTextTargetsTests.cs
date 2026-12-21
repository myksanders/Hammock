using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

/// <summary>Which field a double-click on a card's text frame edits (Phase 3 step 6).</summary>
public sealed class CardTextTargetsTests
{
    private static readonly Length Ten = Length.Millimetre(10);
    private readonly Sample _s = new();

    private Project P => _s.Document.Current;

    // A frame of a title (template words and the name), the cost, and the rules.
    private TextLayer Frame()
    {
        var text = TextLayer.Create("Box", Ten, Ten, Ten, Ten, [new LiteralText("Title: "), new FieldText(_s.Name.Id)]);
        var style = text.Paragraphs[0].Style;
        return text with
        {
            Paragraphs =
            [
                text.Paragraphs[0],
                new TextParagraph([new LiteralText("Costs "), new FieldText(_s.Cost.Id)], style),
                new TextParagraph([new FieldText(_s.Rules.Id)], style),
            ],
        };
    }

    private (Template Template, TextLayer Frame) Make()
    {
        var frame = Frame();
        return (Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(frame), frame);
    }

    private Card Card(string? name, string? rules)
    {
        var card = P.Cards[_s.CardIds[0]];
        return card
            .With(_s.Name.Id, name is null ? null : new TextValue(name))
            .With(_s.Rules.Id, rules is null ? null : new TextValue(rules));
    }

    [Fact]
    public void The_clicked_paragraphs_text_field_is_edited_and_every_text_field_of_the_frame_offered()
    {
        var (template, frame) = Make();
        var card = Card("Goblin", "Draw a card.");

        var title = CardTextTargets.At(P, template, card, frame.Id, 0)!;
        var rules = CardTextTargets.At(P, template, card, frame.Id, 2)!;

        Assert.Equal(_s.Name.Id, title.Field);
        Assert.Equal(_s.Rules.Id, rules.Field);
        Assert.Equal([_s.Name.Id, _s.Rules.Id], rules.Fields); // the cost is a number: edited in the grid
        Assert.Equal((card.Id, frame.Id), (rules.Card, rules.Frame));
    }

    [Fact]
    public void A_paragraph_of_other_values_edits_the_frames_first_text_field()
    {
        var (template, frame) = Make();

        Assert.Equal(_s.Name.Id, CardTextTargets.At(P, template, Card("Goblin", "x"), frame.Id, 1)!.Field);
    }

    [Fact]
    public void Paragraphs_left_out_for_empty_fields_are_skipped_when_counting()
    {
        var (template, frame) = Make();

        // No name: the title paragraph doesn't show, so the second drawn is the rules.
        Assert.Equal(_s.Rules.Id, CardTextTargets.At(P, template, Card(null, "Draw a card."), frame.Id, 1)!.Field);
    }

    [Fact]
    public void A_frame_without_text_fields_offers_nothing()
    {
        var cost = TextLayer.Create("Cost", Ten, Ten, Ten, Ten, [new FieldText(_s.Cost.Id)]);
        var words = TextLayer.Create("Words", Ten, Ten, Ten, Ten, [new LiteralText("Fixed")]);
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(cost).AddLayer(words);
        var card = Card("Goblin", null);

        Assert.Null(CardTextTargets.At(P, template, card, cost.Id, 0));
        Assert.Null(CardTextTargets.At(P, template, card, words.Id, 0));
        Assert.Null(CardTextTargets.At(P, template, card, LayerId.New(), 0));
    }
}
