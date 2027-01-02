using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;
using static Hammock.Model.Units.PhysicalSize;

namespace Hammock.Services.Tests;

/// <summary>Giving cards another size: the design, the backs, the text and the art go along (ADR 0065).</summary>
public sealed class CardResizeTests
{
    private readonly Sample _s = new(4);
    private readonly ProjectCommands _c;
    private readonly TemplateCommands _t;

    public CardResizeTests() => (_c, _t) = (new ProjectCommands(_s.Document), new TemplateCommands(_s.Document));

    private Project P => _s.Document.Current;

    private static Length Mm(double mm) => Length.From(mm, LengthUnit.Millimetre);

    // A background past the bleed, art across the top, a name in the middle and a box of rules near the bottom.
    private TemplateId Frame(string name, SetId? set = null)
    {
        var id = _t.NewTemplate(set ?? _s.Set, name);
        _s.Document.Edit("Draw", t => t.UpdateTemplate(id, x => x with
        {
            Layers =
            [
                RectangleLayer.Create("Mount", Mm(-3), Mm(-3), Mm(69), Mm(94)),
                ArtFrameLayer.Create("Art", Mm(4), Mm(4), Mm(55), Mm(40)),
                TextLayer.Create("Name", Mm(8), Mm(46), Mm(47), Mm(8), [new FieldText(_s.Name.Id)]),
                RectangleLayer.Create("Rules", Mm(4), Mm(56), Mm(55), Mm(28)),
            ],
        }));
        return id;
    }

    private RectD Box(TemplateId template, string layer)
    {
        var t = P.Templates[template];
        var b = LayerGeometry.CardBounds(t, t.AllLayers().Single(l => l.Name == layer).Id);
        const double mm = 72 / 25.4;
        return new RectD(b.X / mm, b.Y / mm, b.Width / mm, b.Height / mm);
    }

    private static void Near(RectD expected, RectD actual)
    {
        Assert.Equal(expected.X, actual.X, 0.05);
        Assert.Equal(expected.Y, actual.Y, 0.05);
        Assert.Equal(expected.Width, actual.Width, 0.05);
        Assert.Equal(expected.Height, actual.Height, 0.05);
    }

    private CardResize Resize(PhysicalSize size, TemplateId? only = null, ResizeDesign design = ResizeDesign.Scale) =>
        CardResize.Of(P, _s.Set, only, size, design);

    [Fact]
    public void A_new_size_reaches_the_cards_and_their_design()
    {
        var unit = Frame("Unit");

        _c.ChangeCardSize(Resize(Cards.Tarot));

        Assert.Equal(Cards.Tarot, P.Sets[0].CardSize);
        Assert.Equal(Cards.Tarot, P.Templates[unit].Size);
        Near(new RectD(-3, -3, 76, 126), Box(unit, "Mount"));
        var scale = 70.0 / 63;
        var top = (120 - (88 * scale)) / 2;
        Near(new RectD(4 * scale, top + (4 * scale), 55 * scale, 40 * scale), Box(unit, "Art"));
        Assert.Equal(EditLabels.ChangeCardSize, _s.Document.UndoLabel);

        _s.Document.Undo();
        Assert.Equal((Cards.Poker, Cards.Poker), (P.Sets[0].CardSize, P.Templates[unit].Size));
    }

    [Theory]
    [InlineData(ResizeDesign.Scale)]
    [InlineData(ResizeDesign.Keep)]
    public void Going_to_another_size_and_back_returns_the_same_design(ResizeDesign design)
    {
        var unit = Frame("Unit");
        string[] layers = ["Mount", "Art", "Name", "Rules"];
        foreach (var other in (PhysicalSize[])[Cards.Tarot, Cards.UsPoker, Cards.Jumbo])
        {
            var before = layers.Select(l => Box(unit, l)).ToList();

            _c.ChangeCardSize(Resize(other, design: design));
            _c.ChangeCardSize(Resize(Cards.Poker, design: design));

            Assert.Equal(Template.StandardBleed, P.Templates[unit].Bleed);
            foreach (var (layer, was) in layers.Zip(before))
            {
                Near(was, Box(unit, layer));
            }
        }
    }

    [Fact]
    public void Kept_layers_stay_their_size_in_the_middle_and_backgrounds_still_fill_the_card()
    {
        var unit = Frame("Unit");

        _c.ChangeCardSize(Resize(Cards.Tarot, design: ResizeDesign.Keep));

        Near(new RectD(4 + 3.5, 4 + 16, 55, 40), Box(unit, "Art"));
        Near(new RectD(-3, -3, 76, 126), Box(unit, "Mount"));
        Assert.Equal(TextStyle.Default.Size, P.Templates[unit].Paragraphs().Single().Style.Size);
    }

