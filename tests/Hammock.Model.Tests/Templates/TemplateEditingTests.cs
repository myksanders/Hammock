using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Templates;

public sealed class TemplateEditingTests
{
    private readonly Sample _s = new();
    private readonly TemplateSample _t;
    private readonly List<ChangeSet> _changes = [];

    public TemplateEditingTests()
    {
        _t = new TemplateSample(_s);
        _s.Document.Changed += (_, c) => _changes.Add(c);
    }

    private Document Doc => _s.Document;

    [Fact]
    public void Adding_a_template_reports_it_and_undo_takes_it_away()
    {
        var before = Sample.Fingerprint(Doc.Current);
        _t.AddTo(_s);

        Assert.Equal([_t.Template.Id], _changes[0].Templates.Added);
        Assert.Equal(_t.Template, Doc.Current.FindTemplate(_t.Template.Id));
        Assert.Equal(_t.Template.Id, Doc.Current.Sets[0].Template);

        Doc.Undo();
        Assert.Equal([_t.Template.Id], _changes[1].Templates.Removed);
        Assert.Equal(before, Sample.Fingerprint(Doc.Current));
        Assert.Empty(Doc.Current.Templates);
    }

    [Fact]
    public void Editing_a_layer_reports_the_template_as_changed_and_undo_restores_it()
    {
        _t.AddTo(_s);
        var before = Sample.Fingerprint(Doc.Current);

        Doc.Edit("Fade", t => t.UpdateTemplate(_t.Template.Id, x => x.UpdateLayer(_t.Title.Id, l => l with { Opacity = 0.25 })));

        Assert.Equal([_t.Template.Id], _changes[^1].Templates.Changed);
        Assert.NotEqual(before, Sample.Fingerprint(Doc.Current));
        Doc.Undo();
        Assert.Equal(before, Sample.Fingerprint(Doc.Current));
    }

    [Fact]
    public void A_template_cannot_change_its_id_or_be_added_twice()
    {
        _t.AddTo(_s);

        Assert.Throws<ArgumentException>(() => Doc.Edit("Again", t => t.AddTemplate(_t.Template)));
        Assert.ThrowsAny<Exception>(() => Doc.Edit("Re-id", t => t.UpdateTemplate(_t.Template.Id, x => x with { Id = TemplateId.New() })));
        Assert.Throws<KeyNotFoundException>(() => Doc.Edit("Missing", t => t.RemoveTemplate(TemplateId.New())));
    }

    [Fact]
    public void A_template_in_use_by_a_set_cannot_be_removed()
    {
        _t.AddTo(_s);

        Assert.Throws<InvalidEditException>(() => Doc.Edit("Remove", t => t.RemoveTemplate(_t.Template.Id)));
        Assert.True(Doc.Edit("Remove", t =>
        {
            t.UpdateSet(t.Project.Sets[0] with { Template = null });
            t.RemoveTemplate(_t.Template.Id);
        }));
    }

    [Fact]
    public void Renaming_choices_updates_variant_rules_and_set_template_rules()
    {
        _t.AddTo(_s);
        var spell = Condition.Where(Clause.Is(_s.Type.Id, new ChoiceValue("Spell")));
        Doc.Edit("Rule", t => t.UpdateSet(t.Project.Sets[0] with { TemplateRules = [new TemplateRule(spell, _t.Template.Id)] }));

        Doc.Edit("Rename choice", t =>
        {
            t.UpdateField(_s.Type with { Choices = ["Unit", "Sorcery"] });
            foreach (var card in t.Project.Cards.Values.Where(c => c.Get(_s.Type.Id) is ChoiceValue { Choice: "Spell" }))
            {
                t.SetValue(card.Id, _s.Type.Id, new ChoiceValue("Sorcery"));
            }

            t.RenameChoicesInRules(_s.Type.Id, c => c == "Spell" ? "Sorcery" : c);
        });

        var sorcery = Condition.Where(Clause.Is(_s.Type.Id, new ChoiceValue("Sorcery")));
        Assert.Equal(sorcery, Doc.Current.Templates[_t.Template.Id].Rules[0].When);
        Assert.Equal(sorcery, Doc.Current.Sets[0].TemplateRules[0].When);
    }

    [Fact]
    public void Merged_choices_in_a_rule_appear_once()
    {
        var both = Condition.Where(new Clause(_s.Type.Id, Test.IsOneOf, [new ChoiceValue("Unit"), new ChoiceValue("Spell")]));
        var template = _t.Template with { Rules = [new VariantRule(both, [])] };
        Doc.Edit("Add", t => t.AddTemplate(template));

        Doc.Edit("Merge", t =>
        {
            t.UpdateField(_s.Type with { Choices = ["Unit"] });
            foreach (var card in t.Project.Cards.Values.Where(c => c.Get(_s.Type.Id) is ChoiceValue { Choice: "Spell" }))
            {
                t.SetValue(card.Id, _s.Type.Id, new ChoiceValue("Unit"));
            }

            t.RenameChoicesInRules(_s.Type.Id, _ => "Unit");
        });

        Assert.Equal([new ChoiceValue("Unit")], Doc.Current.Templates[template.Id].Rules[0].When.AllOf[0].Values);
    }

    [Fact]
    public void Template_changes_are_found_by_comparing_two_projects()
    {
        var before = Doc.Current;
        _t.AddTo(_s);
        var changes = ChangeSet.Compare(before, Doc.Current);

        Assert.Equal([_t.Template.Id], changes.Templates.Added);
        Assert.Equal([_t.Template.Id], changes.Inverse(ChangeKind.Undo).Templates.Removed);
        Assert.False(changes.IsEmpty);
    }

    [Fact]
    public void A_new_template_starts_empty_with_standard_guides()
    {
        var template = Template.Create("Blank", PhysicalSize.Cards.Tarot);

        Assert.Empty(template.Layers);
        Assert.Equal(Length.Millimetre(3), template.Bleed);
        Assert.Equal(Length.Millimetre(3), template.SafeMargin);
    }
}
