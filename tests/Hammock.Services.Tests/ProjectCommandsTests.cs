using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

public sealed class ProjectCommandsTests
{
    private readonly Sample _s = new(cards: 4);
    private readonly ProjectCommands _c;

    public ProjectCommandsTests() => _c = new ProjectCommands(_s.Document);

    private Project P => _s.Document.Current;

    [Fact]
    public void Each_command_is_one_undo_step_labelled_with_its_key()
    {
        _c.RenameField(_s.Name.Id, "Title");

        Assert.Equal(EditLabels.RenameField, _s.Document.UndoLabel);
        Assert.Equal(1, _s.Document.UndoCount);
    }

    [Fact]
    public void Renaming_a_field_keeps_its_data()
    {
        var name = P.Cards[_s.CardIds[0]].Get(_s.Name.Id);

        _c.RenameField(_s.Name.Id, "  Title ");

        Assert.Equal("Title", P.Schema.Find(_s.Name.Id)!.Name);
        Assert.Equal(name, P.Cards[_s.CardIds[0]].Get(_s.Name.Id));
    }

    [Theory]
    [InlineData("", NameCheck.Empty)]
    [InlineData("   ", NameCheck.Empty)]
    [InlineData("cost", NameCheck.Taken)]
    [InlineData(" Cost ", NameCheck.Taken)]
    [InlineData("Flavour", NameCheck.Ok)]
    public void Field_names_are_checked_as_typed(string name, NameCheck expected) =>
        Assert.Equal(expected, _c.CheckFieldName(name));

    [Fact]
    public void A_field_may_keep_its_own_name_in_another_case()
    {
        Assert.Equal(NameCheck.Ok, _c.CheckFieldName("COST", renaming: _s.Cost.Id));
        _c.RenameField(_s.Cost.Id, "COST");
        Assert.Equal("COST", P.Schema.Find(_s.Cost.Id)!.Name);
    }

    [Fact]
    public void A_taken_name_is_refused_and_changes_nothing()
    {
        var before = P;

        Assert.Throws<InvalidEditException>(() => _c.RenameField(_s.Name.Id, "cost"));

        Assert.Same(before, P);
    }

    [Fact]
    public void New_things_get_free_names()
    {
        Assert.Equal("Flavour", _c.FreeFieldName("Flavour"));
        Assert.Equal("Cost 2", _c.FreeFieldName("Cost"));
        _c.AddField("Cost 2", FieldType.Number);
        Assert.Equal("Cost 3", _c.FreeFieldName("Cost"));
        Assert.Equal("Core set 2", _c.FreeSetName("Core set"));
    }

    [Fact]
    public void Deleting_a_field_reports_what_it_holds_and_undo_brings_it_back()
    {
        var before = P;
        Assert.Equal(4, _c.CountValues(_s.Cost.Id));

        _c.DeleteField(_s.Cost.Id);
        Assert.Null(P.Schema.Find(_s.Cost.Id));

        _s.Document.Undo();
        Assert.Same(before, P);
    }

    [Fact]
    public void Renaming_a_choice_renames_it_on_every_card()
    {
        var units = P.Cards.Values.Where(c => c.Get(_s.Type.Id) is ChoiceValue { Choice: "Unit" }).Select(c => c.Id).ToList();
        _c.SetValue(_s.CardIds[0], _s.Keywords.Id, new MultiChoiceValue(["Fast", "Guard"]));

        _c.RenameChoice(_s.Type.Id, "Unit", "Creature");
        _c.RenameChoice(_s.Keywords.Id, "Fast", "Quick");

        Assert.Equal(["Creature", "Spell"], P.Schema.Find(_s.Type.Id)!.Choices);
        Assert.All(units, id => Assert.Equal(new ChoiceValue("Creature"), P.Cards[id].Get(_s.Type.Id)));
        Assert.Equal(new MultiChoiceValue(["Quick", "Guard"]), P.Cards[_s.CardIds[0]].Get(_s.Keywords.Id));
    }

