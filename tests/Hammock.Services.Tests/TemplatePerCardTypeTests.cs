using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

/// <summary>Choosing a template for each kind of card, making the next template from one, and pasting layers between them (ADR 0054).</summary>
public sealed class TemplatePerCardTypeTests
{
    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly FieldDef _type;

    public TemplatePerCardTypeTests()
    {
        _c = new TemplateCommands(_s.Document);
        _type = P.Schema.Fields.First(f => f.Type == FieldType.Choice);
    }

    private Project P => _s.Document.Current;

    private CardSet Set => P.Sets[0];

    private Condition TypeIs(int choice) => Condition.Where(Clause.Is(_type.Id, new ChoiceValue(_type.Choices[choice])));

    private static RectangleLayer Box(string name = "Box", decimal x = 0) =>
        RectangleLayer.Create(name, Length.Point(x), Length.Zero, Length.Point(10), Length.Point(10));

    [Fact]
    public void A_sets_rules_read_as_exceptions_then_a_template_per_value_then_every_other_card()
    {
        var (unit, spell, special) = (_c.NewTemplate(_s.Set, "Unit"), _c.NewTemplate(_s.Set, "Spell"), _c.NewTemplate(_s.Set, "Special"));
        var both = new Condition([TypeIs(0).AllOf[0], new Clause(P.Schema.Fields[0].Id, Test.IsNotEmpty, [])]);
        var set = Set with
        {
            TemplateRules = [new TemplateRule(both, special), new TemplateRule(TypeIs(0), spell), new TemplateRule(TypeIs(1), unit), new TemplateRule(TypeIs(0), unit)],
        };

        var use = TemplateUse.Of(set, P.Schema);

        Assert.Equal(unit, use.EveryOther);
        Assert.Equal(_type.Id, use.ChooseBy);
        Assert.Equal([new TemplateRule(both, special)], use.Exceptions);
        Assert.Equal([new(new ChoiceValue(_type.Choices[0]), spell), new ValueTemplate(new ChoiceValue(_type.Choices[1]), unit)], use.ByValue); // the first rule for a value wins
        foreach (var card in P.Cards.Values)
        {
            Assert.Equal(set.TemplateFor(card), use.Apply(set).TemplateFor(card));
        }
    }

    [Fact]
    public void A_rule_that_every_card_meets_is_the_template_for_every_other_card()
    {
        var (unit, spell) = (_c.NewTemplate(_s.Set, "Unit"), _c.NewTemplate(_s.Set, "Spell"));
        var set = Set with { TemplateRules = [new TemplateRule(TypeIs(0), unit), new TemplateRule(Condition.Always, spell), new TemplateRule(TypeIs(1), unit)] };

        var use = TemplateUse.Of(set, P.Schema);

        Assert.Equal((spell, _type.Id), (use.EveryOther, use.ChooseBy));
        Assert.Empty(use.Exceptions);
        Assert.All(P.Cards.Values, card => Assert.Equal(set.TemplateFor(card), use.Apply(set).TemplateFor(card)));
    }

    [Fact]
    public void Choosing_templates_makes_the_new_ones_and_is_one_undo_step()
    {
        var unit = _c.NewTemplate(_s.Set, "Unit");
        _c.AddLayer(unit, Box());
        var before = P;
        var spell = TemplateId.New();
        var use = new TemplateUse(unit, _type.Id, [new ValueTemplate(new ChoiceValue(_type.Choices[1]), spell)], []);

        _c.ChooseTemplates(_s.Set, use, [new TemplateCopy(spell, unit, "Spell")]);

        Assert.Equal("Spell", P.Templates[spell].Name);
        Assert.Equal("Box", Assert.Single(P.Templates[spell].Layers).Name);
        foreach (var card in P.Cards.Values)
        {
            Assert.Equal(TypeIs(1).Matches(card) ? spell : unit, Set.TemplateFor(card));
        }

        _s.Document.Undo();
        Assert.Equal(before, P);
    }

