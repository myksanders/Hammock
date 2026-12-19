using Hammock.Model.Editing;
using Hammock.Model.Projects;
using Hammock.Model.Tests.Support;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Editing;

public sealed class TransactionTests
{
    private readonly Sample _sample = new();

    private Document NewDocument() => new(_sample.Project);

    [Fact]
    public void Renaming_a_field_keeps_every_card_value()
    {
        var doc = NewDocument();
        DocumentChangedEventArgs? seen = null;
        doc.Changed += (_, e) => seen = e;

        doc.Edit("Rename field", tx => tx.UpdateField(_sample.Cost.Id, f => f with { Name = "Price" }));

        Assert.Equal("Price", doc.Current.FindField(_sample.Cost.Id)!.Name);
        Assert.Equal(new NumberValue(0), doc.Current.Cards[_sample.FirstCard].ValueOf(_sample.Cost.Id));
        Assert.Equal([_sample.Cost.Id], seen!.Changes.FieldsChanged);
        Assert.Empty(seen.Changes.CardsChanged);
    }

    [Fact]
    public void Removing_a_field_removes_its_values_and_undo_brings_them_back()
    {
        var doc = NewDocument();
        DocumentChangedEventArgs? seen = null;
        doc.Changed += (_, e) => seen = e;

        doc.Edit("Delete field Cost", tx => tx.RemoveField(_sample.Cost.Id));

        Assert.Null(doc.Current.FindField(_sample.Cost.Id));
        Assert.All(doc.Current.Cards.Values, c => Assert.Null(c.ValueOf(_sample.Cost.Id)));
        Assert.Equal([_sample.Cost.Id], seen!.Changes.FieldsRemoved);
        Assert.Equal(_sample.Project.Cards.Count, seen.Changes.CardsChanged.Length);

        doc.Undo();
        Assert.Equal(ProjectText.Of(_sample.Project), ProjectText.Of(doc.Current));
    }

    [Fact]
    public void Moving_a_field_reports_a_new_order()
    {
        var doc = NewDocument();
        DocumentChangedEventArgs? seen = null;
        doc.Changed += (_, e) => seen = e;

        doc.Edit("Move field", tx => tx.MoveField(_sample.Cost.Id, 0));

        Assert.Equal([_sample.Cost.Id, _sample.Name.Id, _sample.Type.Id], doc.Current.Fields.Select(f => f.Id));
        Assert.True(seen!.Changes.FieldsReordered);
        Assert.Empty(seen.Changes.FieldsChanged);
    }

    [Fact]
    public void Adding_a_field_is_not_a_reorder()
    {
        var doc = NewDocument();
        DocumentChangedEventArgs? seen = null;
        doc.Changed += (_, e) => seen = e;
        var cooldown = FieldDef.Create("Cooldown", FieldType.Number);

        doc.Edit("Add field", tx => tx.AddField(cooldown, 1));

        Assert.Equal(cooldown.Id, doc.Current.Fields[1].Id);
        Assert.Equal([cooldown.Id], seen!.Changes.FieldsAdded);
        Assert.False(seen.Changes.FieldsReordered);
    }

