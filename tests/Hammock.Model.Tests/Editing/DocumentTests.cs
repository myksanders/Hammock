using Hammock.Model.Editing;
using Hammock.Model.Projects;
using Hammock.Model.Tests.Support;

namespace Hammock.Model.Tests.Editing;

public sealed class DocumentTests
{
    private readonly Sample _sample = new();

    [Fact]
    public void An_edit_makes_a_new_version_and_leaves_the_old_one_untouched()
    {
        var doc = new Document(_sample.Project);
        var before = doc.Current;

        doc.Edit("Rename card", tx => tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Hunter")));

        Assert.Equal(new TextValue("Hunter"), doc.Current.Cards[_sample.FirstCard].ValueOf(_sample.Name.Id));
        Assert.Equal(new TextValue("Card 0"), before.Cards[_sample.FirstCard].ValueOf(_sample.Name.Id));
    }

    [Fact]
    public void Unchanged_cards_are_shared_between_versions()
    {
        var doc = new Document(_sample.Project);

        doc.Edit("Rename card", tx => tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Hunter")));

        Assert.Same(_sample.Project.Cards[_sample.LastCard], doc.Current.Cards[_sample.LastCard]);
        Assert.Same(_sample.Project.Fields, doc.Current.Fields);
    }

    [Fact]
    public void Undo_restores_the_previous_version()
    {
        var doc = new Document(_sample.Project);
        doc.Edit("Rename card", tx => tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Hunter")));

        Assert.True(doc.Undo());

        Assert.Same(_sample.Project, doc.Current);
    }

    [Fact]
    public void Redo_reapplies_an_undone_edit()
    {
        var doc = new Document(_sample.Project);
        doc.Edit("Rename card", tx => tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Hunter")));
        var edited = doc.Current;
        doc.Undo();

        Assert.True(doc.Redo());

        Assert.Same(edited, doc.Current);
    }

    [Fact]
    public void A_new_edit_clears_what_could_be_redone()
    {
        var doc = new Document(_sample.Project);
        doc.Edit("Rename card", tx => tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Hunter")));
        doc.Undo();

        doc.Edit("Change cost", tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(3)));

        Assert.False(doc.CanRedo);
        Assert.False(doc.Redo());
    }

    [Fact]
    public void Undo_and_redo_do_nothing_when_there_is_nothing_to_undo_or_redo()
    {
        var doc = new Document(_sample.Project);

        Assert.False(doc.Undo());
        Assert.False(doc.Redo());
        Assert.Same(_sample.Project, doc.Current);
    }

    [Fact]
    public void Undo_and_redo_labels_name_the_step()
    {
        var doc = new Document(_sample.Project);
        Assert.Null(doc.UndoLabel);

        doc.Edit("Rename card", tx => tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Hunter")));
        doc.Edit("Change cost", tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(3)));
        Assert.Equal("Change cost", doc.UndoLabel);
        Assert.Null(doc.RedoLabel);

        doc.Undo();
        Assert.Equal("Rename card", doc.UndoLabel);
        Assert.Equal("Change cost", doc.RedoLabel);
    }

    [Fact]
    public void Several_changes_in_one_edit_are_one_undo_step()
    {
        var doc = new Document(_sample.Project);

        doc.Edit("Bulk edit 3 cards", tx =>
        {
            foreach (var id in tx.Project.Cards.Keys)
            {
                tx.SetValue(id, _sample.Type.Id, new ChoiceValue("Special"));
            }
        });

        Assert.Equal(1, doc.UndoCount);
        doc.Undo();
        Assert.Same(_sample.Project, doc.Current);
    }

    [Fact]
    public void An_edit_that_changes_nothing_adds_no_undo_step()
    {
        var doc = new Document(_sample.Project);
        var raised = 0;
        doc.Changed += (_, _) => raised++;

        var changed = doc.Edit("Rename card", tx => tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Card 0")));

        Assert.False(changed);
        Assert.Equal(0, doc.UndoCount);
        Assert.Equal(0, raised);
        Assert.Same(_sample.Project, doc.Current);
    }

    [Fact]
    public void An_edit_that_undoes_its_own_changes_adds_no_undo_step()
    {
        var doc = new Document(_sample.Project);
        var card = Card.Create(_sample.Core.Id);

        var changed = doc.Edit("Add and remove", tx =>
        {
            tx.AddCard(card);
            tx.RemoveCard(card.Id);
        });

        Assert.False(changed);
        Assert.Same(_sample.Project, doc.Current);
    }

    [Fact]
    public void An_edit_that_throws_changes_nothing()
    {
        var doc = new Document(_sample.Project);

        Assert.Throws<InvalidOperationException>(() => doc.Edit("Half an edit", tx =>
        {
            tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Hunter"));
            throw new InvalidOperationException("Something went wrong half way.");
        }));

        Assert.Same(_sample.Project, doc.Current);
        Assert.Equal(0, doc.UndoCount);
    }

    [Fact]
    public void A_transaction_cannot_be_used_after_its_edit_ends()
    {
        var doc = new Document(_sample.Project);
        Transaction? kept = null;
        doc.Edit("Keep the transaction", tx =>
        {
            kept = tx;
            tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(5));
        });

        Assert.Throws<InvalidOperationException>(() => kept!.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(6)));
        Assert.Equal(new NumberValue(5), doc.Current.Cards[_sample.FirstCard].ValueOf(_sample.Cost.Id));
    }

    [Fact]
    public void A_label_is_required()
    {
        var doc = new Document(_sample.Project);

        Assert.Throws<ArgumentException>(() => doc.Edit(" ", tx => tx.RenameProject("X")));
    }

    [Fact]
    public void Changed_reports_exactly_the_card_an_edit_touched()
    {
        var doc = new Document(_sample.Project);
        DocumentChangedEventArgs? seen = null;
        doc.Changed += (_, e) => seen = e;

        doc.Edit("Rename card", tx => tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Hunter")));

        Assert.NotNull(seen);
        Assert.Equal(DocumentChangeKind.Edit, seen.Kind);
        Assert.Equal("Rename card", seen.Label);
        Assert.Same(_sample.Project, seen.Before);
        Assert.Same(doc.Current, seen.After);
        Assert.Equal([_sample.FirstCard], seen.Changes.CardsChanged);
        Assert.Empty(seen.Changes.CardsAdded);
        Assert.Empty(seen.Changes.CardsRemoved);
        Assert.Empty(seen.Changes.FieldsChanged);
        Assert.False(seen.Changes.ProjectChanged);
    }

    [Fact]
    public void Undo_and_redo_report_the_changes_in_the_right_direction()
    {
        var doc = new Document(_sample.Project);
        var card = Card.Create(_sample.Core.Id);
        doc.Edit("Add card", tx => tx.AddCard(card));
        var seen = new List<DocumentChangedEventArgs>();
        doc.Changed += (_, e) => seen.Add(e);

        doc.Undo();
        doc.Redo();

        Assert.Equal(DocumentChangeKind.Undo, seen[0].Kind);
        Assert.Equal("Add card", seen[0].Label);
        Assert.Equal([card.Id], seen[0].Changes.CardsRemoved);
        Assert.Equal(DocumentChangeKind.Redo, seen[1].Kind);
        Assert.Equal([card.Id], seen[1].Changes.CardsAdded);
    }

    [Fact]
    public void History_changes_are_reported_for_menus()
    {
        var doc = new Document(_sample.Project);
        var raised = 0;
        doc.HistoryChanged += (_, _) => raised++;

        doc.Edit("Rename card", tx => tx.SetValue(_sample.FirstCard, _sample.Name.Id, new TextValue("Hunter")));
        doc.Undo();
        doc.Redo();

        Assert.Equal(3, raised);
    }

    [Fact]
    public void The_document_cannot_be_changed_while_it_reports_a_change()
    {
        var doc = new Document(_sample.Project);
        Exception? refused = null;
        doc.Changed += (_, _) => refused ??= Record.Exception(() => doc.Edit("Nested", tx => tx.RenameProject("Nested")));

        doc.Edit("Rename project", tx => tx.RenameProject("Veritas"));

        Assert.IsType<InvalidOperationException>(refused);
        Assert.Equal("Veritas", doc.Current.Name);
        Assert.Equal(1, doc.UndoCount);
    }

    [Fact]
    public void Undoing_every_step_returns_the_very_first_version()
    {
        var doc = new Document(_sample.Project);
        for (var i = 0; i < 50; i++)
        {
            doc.Edit("Change cost", tx => tx.SetValue(_sample.FirstCard, _sample.Cost.Id, new NumberValue(100 + i)));
        }

        while (doc.Undo())
        {
        }

        Assert.Same(_sample.Project, doc.Current);
        Assert.Equal(50, doc.RedoCount);
    }

    [Fact]
    public async Task Readers_on_other_threads_always_see_a_whole_version()
    {
        var sample = new Sample(cards: 200);
        var doc = new Document(sample.Project);
        using var stop = new CancellationTokenSource();
        var reads = 0L;
        var reader = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                // A bulk edit sets every card's cost to the same number: a reader must never see a mixture.
                var version = doc.Current;
                var costs = version.Cards.Values.Select(c => c.ValueOf(sample.Cost.Id)).Distinct().Count();
                if (version.Name.StartsWith("Bulk", StringComparison.Ordinal) && costs != 1)
                {
                    throw new InvalidOperationException($"Saw a half-made version with {costs} different costs.");
                }

                Interlocked.Increment(ref reads);
            }
        }, TestContext.Current.CancellationToken);

        for (var i = 0; i < 200; i++)
        {
            var cost = new NumberValue(i);
            doc.Edit("Bulk edit costs", tx =>
            {
                tx.RenameProject("Bulk " + i);
                foreach (var id in tx.Project.Cards.Keys)
                {
                    tx.SetValue(id, sample.Cost.Id, cost);
                }
            });
            if (i % 3 == 0)
            {
                doc.Undo();
                doc.Redo();
            }
        }

        stop.Cancel();
        await reader;
        Assert.True(Interlocked.Read(ref reads) > 0);
    }
}
