using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

public sealed class BindingTests
{
    private readonly Sample _s = new();
    private readonly TemplateSample _t;
    private readonly FieldDef _colour = FieldDef.Create("Colour", FieldType.Text);
    private readonly Swatch _fire = Swatch.Create("Fire", new CmykColour(0, 80, 90, 0));

    public BindingTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
        _s.Document.Edit("Colour", t =>
        {
            t.AddField(_colour);
            t.AddSwatch(_fire);
        });
    }

    private Project P => _s.Document.Current;

    private Card Unit => P.Cards[_s.CardIds[0]];

    private Card Spell => P.Cards[_s.CardIds[1]];

    private static ShapeOp Background(DisplayList list) => Assert.IsType<ShapeOp>(list.Ops[0]);

    private Template Bound(BoundProperty property, FieldDef field, LayerId? layer = null) =>
        _t.Template.Bind(layer ?? _t.Background.Id, property, field.Id);

    private static Card With(Card card, FieldDef field, FieldValue? value) => card.With(field.Id, value);

    [Fact]
    public void A_fill_bound_to_a_field_takes_the_swatch_the_card_names()
    {
        var list = CardEvaluator.Evaluate(P, Bound(BoundProperty.Fill, _colour), With(Unit, _colour, new TextValue("fire")));

        Assert.Equal(new SolidPaint(_fire.Colour), Background(list).Fill);
    }

    [Fact]
    public void A_field_may_also_hold_an_RGB_or_CMYK_colour()
    {
        var template = Bound(BoundProperty.Fill, _colour);

        var rgb = CardEvaluator.Evaluate(P, template, With(Unit, _colour, new TextValue("#C0392B")));
        var cmyk = CardEvaluator.Evaluate(P, template, With(Unit, _colour, new TextValue("0 70 80 10")));

        Assert.Equal(new SolidPaint(RgbColour.FromHex("#C0392B")), Background(rgb).Fill);
        Assert.Equal(new SolidPaint(new CmykColour(0, 70, 80, 10)), Background(cmyk).Fill);
    }

    [Fact]
    public void An_empty_field_or_a_word_that_names_no_colour_leaves_the_layers_own_fill()
    {
        var template = Bound(BoundProperty.Fill, _colour);

        var empty = CardEvaluator.Evaluate(P, template, Unit);
        var unknown = CardEvaluator.Evaluate(P, template, With(Unit, _colour, new TextValue("Purple")));

        Assert.Equal(_t.Background.Fill, Background(empty).Fill);
        Assert.Equal(_t.Background.Fill, Background(unknown).Fill);
        Assert.Equal(BoundOutcome.NotUnderstood, BoundValues.Read(template.Bindings[0], With(Unit, _colour, new TextValue("Purple")), P.Swatches).Outcome);
    }

    [Fact]
    public void A_choice_field_can_name_the_colour()
    {
        var red = Swatch.Create("Spell", new CmykColour(0, 100, 100, 0));
        _s.Document.Edit("Spell swatch", t => t.AddSwatch(red));
        var template = _t.Template with { Rules = [] };

        var list = CardEvaluator.Evaluate(P, template.Bind(_t.Background.Id, BoundProperty.Fill, _s.Type.Id), Spell);

        Assert.Equal(new SolidPaint(red.Colour), Background(list).Fill);
    }

    [Fact]
    public void A_layer_with_a_show_condition_shows_only_on_cards_that_meet_it()
    {
        var byName = _t.Template.ShowWhen(_t.Title.Id, Condition.Where(new Clause(_colour.Id, Test.IsNotEmpty, [])));
        var byRare = _t.Template.ShowWhen(_t.Title.Id, Condition.Where(Clause.Is(_s.Rare.Id, new YesNoValue(true))));

        Assert.Single(CardEvaluator.Evaluate(P, byName, Unit).Ops);
        Assert.Equal(2, CardEvaluator.Evaluate(P, byName, With(Unit, _colour, new TextValue("x"))).Ops.Count);
        Assert.Single(CardEvaluator.Evaluate(P, byRare, With(Unit, _s.Rare, new YesNoValue(false))).Ops);
        Assert.Equal(2, CardEvaluator.Evaluate(P, byRare, With(Unit, _s.Rare, new YesNoValue(true))).Ops.Count);
    }

    [Fact]
    public void A_show_condition_never_shows_a_layer_its_eye_hides_but_a_variant_rule_still_can()
    {
        var always = Condition.Where(new Clause(_s.Rare.Id, Test.IsEmpty, []));
        var hidden = _t.Template.UpdateLayer(_t.Title.Id, l => l with { Visible = false }).ShowWhen(_t.Title.Id, always);
        Assert.Single(CardEvaluator.Evaluate(P, hidden with { Rules = [] }, Unit).Ops);

        var shown = _t.Template.ShowWhen(_t.Title.Id, Condition.Where(Clause.Is(_s.Rare.Id, new YesNoValue(true)))) with
        {
            Rules = [new VariantRule(Condition.Always, [new ShowLayer(_t.Title.Id, true)])],
        };
        Assert.Equal(2, CardEvaluator.Evaluate(P, shown, Unit).Ops.Count);
    }

    [Fact]
    public void Opacity_comes_from_a_number_in_percent_kept_between_0_and_100()
    {
        var template = Bound(BoundProperty.Opacity, _s.Cost);

        Assert.Equal(0.4, Background(CardEvaluator.Evaluate(P, template, With(Unit, _s.Cost, new NumberValue(40)))).Opacity, 6);
        Assert.Equal(1, Background(CardEvaluator.Evaluate(P, template, With(Unit, _s.Cost, new NumberValue(250)))).Opacity);
        Assert.Equal(1, Background(CardEvaluator.Evaluate(P, template, With(Unit, _s.Cost, new PlaceholderValue("(x)")))).Opacity);
    }

    [Fact]
    public void Outline_and_text_colours_can_be_bound()
    {
        var stroked = _t.Background with { Stroke = Stroke.Solid(RgbColour.Black, Length.Point(1)) };
        var template = _t.Template.UpdateLayer(stroked.Id, _ => stroked)
            .Bind(stroked.Id, BoundProperty.StrokeColour, _colour.Id)
            .Bind(_t.Title.Id, BoundProperty.TextColour, _colour.Id);

        var list = CardEvaluator.Evaluate(P, template, With(Unit, _colour, new TextValue("#00FF00")));

        Assert.Equal(new SolidPaint(RgbColour.FromHex("#00FF00")), Background(list).Stroke!.Paint);
        Assert.Equal(RgbColour.FromHex("#00FF00"), Assert.IsType<TextOp>(list.Ops[1]).Paragraphs[0].Style.Colour);
    }

    [Fact]
    public void A_variant_rule_wins_over_a_binding_of_the_same_property()
    {
        // The sample's rule fills spells blue.
        var template = Bound(BoundProperty.Fill, _colour);

        var list = CardEvaluator.Evaluate(P, template, With(Spell, _colour, new TextValue("Fire")));

        Assert.Equal(new SolidPaint(RgbColour.FromHex("#3355AA")), Background(list).Fill);
    }

    [Fact]
    public void Binding_again_replaces_the_field_and_binding_to_nothing_removes_it()
    {
        var template = Bound(BoundProperty.Fill, _colour).Bind(_t.Background.Id, BoundProperty.Fill, _s.Name.Id);

        Assert.Equal(_s.Name.Id, template.BindingOf(_t.Background.Id, BoundProperty.Fill));
        Assert.Single(template.Bindings);
        Assert.True(template.Bind(_t.Background.Id, BoundProperty.Fill, null).Bindings.IsEmpty);
    }
}