    [Fact]
    public void A_duplicate_has_everything_the_original_has_under_new_layer_ids_and_shares_its_back()
    {
        var unit = _c.NewTemplate(_s.Set, "Unit");
        var box = Box();
        var group = GroupLayer.Create("Group", [Box("Inside")]);
        _c.AddLayer(unit, box);
        _c.AddLayer(unit, group);
        _c.ShowWhen(unit, group.Layers[0].Id, TypeIs(0));
        _c.SetRules(EditLabels.AddRule, unit, [new VariantRule(TypeIs(1), [new SetOpacity(box.Id, 0.5)])]);
        _c.Apply(EditLabels.EditLayer, unit, t => t with { Guides = [new Guide(GuideAxis.Vertical, Length.Point(9))], Reminders = false });
        var back = _c.NewBack(unit, "Back");
        var rule = TextRule.Create("Numbers", "[0-9]+", new CharacterStyle()) with { Templates = [unit] };
        _s.Document.Edit("Rule", t => t.AddTextRule(rule));

        var made = _c.DuplicateTemplate(unit, "Unit");

        var copy = P.Templates[made];
        var original = P.Templates[unit];
        Assert.Equal("Unit 2", copy.Name);
        Assert.Equal(back, copy.Back);
        Assert.Equal((original.Size, original.Guides, false), (copy.Size, copy.Guides, copy.Reminders));
        Assert.Empty(copy.AllLayers().Select(l => l.Id).Intersect(original.AllLayers().Select(l => l.Id)));
        Assert.Equal(original.AllLayers().Select(l => l.Name), copy.AllLayers().Select(l => l.Name));
        Assert.Equal(TypeIs(0), copy.ShowConditionOf(copy.AllLayers().Single(l => l.Name == "Inside").Id));
        Assert.Equal(copy.Layers[0].Id, Assert.Single(Assert.Single(copy.Rules).Changes).Layer);
        Assert.Equal([unit, copy.Id], P.TextRules.Single(r => r.Id == rule.Id).Templates!.Value);
    }

    [Fact]
    public void A_duplicate_is_used_by_a_set_that_has_no_template()
    {
        var unit = _c.NewTemplate(_s.Set, "Unit");
        _c.UseTemplate(_s.Set, null);

        Assert.Equal(_c.DuplicateTemplate(unit, "Unit", _s.Set), Set.Template);
        _c.DuplicateTemplate(unit, "Unit", _s.Set);
        Assert.Equal("Unit 2", P.Templates[Set.Template!.Value].Name);
    }

    [Fact]
    public void Pasted_layers_land_where_they_were_with_what_the_template_says_about_them()
    {
        var (unit, spell) = (_c.NewTemplate(_s.Set, "Unit"), _c.NewTemplate(_s.Set, "Spell"));
        var inside = Box("Inside", x: 5);
        var group = GroupLayer.Create("Group", [inside]) with { Transform = Transform.Identity with { X = Length.Point(20), Rotation = 90 } };
        _c.AddLayer(unit, Box("Under"));
        _c.AddLayer(unit, group);
        _c.ShowWhen(unit, inside.Id, TypeIs(0));
        _c.SetRules(EditLabels.AddRule, unit, [new VariantRule(TypeIs(1), [new SetOpacity(inside.Id, 0.5), new SetOpacity(group.Id, 0.1)])]);
        _c.AddLayer(spell, Box("Frame"));

        var copied = LayerClipboard.Copy(P.Templates[unit], [inside.Id]);
        var pasted = Assert.Single(_c.Paste(spell, copied, null, n => n + " copy"));

        var (from, to) = (P.Templates[unit], P.Templates[spell]);
        Assert.Equal(["Frame", "Inside"], to.Layers.Select(l => l.Name));
        var (a, b) = (LayerGeometry.CardBounds(from, inside.Id), LayerGeometry.CardBounds(to, pasted));
        Assert.Equal((a.X, a.Y, a.Width, a.Height), (b.X, b.Y, b.Width, b.Height));
        Assert.Equal(TypeIs(0), to.ShowConditionOf(pasted));
        Assert.Equal(new VariantRule(TypeIs(1), [new SetOpacity(pasted, 0.5)]), Assert.Single(to.Rules));
        Assert.Equal(EditLabels.PasteLayers, _s.Document.UndoLabel);

        // Pasted again, the rule for those cards takes the new copy too, and the name says it is a copy.
        var again = Assert.Single(_c.Paste(spell, copied, null, n => n + " copy"));
        Assert.Equal("Inside copy", P.Templates[spell].FindLayer(again)!.Name);
        Assert.Equal(2, Assert.Single(P.Templates[spell].Rules).Changes.Count);
    }

