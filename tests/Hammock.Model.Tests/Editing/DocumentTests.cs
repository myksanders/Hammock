using Hammock.Model.Editing;

namespace Hammock.Model.Tests.Editing;

public sealed class DocumentTests
{
    private readonly Sample _s = new();

    private Document Doc => _s.Document;

    [Fact]
    public void An_edit_becomes_one_undo_step_with_its_label()
    {
        Assert.True(Doc.Edit("Rename card", t => t.SetValue(_s.CardIds[0], _s.Name.Id, new TextValue("Goblin"))));

        Assert.True(Doc.CanUndo);
        Assert.Equal(1, Doc.UndoCount);
        Assert.Equal("Rename card", Doc.UndoLabel);
        Assert.Equal(new TextValue("Goblin"), Doc.Current.Cards[_s.CardIds[0]].Get(_s.Name.Id));
    }

    [Fact]
    public void Undo_brings_back_the_exact_previous_version_and_redo_the_edited_one()
    {
        var before = Doc.Current;
        Doc.Edit("Rename card", t => t.SetValue(_s.CardIds[0], _s.Name.Id, new TextValue("Goblin")));
        var after = Doc.Current;

        Doc.Undo();
        Assert.Same(before, Doc.Current);
        Assert.Equal("Rename card", Doc.RedoLabel);

        Doc.Redo();
        Assert.Same(after, Doc.Current);
        Assert.False(Doc.CanRedo);
    }

    [Fact]
    public void An_edit_that_changes_nothing_records_nothing()
    {
        var before = Doc.Current;
        var card = Card.Create(_s.Set);
        var published = 0;
        Doc.Changed += (_, _) => published++;

        var name = before.Cards[_s.CardIds[0]].Get(_s.Name.Id);
        Assert.False(Doc.Edit("Same name", t => t.SetValue(_s.CardIds[0], _s.Name.Id, name)));
        Assert.False(Doc.Edit("Add and remove", t =>
        {
            t.AddCard(card);
            t.RemoveCard(card.Id);
        }));
        Assert.False(Doc.Edit("Nothing", _ => { }));

        Assert.Same(before, Doc.Current);
        Assert.False(Doc.CanUndo);
        Assert.Equal(0, published);
    }

    [Fact]
    public void An_edit_that_throws_changes_nothing()
    {
        var before = Doc.Current;

        Assert.Throws<KeyNotFoundException>(() => Doc.Edit("Half done", t =>
        {
            t.SetValue(_s.CardIds[0], _s.Name.Id, new TextValue("Changed"));
            t.RemoveCard(CardId.New());
        }));

        Assert.Same(before, Doc.Current);
        Assert.False(Doc.CanUndo);
    }

    [Fact]
    public void An_edit_that_breaks_a_rule_is_refused_and_changes_nothing()
    {
        var before = Doc.Current;

        var refused = Assert.Throws<InvalidEditException>(() =>
            Doc.Edit("Bad type", t => t.SetValue(_s.CardIds[0], _s.Type.Id, new ChoiceValue("Artifact"))));

        Assert.Contains("Artifact", Assert.Single(refused.Problems), StringComparison.Ordinal);
        Assert.Same(before, Doc.Current);
        Assert.False(Doc.CanUndo);
    }

    [Fact]
    public void A_new_edit_clears_redo()
    {
        Doc.Edit("One", t => t.SetValue(_s.CardIds[0], _s.Rare.Id, new YesNoValue(true)));
        Doc.Undo();
        Assert.True(Doc.CanRedo);

        Doc.Edit("Two", t => t.SetValue(_s.CardIds[1], _s.Rare.Id, new YesNoValue(true)));

        Assert.False(Doc.CanRedo);
        Assert.Equal(1, Doc.UndoCount);
    }

    [Fact]
    public void Undo_and_redo_with_nothing_to_do_throw()
    {
        Assert.Throws<InvalidOperationException>(Doc.Undo);
        Assert.Throws<InvalidOperationException>(Doc.Redo);
    }

    [Fact]
    public void Changed_reports_exactly_the_cards_an_edit_changed()
    {
        ChangeSet? seen = null;
        Doc.Changed += (_, c) => seen = c;
        var unchanged = Doc.Current.Cards[_s.CardIds[1]].Get(_s.Cost.Id);

        Doc.Edit("Set costs", t =>
        {
            t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(7));
            t.SetValue(_s.CardIds[2], _s.Cost.Id, new PlaceholderValue("(x)"));
            t.SetValue(_s.CardIds[1], _s.Cost.Id, unchanged); // the value it already has: not a change
        });