    [Fact]
    public void A_sideways_template_stays_sideways()
    {
        var unit = Frame("Unit");
        var site = Frame("Site");
        _t.Turn(site);
        UseFor("Spell", site);

        _c.ChangeCardSize(Resize(Cards.Tarot));

        Assert.Equal(Cards.Tarot, P.Templates[unit].Size);
        Assert.Equal(Cards.Tarot.Rotated, P.Templates[site].Size);

        // A set can be made of wide cards too: then it is the upright one that differs.
        _c.ChangeCardSize(Resize(Cards.Tarot.Rotated));
        Assert.Equal(Cards.Tarot.Rotated, P.Templates[unit].Size);
        Assert.Equal(Cards.Tarot, P.Templates[site].Size);
    }

    private void UseFor(string type, TemplateId template) => _s.Document.Edit("Use", t => t.UpdateSet(P.Sets[0] with
    {
        TemplateRules = P.Sets[0].TemplateRules.Add(new TemplateRule(Condition.Where(new Clause(_s.Type.Id, Test.Is, [new ChoiceValue(type)])), template)),
    }));

    [Fact]
    public void One_template_can_have_a_size_of_its_own_and_keeps_it_when_the_set_changes()
    {
        var unit = Frame("Unit");
        var boss = Frame("Boss");
        UseFor("Spell", boss);

        _c.ChangeCardSize(Resize(Cards.Jumbo, boss));

        Assert.Equal((Cards.Poker, Cards.Poker, Cards.Jumbo), (P.Sets[0].CardSize, P.Templates[unit].Size, P.Templates[boss].Size));
        var whole = Resize(Cards.Tarot);
        Assert.Equal([unit], whole.Fronts);
        Assert.Equal([boss], whole.OwnSize);

        _c.ChangeCardSize(whole);
        Assert.Equal((Cards.Tarot, Cards.Jumbo), (P.Templates[unit].Size, P.Templates[boss].Size));
    }

    [Fact]
    public void A_back_changes_with_its_front_and_one_shared_with_other_cards_is_copied()
    {
        var unit = Frame("Unit");
        var boss = Frame("Boss");
        UseFor("Spell", boss);
        var back = _t.NewBack(unit, "Back");
        _t.UseBack(boss, back);

        _c.ChangeCardSize(Resize(Cards.Tarot, boss));

        Assert.Equal(back, P.Templates[unit].Back);
        Assert.Equal(Cards.Poker, P.Templates[back].Size);
        var own = P.Templates[boss].Back!.Value;
        Assert.NotEqual(back, own);
        Assert.Equal((Cards.Tarot, "Back 2"), (P.Templates[own].Size, P.Templates[own].Name));

        // All of its cards: the back itself changes, and nothing is copied.
        _s.Document.Undo();
        _c.ChangeCardSize(Resize(Cards.Tarot));
        Assert.Equal((back, back), (P.Templates[unit].Back, P.Templates[boss].Back));
        Assert.Equal(Cards.Tarot, P.Templates[back].Size);
        Assert.Equal(3, P.Templates.Count);
    }

    [Fact]
    public void A_template_another_set_uses_is_copied_so_that_sets_cards_stay_as_they_are()
    {
        var unit = Frame("Unit");
        var other = _c.AddSet("Expansion");
        _t.UseTemplate(other, unit);

        var resize = Resize(Cards.Tarot);
        Assert.Equal([unit], resize.Copied);
        var copies = _c.ChangeCardSize(resize);

        Assert.Equal(copies[unit], P.FindSet(_s.Set)!.Template);
        Assert.Equal(unit, P.FindSet(other)!.Template);
        Assert.Equal((Cards.Poker, Cards.Tarot), (P.Templates[unit].Size, P.Templates[copies[unit]].Size));
    }

    [Fact]
    public void A_paragraph_style_only_these_cards_use_is_scaled_and_the_text_stays_linked()
    {
        var unit = Frame("Unit");
        var style = Link("Rules", unit);

        _c.ChangeCardSize(Resize(Cards.Tarot));

        Assert.Equal(10, P.ParagraphStyles.Single().Style.Size.Points);
        var text = P.Templates[unit].Paragraphs().Single();
        Assert.Equal((style, 10.0), (text.Linked, text.Style.Size.Points));
    }

