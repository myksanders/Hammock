using Hammock.Model.Editing;

namespace Hammock.Model.Tests.Editing;

public sealed class GestureTests
{
    private readonly Sample _s = new();

    private Document Doc => _s.Document;

    [Fact]
    public void Sixty_live_updates_become_one_undo_step()
    {
        var before = Doc.Current;
        var kinds = new List<ChangeKind>();
        Doc.Changed += (_, c) => kinds.Add(c.Kind);

        using (var drag = Doc.BeginGesture("Change cost"))
        {
            for (var i = 1; i <= 60; i++)
            {
                // Sample costs are 0 to 4, so each of these values is a real change.
                drag.Update(t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(100 + i)));
            }

            drag.Commit();
        }

        Assert.Equal(60, kinds.Count);
        Assert.All(kinds, k => Assert.Equal(ChangeKind.GestureUpdate, k));
        Assert.Equal(1, Doc.UndoCount);
        Assert.Equal("Change cost", Doc.UndoLabel);
        Assert.Equal(new NumberValue(160), Doc.Current.Cards[_s.CardIds[0]].Get(_s.Cost.Id));

        Doc.Undo();
        Assert.Same(before, Doc.Current);
    }

    [Fact]
    public void Cancelling_a_gesture_reverts_it_and_records_nothing()
    {
        var before = Doc.Current;
        ChangeSet? last = null;
        Doc.Changed += (_, c) => last = c;

        var drag = Doc.BeginGesture("Change cost");
        drag.Update(t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(9)));
        drag.Cancel();

        Assert.Same(before, Doc.Current);
        Assert.Equal(ChangeKind.GestureCancel, last?.Kind);
        Assert.Equal([_s.CardIds[0]], last?.Cards.Changed);
        Assert.False(Doc.CanUndo);
        Assert.False(Doc.InGesture);
    }

    [Fact]
    public void Disposing_an_unfinished_gesture_cancels_it()
    {
        var before = Doc.Current;

        using (var drag = Doc.BeginGesture("Change cost"))
        {
            drag.Update(t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(9)));
        }

        Assert.Same(before, Doc.Current);
        Assert.False(Doc.CanUndo);
    }

    [Fact]
    public void A_gesture_that_ends_where_it_started_records_nothing()
    {
        var original = Doc.Current.Cards[_s.CardIds[0]].Get(_s.Cost.Id);
        using var drag = Doc.BeginGesture("Change cost");
        drag.Update(t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(9)));
        drag.Update(t => t.SetValue(_s.CardIds[0], _s.Cost.Id, original));
        drag.Commit();

        Assert.False(Doc.CanUndo);
    }

    [Fact]
    public void A_refused_update_leaves_the_gesture_where_it_was()
    {
        using var drag = Doc.BeginGesture("Change type");
        drag.Update(t => t.SetValue(_s.CardIds[0], _s.Type.Id, new ChoiceValue("Spell")));
        var good = Doc.Current;

        Assert.Throws<InvalidEditException>(() => drag.Update(t => t.SetValue(_s.CardIds[0], _s.Type.Id, new ChoiceValue("Nope"))));

        Assert.Same(good, Doc.Current);
        Assert.True(drag.IsOpen);
    }

    [Fact]
    public void Edits_undo_and_a_second_gesture_wait_for_the_open_one()
    {
        Doc.Edit("Earlier", t => t.SetProjectName("Earlier"));
        using var drag = Doc.BeginGesture("Drag");

        Assert.False(Doc.CanUndo);
        Assert.Throws<InvalidOperationException>(() => Doc.Edit("Other", t => t.SetProjectName("Other")));
        Assert.Throws<InvalidOperationException>(Doc.Undo);
        Assert.Throws<InvalidOperationException>(() => Doc.BeginGesture("Second"));

        drag.Commit();
        Assert.True(Doc.CanUndo);
    }

    [Fact]
    public void A_finished_gesture_cannot_be_used_again()
    {
        var drag = Doc.BeginGesture("Drag");
        drag.Commit();

        Assert.Throws<InvalidOperationException>(() => drag.Update(t => t.SetProjectName("Late")));
        Assert.Throws<InvalidOperationException>(drag.Commit);
        drag.Dispose(); // harmless
    }

    [Fact]
    public void A_committed_gesture_clears_redo()
    {
        Doc.Edit("One", t => t.SetProjectName("One"));
        Doc.Undo();

        using var drag = Doc.BeginGesture("Drag");
        drag.Update(t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(9)));
        drag.Commit();

        Assert.False(Doc.CanRedo);
    }

    [Fact]
    public void Edits_made_while_merging_show_live_and_become_one_undo_step_named_by_the_first()
    {
        var before = Doc.Current;
        using (var scrub = Doc.MergeEdits())
        {
            for (var i = 1; i <= 5; i++)
            {
                Assert.True(Doc.Edit(i == 1 ? "Change cost" : "Something else", t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(100 + i))));
                Assert.Equal(new NumberValue(100 + i), Doc.Current.Cards[_s.CardIds[0]].Get(_s.Cost.Id));
            }

            Assert.False(Doc.CanUndo);
            scrub.Commit();
        }

        Assert.Equal(1, Doc.UndoCount);
        Assert.Equal("Change cost", Doc.UndoLabel);
        Doc.Undo();
        Assert.Same(before, Doc.Current);
    }

    [Fact]
    public void Cancelling_merged_edits_reverts_them_all()
    {
        var before = Doc.Current;
        var scrub = Doc.MergeEdits();
        Doc.Edit("Change cost", t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(7)));
        Doc.Edit("Change cost", t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(8)));
        scrub.Cancel();

        Assert.Same(before, Doc.Current);
        Assert.False(Doc.CanUndo);
        Assert.False(Doc.InGesture);
    }

    [Fact]
    public void Merging_that_made_no_edit_records_nothing()
    {
        Doc.MergeEdits().Commit();

        Assert.False(Doc.CanUndo);
        Assert.False(Doc.InGesture);
    }

    [Fact]
    public void A_gesture_begun_while_merged_edits_are_open_keeps_them_as_their_own_undo_step()
    {
        var before = Doc.Current;
        var scrub = Doc.MergeEdits();
        Doc.Edit("Change cost", t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(7)));

        using (var drag = Doc.BeginGesture("Move"))
        {
            Assert.False(scrub.IsOpen);
            drag.Update(t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(8)));
            drag.Commit();
        }

        Assert.Equal(2, Doc.UndoCount);
        Doc.Undo();
        Assert.Equal(new NumberValue(7), Doc.Current.Cards[_s.CardIds[0]].Get(_s.Cost.Id));
        Doc.Undo();
        Assert.Same(before, Doc.Current);
    }

    [Fact]
    public void An_ordinary_gesture_still_refuses_plain_edits()
    {
        using var drag = Doc.BeginGesture("Change cost");

        Assert.Throws<InvalidOperationException>(() => Doc.Edit("Change cost", t => t.SetValue(_s.CardIds[0], _s.Cost.Id, new NumberValue(7))));
    }
}