    [Fact]
    public void Renaming_or_merging_a_choice_follows_it_into_template_rules()
    {
        var isSpell = Condition.Where(Clause.Is(_s.Type.Id, new ChoiceValue("Spell")));
        var frame = Template.Create("Frame", PhysicalSize.Cards.Poker) with { Rules = [new VariantRule(isSpell, [])] };
        _s.Document.Edit("Add", t =>
        {
            t.AddTemplate(frame);
            t.UpdateSet(t.Project.Sets[0] with { Template = frame.Id, TemplateRules = [new TemplateRule(isSpell, frame.Id)] });
        });

        _c.RenameChoice(_s.Type.Id, "Spell", "Sorcery");
        var renamed = Condition.Where(Clause.Is(_s.Type.Id, new ChoiceValue("Sorcery")));
        Assert.Equal(renamed, P.Templates[frame.Id].Rules[0].When);
        Assert.Equal(renamed, P.Sets[0].TemplateRules[0].When);

        _c.MergeChoices(_s.Type.Id, ["Sorcery"], "Unit");
        Assert.Equal(Condition.Where(Clause.Is(_s.Type.Id, new ChoiceValue("Unit"))), P.Templates[frame.Id].Rules[0].When);
    }

    [Fact]
    public void Removing_a_choice_a_variant_rule_tests_for_takes_the_rule_with_it_in_one_undo_step()
    {
        var isSpell = Condition.Where(Clause.Is(_s.Type.Id, new ChoiceValue("Spell")));
        var frame = Template.Create("Frame", PhysicalSize.Cards.Poker) with { Rules = [new VariantRule(isSpell, [])] };
        _s.Document.Edit("Add", t => t.AddTemplate(frame));

        Assert.Equal([new FieldUse(FieldUseKind.VariantRule, "Frame", Rule: 1)], _c.UsesOf(_s.Type.Id, "Spell"));
        _c.RemoveChoice(_s.Type.Id, "Spell");

        Assert.Equal(["Unit"], P.Schema.Find(_s.Type.Id)!.Choices);
        Assert.True(P.Templates[frame.Id].Rules.IsEmpty);
        _s.Document.Undo();
        Assert.Equal(frame, P.Templates[frame.Id]);
    }

    [Fact]
    public void Deleting_a_field_lists_and_removes_the_templates_uses_of_it()
    {
        var frame = Template.Create("Frame", PhysicalSize.Cards.Poker)
            .AddLayer(TextLayer.Create("Title", Length.Zero, Length.Zero, Length.Millimetre(20), Length.Millimetre(5), [new FieldText(_s.Name.Id)]));
        _s.Document.Edit("Add", t => t.AddTemplate(frame));

        Assert.Equal([new FieldUse(FieldUseKind.Text, "Frame", "Title")], _c.UsesOf(_s.Name.Id));
        _c.DeleteField(_s.Name.Id);

        Assert.True(((TextLayer)P.Templates[frame.Id].Layers[0]).Paragraphs[0].Content.IsEmpty);
    }

    [Fact]
    public void Removing_a_choice_clears_it_from_the_cards_that_used_it()
    {
        var used = _c.CountCardsUsing(_s.Type.Id, "Spell");
        _c.SetValue(_s.CardIds[0], _s.Keywords.Id, new MultiChoiceValue(["Fast", "Guard"]));
        _c.SetValue(_s.CardIds[1], _s.Keywords.Id, new MultiChoiceValue(["Fast"]));

        _c.RemoveChoice(_s.Type.Id, "Spell");
        _c.RemoveChoice(_s.Keywords.Id, "Fast");

        Assert.Equal(2, used);
        Assert.Equal(0, _c.CountCardsUsing(_s.Type.Id, "Spell"));
        Assert.Equal(new MultiChoiceValue(["Guard"]), P.Cards[_s.CardIds[0]].Get(_s.Keywords.Id));
        Assert.Null(P.Cards[_s.CardIds[1]].Get(_s.Keywords.Id));
    }