    [Fact]
    public void A_paragraph_style_other_cards_use_stays_as_it_is()
    {
        var unit = Frame("Unit");
        var boss = Frame("Boss");
        UseFor("Spell", boss);
        var style = Link("Rules", unit, boss);

        var resize = Resize(Cards.Tarot, boss);
        Assert.Equal([style], resize.Unlinked);
        _c.ChangeCardSize(resize);

        Assert.Equal(9, P.ParagraphStyles.Single().Style.Size.Points);
        Assert.Equal(style, P.Templates[unit].Paragraphs().Single().Linked);
        var text = P.Templates[boss].Paragraphs().Single();
        Assert.Equal((null, 10.0), (text.Linked, text.Style.Size.Points));
        Assert.Empty(Resize(Cards.Jumbo, unit, ResizeDesign.Keep).Unlinked);
    }

    private ParagraphStyleId Link(string name, params TemplateId[] templates)
    {
        var style = new ParagraphStyle(ParagraphStyleId.New(), name, TextStyle.Default with { Size = Length.Point(9) });
        _s.Document.Edit("Link", t =>
        {
            t.AddParagraphStyle(style);
            foreach (var template in templates)
            {
                t.UpdateTemplate(template, x => x.MapParagraphs(p => p with { Linked = style.Id, Style = style.Style }));
            }
        });
        return style.Id;
    }

    [Fact]
    public void Art_placed_by_hand_moves_with_its_frame()
    {
        Frame("Unit");
        var card = _s.CardIds[0];
        _s.Document.Edit("Place", t => t.UpdateCard(card, c => c.WithArt(new CardArt(Crop: new ArtCrop(new LengthPoint(Mm(-10), Mm(-5)), 0.5)))));

        _c.ChangeCardSize(Resize(Cards.Tarot));

        var crop = P.Cards[card].Art!.Crop!;
        var scale = 70.0 / 63;
        Assert.Equal(0.5 * scale, crop.Scale, 1e-6);
        Assert.Equal(-10 * scale, crop.Offset.X.Points / (72 / 25.4), 0.01);
        Assert.Equal(-5 * scale, crop.Offset.Y.Points / (72 / 25.4), 0.01);

        _c.ChangeCardSize(Resize(Cards.Poker));
        Assert.Equal(0.5, P.Cards[card].Art!.Crop!.Scale, 1e-3);
    }

    [Fact]
    public void Art_that_covered_a_frame_to_the_cards_edges_still_covers_it()
    {
        var unit = _t.NewTemplate(_s.Set, "Full art");
        _s.Document.Edit("Draw", t => t.UpdateTemplate(unit, x => x with { Layers = [ArtFrameLayer.Create("Art", Mm(-3), Mm(-3), Mm(69), Mm(94))] }));
        var card = _s.CardIds[0];
        _s.Document.Edit("Place", t => t.UpdateCard(card, c => c.WithArt(new CardArt(Crop: new ArtCrop(new LengthPoint(Mm(0), Mm(0)), 1)))));

        _c.ChangeCardSize(Resize(Cards.Tarot));

        // Art the size of the old frame, to cover the new one: 76 × 126 mm.
        var crop = P.Cards[card].Art!.Crop!;
        Assert.True(crop.Offset.X <= Mm(0.01) && crop.Offset.Y <= Mm(0.01), $"{crop}");
        Assert.True((69 * crop.Scale) + (crop.Offset.X.Points * 25.4 / 72) >= 75.99, $"{crop}");
        Assert.True((94 * crop.Scale) + (crop.Offset.Y.Points * 25.4 / 72) >= 125.99, $"{crop}");
    }

    [Fact]
    public void A_set_whose_size_was_changed_without_its_cards_can_be_put_right()
    {
        var unit = Frame("Unit");
        _s.Document.Edit("Before 0.24", t => t.UpdateSet(P.Sets[0] with { CardSize = Cards.Tarot }));

        var resize = Resize(Cards.Tarot);
        Assert.True(resize.IsChange);
        _c.ChangeCardSize(resize);

        Assert.Equal(Cards.Tarot, P.Templates[unit].Size);
        Assert.False(Resize(Cards.Tarot).IsChange);
    }

    [Fact]
    public void Text_that_was_one_size_on_two_kinds_of_card_still_is()
    {
        var unit = Frame("Unit");
        var plain = _t.NewTemplate(_s.Set, "Plain");
        _s.Document.Edit("Draw", t => t.UpdateTemplate(plain, x => x with { Layers = [TextLayer.Create("Name", Mm(5), Mm(30), Mm(53), Mm(8), [new FieldText(_s.Name.Id)])] }));
        UseFor("Spell", plain);

        _c.ChangeCardSize(Resize(Cards.Square));

        Assert.Equal(P.Templates[unit].Paragraphs().Single().Style.Size, P.Templates[plain].Paragraphs().Single().Style.Size);
    }
}
