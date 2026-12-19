using Hammock.Model.Editing;
using Hammock.Model.Projects;
using Hammock.Model.Tests.Support;

namespace Hammock.Model.Tests.Editing;

public sealed class GestureTests
{
    private readonly Sample _sample = new();

    [Fact]
    public void A_gesture_with_many_live_updates_is_one_undo_step()
    {
        var doc = new Document(_sample.Project);
        var live = 0;
        doc.Changed += (_, e) => live += e.Kind == DocumentChangeKind.GestureUpdate ? 1 : 0;

        using (var drag = doc.BeginGesture("Change cost"))
        {
            for (var frame = 1; frame <= 60; frame++)
            {
                drag.Update(tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(frame)));
            }

            Assert.True(drag.Commit());
        }

        Assert.Equal(60, live);
        Assert.Equal(1, doc.UndoCount);
        Assert.Equal("Change cost", doc.UndoLabel);
        Assert.Equal(new NumberValue(60), doc.Current.Cards[_sample.FirstCard].ValueOf(_sample.Cost.Id));

        doc.Undo();
        Assert.Same(_sample.Project, doc.Current);
    }

    [Fact]
    public void Undoing_a_gesture_reports_everything_it_touched()
    {
        var doc = new Document(_sample.Project);
        using (var drag = doc.BeginGesture("Drag"))
        {
            drag.Update(tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(9)));
            drag.Update(tx => tx.SetValue(_sample.LastCard, _sample.Cost.Id, new NumberValue(9)));
            drag.Commit();
        }

        DocumentChangedEventArgs? seen = null;
        doc.Changed += (_, e) => seen = e;
        doc.Undo();

        Assert.Equal([_sample.FirstCard, _sample.LastCard], seen!.Changes.CardsChanged.Order());
    }

    [Fact]
    public void Cancelling_a_gesture_restores_the_start_without_an_undo_step()
    {
        var doc = new Document(_sample.Project);
        DocumentChangedEventArgs? last = null;
        doc.Changed += (_, e) => last = e;

        using (var drag = doc.BeginGesture("Change cost"))
        {
            drag.Update(tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(42)));
            drag.Cancel();
        }

        Assert.Same(_sample.Project, doc.Current);
        Assert.Equal(0, doc.UndoCount);
        Assert.Equal(DocumentChangeKind.GestureCancel, last!.Kind);
        Assert.Equal([_sample.FirstCard], last.Changes.CardsChanged);
    }

    [Fact]
    public void A_gesture_that_is_not_committed_is_cancelled_when_disposed()
    {
        var doc = new Document(_sample.Project);

        using (var drag = doc.BeginGesture("Change cost"))
        {
            drag.Update(tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(42)));
        }

        Assert.Same(_sample.Project, doc.Current);
        Assert.False(doc.IsGestureOpen);
    }

    [Fact]
    public void A_gesture_that_ends_where_it_began_adds_no_undo_step()
    {
        var doc = new Document(_sample.Project);
        using var drag = doc.BeginGesture("Toggle");

        drag.Update(tx => tx.RenameProject("Elsewhere"));
        drag.Update(tx => tx.RenameProject(_sample.Project.Name));

        Assert.False(drag.Commit());
        Assert.Equal(0, doc.UndoCount);
        Assert.Same(_sample.Project, doc.Current);
    }

    [Fact]
    public void Other_edits_wait_until_the_gesture_ends()
    {
        var doc = new Document(_sample.Project);
        doc.Edit("Rename project", tx => tx.RenameProject("Veritas"));
        using var drag = doc.BeginGesture("Change cost");

        Assert.Throws<InvalidOperationException>(() => doc.Edit("Other", tx => tx.RenameProject("Other")));
        Assert.Throws<InvalidOperationException>(() => doc.BeginGesture("Another"));
        Assert.False(doc.CanUndo);
        Assert.False(doc.Undo());

        drag.Commit();
        Assert.True(doc.CanUndo);
    }

    [Fact]
    public void A_finished_gesture_cannot_be_updated()
    {
        var doc = new Document(_sample.Project);
        var drag = doc.BeginGesture("Change cost");
        drag.Commit();

        Assert.Throws<ObjectDisposedException>(() => drag.Update(tx => tx.RenameProject("Late")));
        Assert.Throws<ObjectDisposedException>(() => drag.Commit());
        drag.Dispose(); // harmless
    }

    [Fact]
    public void An_update_that_throws_changes_nothing_and_the_gesture_goes_on()
    {
        var doc = new Document(_sample.Project);
        using var drag = doc.BeginGesture("Change cost");
        drag.Update(tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(1)));
        var afterFirst = doc.Current;

        Assert.Throws<InvalidOperationException>(() => drag.Update(tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new TextValue("not a number"))));
        Assert.Same(afterFirst, doc.Current);

        drag.Update(tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(2)));
        Assert.True(drag.Commit());
        Assert.Equal(1, doc.UndoCount);
    }

    [Fact]
    public void A_gesture_clears_what_could_be_redone()
    {
        var doc = new Document(_sample.Project);
        doc.Edit("Rename project", tx => tx.RenameProject("Veritas"));
        doc.Undo();

        using var drag = doc.BeginGesture("Change cost");
        drag.Update(tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(1)));
        drag.Commit();

        Assert.False(doc.CanRedo);
    }
}