    [Fact]
    public void Merging_choices_moves_their_cards_to_the_one_kept()
    {
        _c.AddChoice(_s.Type.Id, "Creature");
        _c.SetValue(_s.CardIds[0], _s.Type.Id, new ChoiceValue("Creature"));

        _c.MergeChoices(_s.Type.Id, ["Creature"], "Unit");

        Assert.Equal(["Unit", "Spell"], P.Schema.Find(_s.Type.Id)!.Choices);
        Assert.Equal(new ChoiceValue("Unit"), P.Cards[_s.CardIds[0]].Get(_s.Type.Id));
    }

    [Fact]
    public void A_set_can_be_deleted_with_its_cards_moved_elsewhere()
    {
        var expansion = _c.AddSet("Expansion", PhysicalSize.Cards.Tarot);
        _c.MoveCards(_s.CardIds.Take(2), expansion);

        _c.DeleteSet(expansion, moveCardsTo: _s.Set);

        Assert.Null(P.FindSet(expansion));
        Assert.Equal(4, P.CardsIn(_s.Set).Count());
    }

    [Fact]
    public void A_set_can_be_deleted_together_with_its_cards_in_one_undoable_step()
    {
        var expansion = _c.AddSet("Expansion");
        _c.MoveCards(_s.CardIds.Take(2), expansion);
        var before = P;

        _c.DeleteSet(expansion, moveCardsTo: null);

        Assert.Equal(2, P.Cards.Count);
        _s.Document.Undo();
        Assert.Same(before, P);
    }

    [Fact]
    public void The_last_set_cannot_be_deleted() =>
        Assert.Throws<InvalidEditException>(() => _c.DeleteSet(_s.Set, moveCardsTo: null));

    [Fact]
    public void A_set_carries_its_card_size()
    {
        _c.ChangeCardSize(_s.Set, PhysicalSize.Cards.Bridge);

        Assert.Equal(PhysicalSize.Cards.Bridge, P.FindSet(_s.Set)!.CardSize);
    }

    [Fact]
    public void Duplicated_cards_get_new_identities_and_the_same_values()
    {
        var copies = _c.DuplicateCards(_s.CardIds.Take(2));

        Assert.Equal(6, P.Cards.Count);
        Assert.Equal(2, copies.Length);
        Assert.Equal(P.Cards[_s.CardIds[0]].Values, P.Cards[copies[0]].Values);
        Assert.Equal(1, _s.Document.UndoCount);
    }

    [Fact]
    public void Bulk_editing_sets_one_value_on_many_cards_in_one_step()
    {
        _c.SetValues(_s.CardIds, _s.Rare.Id, new YesNoValue(true));

        Assert.All(P.Cards.Values, c => Assert.Equal(new YesNoValue(true), c.Get(_s.Rare.Id)));
        Assert.Equal(1, _s.Document.UndoCount);
        Assert.Equal(EditLabels.EditValues, _s.Document.UndoLabel);
    }

    [Fact]
    public void Adding_and_deleting_cards()
    {
        var card = _c.AddCard(_s.Set, [new(_s.Name.Id, new TextValue("Goblin"))]);
        Assert.Equal(new TextValue("Goblin"), P.Cards[card].Get(_s.Name.Id));

        _c.DeleteCards([card, _s.CardIds[0]]);
        Assert.Equal(3, P.Cards.Count);
    }

    [Fact]
    public void A_type_change_planned_before_the_field_changed_is_refused()
    {
        var plan = Model.Conversion.FieldTypeChange.Plan(P, _s.Name.Id, FieldType.Choice, System.Globalization.CultureInfo.InvariantCulture, Model.Conversion.YesNoWords.English);
        _c.RenameField(_s.Name.Id, "Title");

        Assert.Throws<InvalidOperationException>(() => _c.ChangeFieldType(plan));
    }
}