    [Fact]
    public void Pasted_rules_keep_their_order_since_a_later_one_wins()
    {
        var (unit, spell) = (_c.NewTemplate(_s.Set, "Unit"), _c.NewTemplate(_s.Set, "Spell"));
        var (box, other) = (Box(), Box("Other"));
        _c.AddLayer(unit, box);
        _c.AddLayer(spell, other);
        _c.SetRules(EditLabels.AddRule, unit, [new VariantRule(Condition.Always, [new SetOpacity(box.Id, 0.5)]), new VariantRule(TypeIs(0), [new SetOpacity(box.Id, 1)])]);
        _c.SetRules(EditLabels.AddRule, spell, [new VariantRule(TypeIs(0), [new SetOpacity(other.Id, 0.2)]), new VariantRule(Condition.Always, [new SetOpacity(other.Id, 0.3)])]);

        var pasted = Assert.Single(_c.Paste(spell, LayerClipboard.Copy(P.Templates[unit], [box.Id]), null, n => n));

        var changes = P.Templates[spell].Rules.SelectMany(r => r.Changes).OfType<SetOpacity>().Where(c => c.Layer == pasted).Select(c => c.Opacity);
        Assert.Equal([0.5, 1], changes);
    }

    [Fact]
    public void Pasting_after_a_field_was_deleted_leaves_out_what_followed_it()
    {
        var unit = _c.NewTemplate(_s.Set, "Unit");
        var box = Box();
        _c.AddLayer(unit, box);
        _c.ShowWhen(unit, box.Id, TypeIs(0));
        var copied = LayerClipboard.Copy(P.Templates[unit], [box.Id]);
        new ProjectCommands(_s.Document).DeleteField(_type.Id);

        var pasted = Assert.Single(_c.Paste(unit, copied, null, n => n + " copy"));

        Assert.Null(P.Templates[unit].ShowConditionOf(pasted));
    }

    [Fact]
    public void Cutting_takes_the_layers_out_as_one_undo_step()
    {
        var unit = _c.NewTemplate(_s.Set, "Unit");
        var (a, b) = (Box("A"), Box("B"));
        _c.AddLayer(unit, a);
        _c.AddLayer(unit, b);

        _c.Cut(unit, [a.Id, b.Id]);

        Assert.Empty(P.Templates[unit].Layers);
        _s.Document.Undo();
        Assert.Equal(2, P.Templates[unit].Layers.Count);
    }

    [Fact]
    public void A_front_turns_on_its_side_and_its_back_can_stay_upright()
    {
        var unit = _c.NewTemplate(_s.Set, "Unit");
        var back = _c.NewBack(unit, "Back");
        var upright = P.Templates[unit].Size;

        _c.Turn(unit);

        Assert.Equal(new PhysicalSize(upright.Height, upright.Width), P.Templates[unit].Size);
        Assert.Equal(upright, P.Templates[back].Size);
        _c.Turn(unit);
        Assert.Equal(upright, P.Templates[unit].Size);
        Assert.Throws<InvalidEditException>(() => _c.Apply(EditLabels.EditLayer, unit, t => t with { Size = new PhysicalSize(upright.Width, upright.Width) }));
    }
}