    [Fact]
    public void A_value_must_suit_its_field()
    {
        var doc = NewDocument();

        Assert.Throws<InvalidOperationException>(() => doc.Edit("Change cost", tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new TextValue("three"))));
        Assert.Throws<InvalidOperationException>(() => doc.Edit("Set value", tx => tx.SetValue(_sample.FirstCard, FieldId.New(), new TextValue("orphan"))));
        Assert.Same(_sample.Project, doc.Current);
    }

    [Fact]
    public void A_field_can_change_type_when_its_values_are_converted_in_the_same_edit()
    {
        var doc = NewDocument();

        Assert.Throws<InvalidOperationException>(() => doc.Edit("Make Name a choice", tx => tx.UpdateField(_sample.Name.Id, f => f with { Type = FieldType.Choice })));

        doc.Edit("Make Name a choice", tx =>
        {
            tx.UpdateField(_sample.Name.Id, f => f with { Type = FieldType.Choice });
            foreach (var card in tx.Project.Cards.Values)
            {
                if (card.ValueOf(_sample.Name.Id) is TextValue text)
                {
                    tx.SetValue(card.Id, _sample.Name.Id, new ChoiceValue(text.Text));
                }
            }
        });

        Assert.Equal(new ChoiceValue("Card 0"), doc.Current.Cards[_sample.FirstCard].ValueOf(_sample.Name.Id));
    }

    [Fact]
    public void A_card_must_belong_to_a_set_of_the_project()
    {
        var doc = NewDocument();

        Assert.Throws<InvalidOperationException>(() => doc.Edit("Add card", tx => tx.AddCard(Card.Create(SetId.New()))));
    }

    [Fact]
    public void A_set_that_still_has_cards_cannot_be_removed()
    {
        var doc = NewDocument();

        Assert.Throws<InvalidOperationException>(() => doc.Edit("Delete set", tx => tx.RemoveSet(_sample.Core.Id)));
        Assert.Same(_sample.Project, doc.Current);
    }

    [Fact]
    public void Moving_cards_to_another_set_lets_the_old_one_be_removed()
    {
        var doc = NewDocument();
        var promo = CardSet.Create("Promo", PhysicalSize.Cards.Tarot);
        DocumentChangedEventArgs? seen = null;
        doc.Changed += (_, e) => seen = e;

        doc.Edit("Merge sets", tx =>
        {
            tx.AddSet(promo);
            foreach (var id in tx.Project.Cards.Keys)
            {
                tx.UpdateCard(id, c => c with { SetId = promo.Id });
            }

            tx.RemoveSet(_sample.Core.Id);
        });

        Assert.Equal([promo.Id], doc.Current.Sets.Select(s => s.Id));
        Assert.Equal([promo.Id], seen!.Changes.SetsAdded);
        Assert.Equal([_sample.Core.Id], seen.Changes.SetsRemoved);
        Assert.All(doc.Current.Cards.Values, c => Assert.Equal(promo.Id, c.SetId));
    }

    [Fact]
    public void A_set_keeps_its_card_size_in_physical_units()
    {
        var doc = NewDocument();

        doc.Edit("Change card size", tx => tx.UpdateSet(_sample.Core.Id, s => s with { CardSize = PhysicalSize.Cards.Bridge }));

        Assert.Equal(Length.Millimetre(56), doc.Current.FindSet(_sample.Core.Id)!.CardSize.Width);
    }

    [Fact]
    public void Ids_never_change()
    {
        var doc = NewDocument();

        Assert.Throws<InvalidOperationException>(() => doc.Edit("Edit card", tx => tx.UpdateCard(_sample.FirstCard, c => c with { Id = CardId.New() })));
        Assert.Throws<InvalidOperationException>(() => doc.Edit("Edit field", tx => tx.UpdateField(_sample.Cost.Id, f => f with { Id = FieldId.New() })));
        Assert.Throws<InvalidOperationException>(() => doc.Edit("Edit set", tx => tx.UpdateSet(_sample.Core.Id, s => s with { Id = SetId.New() })));
    }

    [Fact]
    public void Duplicate_ids_are_refused()
    {
        var doc = NewDocument();
        var copy = _sample.Project.Cards[_sample.FirstCard];

        Assert.Throws<InvalidOperationException>(() => doc.Edit("Add card", tx => tx.AddCard(copy)));
        Assert.Throws<InvalidOperationException>(() => doc.Edit("Add field", tx => tx.AddField(_sample.Cost)));
        Assert.Throws<InvalidOperationException>(() => doc.Edit("Add set", tx => tx.AddSet(_sample.Core)));
    }

    [Fact]
    public void Deleting_a_card_and_undoing_brings_back_the_same_card()
    {
        var doc = NewDocument();
        var card = _sample.Project.Cards[_sample.FirstCard];

        doc.Edit("Delete card", tx => tx.RemoveCard(card.Id));
        Assert.Null(doc.Current.FindCard(card.Id));

        doc.Undo();
        Assert.Same(card, doc.Current.FindCard(card.Id));
    }

    [Fact]
    public void Clearing_a_value_removes_it_from_the_card()
    {
        var doc = NewDocument();

        doc.Edit("Clear cost", tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, null));

        Assert.Null(doc.Current.Cards[_sample.FirstCard].ValueOf(_sample.Cost.Id));
    }

    [Fact]
    public void A_change_inside_an_edit_sees_the_changes_made_before_it()
    {
        var doc = NewDocument();
        var card = Card.Create(_sample.Core.Id);

        doc.Edit("Add and name card", tx =>
        {
            tx.AddCard(card);
            Assert.NotNull(tx.Project.FindCard(card.Id));
            tx.SetValue(card.Id, _sample.Name.Id, new TextValue("Fresh"));
        });

        Assert.Equal(new TextValue("Fresh"), doc.Current.Cards[card.Id].ValueOf(_sample.Name.Id));
    }
}
