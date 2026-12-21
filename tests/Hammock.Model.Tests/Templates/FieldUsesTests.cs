using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;

namespace Hammock.Model.Tests.Templates;

public sealed class FieldUsesTests
{
    private readonly Sample _s = new();
    private readonly TemplateSample _t;

    public FieldUsesTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
    }

    private Project P => _s.Document.Current;

    private Template Template => P.Templates[_t.Template.Id];

    private void Change(Func<Template, Template> change) => Assert.True(_s.Document.Edit("Change", t => t.UpdateTemplate(_t.Template.Id, change)));

    [Fact]
    public void A_binding_to_a_field_of_the_wrong_type_is_refused()
    {
        Assert.Throws<InvalidEditException>(() =>
            _s.Document.Edit("Bad", t => t.UpdateTemplate(_t.Template.Id, x => x.Bind(_t.Background.Id, BoundProperty.Opacity, _s.Name.Id))));
    }

    [Fact]
    public void A_binding_a_layer_kind_has_no_such_property_for_is_refused()
    {
        Assert.Throws<InvalidEditException>(() =>
            _s.Document.Edit("Bad", t => t.UpdateTemplate(_t.Template.Id, x => x.Bind(_t.Title.Id, BoundProperty.Fill, _s.Name.Id))));
    }

    [Fact]
    public void Removing_a_layer_removes_its_bindings_and_show_condition()
    {
        Change(x => x.Bind(_t.Title.Id, BoundProperty.Opacity, _s.Cost.Id).ShowWhen(_t.Title.Id, Condition.Where(Clause.Is(_s.Rare.Id, new YesNoValue(true)))));

        Change(x => x.RemoveLayer(_t.Title.Id));

        Assert.True(Template.Bindings.IsEmpty);
        Assert.True(Template.ShowConditions.IsEmpty);
    }

    [Fact]
    public void Deleting_a_field_a_show_condition_tests_lists_it_and_the_layer_shows_on_every_card_again()
    {
        Change(x => x.ShowWhen(_t.Title.Id, Condition.Where(Clause.Is(_s.Rare.Id, new YesNoValue(true)))));
        var schema = new Schema(P.Schema.Fields.Remove(P.Schema.Find(_s.Rare.Id)!));

        Assert.Contains(new FieldUse(FieldUseKind.ShowCondition, _t.Template.Name, _t.Title.Name), FieldUses.Broken(P, schema));
        Assert.True(FieldUses.Repair(Template, schema).ShowConditions.IsEmpty);
    }

    [Fact]
    public void Deleting_a_field_lists_the_text_bindings_and_rules_that_use_it()
    {
        Change(x => x.Bind(_t.Background.Id, BoundProperty.Fill, _s.Type.Id));
        var schema = new Schema(P.Schema.Fields.RemoveAll(f => f.Id == _s.Type.Id));

        var uses = FieldUses.Broken(P, schema);

        Assert.Equal(
            [new FieldUse(FieldUseKind.Binding, "Unit frame", "Background", Property: BoundProperty.Fill), new FieldUse(FieldUseKind.VariantRule, "Unit frame", Rule: 1)],
            uses);
        Assert.Equal([new FieldUse(FieldUseKind.Text, "Unit frame", "Title")], FieldUses.Broken(P, new Schema(P.Schema.Fields.RemoveAll(f => f.Id == _s.Name.Id))));
    }

    [Fact]
    public void Deleting_a_field_with_its_uses_is_one_edit_that_undo_reverses()
    {
        Change(x => x.Bind(_t.Background.Id, BoundProperty.Fill, _s.Type.Id));
        var before = P;

        Assert.True(_s.Document.Edit("Delete", t =>
        {
            t.RemoveField(_s.Type.Id);
            t.FitTemplatesToSchema();
        }));

        Assert.True(Template.Bindings.IsEmpty);
        Assert.True(Template.Rules.IsEmpty);
        _s.Document.Undo();
        Assert.Equal(before, P);
    }

    [Fact]
    public void Text_loses_only_the_deleted_fields_words()
    {
        Change(x => x.UpdateLayer(_t.Title.Id, l => ((TextLayer)l) with { Paragraphs = [((TextLayer)l).Paragraphs[0] with { Content = [new LiteralText("Cost "), new FieldText(_s.Cost.Id), new FieldText(_s.Name.Id)] }] }));

        Assert.True(_s.Document.Edit("Delete", t =>
        {
            t.RemoveField(_s.Name.Id);
            t.FitTemplatesToSchema();
        }));

        Assert.Equal([new LiteralText("Cost "), new FieldText(_s.Cost.Id)], ((TextLayer)Template.FindLayer(_t.Title.Id)!).Paragraphs[0].Content);
    }

    [Fact]
    public void Removing_a_choice_narrows_an_is_one_of_rule_and_removes_a_rule_that_needs_it()
    {
        var oneOf = new VariantRule(new Condition([new Clause(_s.Type.Id, Test.IsOneOf, [new ChoiceValue("Unit"), new ChoiceValue("Spell")])]), []);
        Change(x => x with { Rules = x.Rules.Add(oneOf) });
        var type = _s.Type with { Choices = ["Unit"] };
        var schema = new Schema(P.Schema.Fields.Replace(P.Schema.Find(_s.Type.Id)!, type));

        Assert.Equal(
            [new FieldUse(FieldUseKind.VariantRule, "Unit frame", Rule: 1), new FieldUse(FieldUseKind.VariantRule, "Unit frame", Rule: 2, Removed: false)],
            FieldUses.Broken(P, schema));

        var repaired = FieldUses.Repair(Template, schema);
        var rule = Assert.Single(repaired.Rules);
        Assert.Equal([new ChoiceValue("Unit")], rule.When.AllOf[0].Values);
    }

    [Fact]
    public void A_template_rule_of_a_set_that_uses_the_field_goes_too()
    {
        _s.Document.Edit("Rule", t => t.UpdateSet(t.Project.Sets[0] with
        {
            TemplateRules = [new TemplateRule(Condition.Where(Clause.IsEmpty(_s.Rare.Id)), _t.Template.Id)],
        }));
        var schema = new Schema(P.Schema.Fields.RemoveAll(f => f.Id == _s.Rare.Id));

        Assert.Equal([new FieldUse(FieldUseKind.TemplateRule, "Core set", Rule: 1)], FieldUses.Broken(P, schema));
        Assert.True(FieldUses.Repair(P.Sets[0], schema).TemplateRules.IsEmpty);
    }

    [Fact]
    public void A_change_of_type_drops_bindings_the_new_type_cant_give()
    {
        Change(x => x.Bind(_t.Background.Id, BoundProperty.Opacity, _s.Cost.Id).Bind(_t.Title.Id, BoundProperty.TextColour, _s.Name.Id));
        var schema = new Schema(P.Schema.Fields.Replace(P.Schema.Find(_s.Cost.Id)!, _s.Cost with { Type = FieldType.Text }));

        var repaired = FieldUses.Repair(Template, schema);

        Assert.Equal([new Binding(_t.Title.Id, BoundProperty.TextColour, _s.Name.Id)], repaired.Bindings);
    }

    [Fact]
    public void A_project_that_fits_its_schema_needs_no_repair()
    {
        Assert.Empty(FieldUses.Broken(P, P.Schema));
        Assert.Same(Template, FieldUses.Repair(Template, P.Schema));
    }
}