        Assert.NotNull(seen);
        Assert.Equal(ChangeKind.Edit, seen.Kind);
        Assert.Equal([_s.CardIds[0], _s.CardIds[2]], seen.Cards.Changed);
        Assert.Empty(seen.Cards.Added);
        Assert.Empty(seen.Cards.Removed);
        Assert.True(seen.Fields.IsEmpty);
        Assert.False(seen.ProjectChanged);
        Assert.Same(Doc.Current, seen.After);
    }

    [Fact]
    public void Undo_announces_the_reverse_of_the_edit()
    {
        var card = Card.Create(_s.Set);
        Doc.Edit("Add card", t => t.AddCard(card));
        ChangeSet? seen = null;
        Doc.Changed += (_, c) => seen = c;

        Doc.Undo();

        Assert.NotNull(seen);
        Assert.Equal(ChangeKind.Undo, seen.Kind);
        Assert.Equal([card.Id], seen.Cards.Removed);
        Assert.Empty(seen.Cards.Added);

        Doc.Redo();
        Assert.Equal(ChangeKind.Redo, seen.Kind);
        Assert.Equal([card.Id], seen.Cards.Added);
    }

    [Fact]
    public void Removing_a_field_clears_it_from_every_card_in_the_same_step()
    {
        ChangeSet? seen = null;
        Doc.Changed += (_, c) => seen = c;
        var cost = Doc.Current.Cards[_s.CardIds[1]].Get(_s.Cost.Id);

        Doc.Edit("Remove field", t => t.RemoveField(_s.Cost.Id));

        Assert.NotNull(seen);
        Assert.Equal([_s.Cost.Id], seen.Fields.Removed);
        Assert.Equal(_s.CardIds, seen.Cards.Changed);
        Assert.All(Doc.Current.Cards.Values, c => Assert.Null(c.Get(_s.Cost.Id)));

        Doc.Undo();
        Assert.Equal(cost, Doc.Current.Cards[_s.CardIds[1]].Get(_s.Cost.Id));
    }

    [Fact]
    public void Moving_a_field_is_reported_as_an_order_change()
    {
        ChangeSet? seen = null;
        Doc.Changed += (_, c) => seen = c;

        Doc.Edit("Move field", t => t.MoveField(_s.Rare.Id, 0));

        Assert.NotNull(seen);
        Assert.True(seen.FieldOrderChanged);
        Assert.Equal(_s.Rare.Id, Doc.Current.Schema.Fields[0].Id);
        Assert.Empty(seen.Fields.Changed);
    }

    [Fact]
    public void Adding_a_field_is_not_an_order_change()
    {
        ChangeSet? seen = null;
        Doc.Changed += (_, c) => seen = c;

        Doc.Edit("Add field", t => t.AddField(FieldDef.Create("Flavour", FieldType.MultilineText), 0));

        Assert.NotNull(seen);
        Assert.False(seen.FieldOrderChanged);
        Assert.Single(seen.Fields.Added);
    }

    [Fact]
    public void Renaming_the_project_is_reported()
    {
        ChangeSet? seen = null;
        Doc.Changed += (_, c) => seen = c;

        Doc.Edit("Rename project", t => t.SetProjectName("Heroes"));

        Assert.True(seen?.ProjectChanged);
        Assert.Equal("Heroes", Doc.Current.Name);
    }

    [Fact]
    public void A_set_with_cards_cannot_be_removed()
    {
        Doc.Edit("Add set", t => t.AddSet(CardSet.Create("Expansion")));

        Assert.Throws<InvalidOperationException>(() => Doc.Edit("Remove set", t => t.RemoveSet(_s.Set)));
    }

    [Fact]
    public void The_last_set_cannot_be_removed()
    {
        Doc.Edit("Remove cards", t =>
        {
            foreach (var id in _s.CardIds)
            {
                t.RemoveCard(id);
            }
        });

        Assert.Throws<InvalidEditException>(() => Doc.Edit("Remove set", t => t.RemoveSet(_s.Set)));
    }

    [Fact]
    public void Every_change_raises_the_revision()
    {
        var revisions = new List<long>();
        Doc.Changed += (_, c) => revisions.Add(c.Revision);

        Doc.Edit("One", t => t.SetValue(_s.CardIds[0], _s.Rare.Id, new YesNoValue(true)));
        Doc.Undo();
        Doc.Redo();

        Assert.Equal([1L, 2L, 3L], revisions);
        Assert.Equal(3, Doc.Revision);
    }

    [Fact]
    public void Changing_the_document_while_it_announces_a_change_throws()
    {
        Exception? inner = null;
        Doc.Changed += (_, _) => inner = Record.Exception(() => Doc.Edit("Nested", t => t.SetProjectName("Nested")));

        Doc.Edit("Outer", t => t.SetProjectName("Outer"));

        Assert.IsType<InvalidOperationException>(inner);
        Assert.Equal("Outer", Doc.Current.Name);
        Assert.Equal(1, Doc.UndoCount);
    }

    [Fact]
    public void Changing_the_document_from_another_thread_throws()
    {
        Exception? error = null;
        var thread = new Thread(() => error = Record.Exception(() => Doc.Edit("Elsewhere", t => t.SetProjectName("Elsewhere"))));
        thread.Start();
        thread.Join();

        Assert.IsType<InvalidOperationException>(error);
    }

    [Fact]
    public void A_project_that_breaks_the_rules_cannot_be_opened()
    {
        var project = Project.Create("Game", "Core") with { Sets = [] };

        Assert.Throws<InvalidEditException>(() => new Document(project));
    }
}
