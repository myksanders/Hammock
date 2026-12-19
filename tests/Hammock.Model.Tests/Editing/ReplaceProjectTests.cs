using Hammock.Model.Editing;

namespace Hammock.Model.Tests.Editing;

public sealed class ReplaceProjectTests
{
    private readonly Sample _s = new(cards: 4);

    [Fact]
    public void Replacing_the_whole_project_is_one_step_that_undo_reverses()
    {
        var before = _s.Document.Current;
        var other = new Sample(cards: 2).Document.Current;

        _s.Document.Edit("Restore", t => t.ReplaceProject(other));

        Assert.Same(other, _s.Document.Current);
        _s.Document.Undo();
        Assert.Same(before, _s.Document.Current);
    }

    [Fact]
    public void Replacing_publishes_every_card_field_and_set_that_differs()
    {
        var before = _s.Document.Current;
        var other = new Sample(cards: 2).Document.Current;
        ChangeSet? published = null;
        _s.Document.Changed += (_, c) => published = c;

        _s.Document.Edit("Restore", t => t.ReplaceProject(other));

        Assert.Equal(before.Cards.Keys, published!.Cards.Removed);
        Assert.Equal(other.Cards.Keys, published.Cards.Added);
        Assert.Equal(6, published.Fields.Added.Length);
        Assert.Equal(6, published.Fields.Removed.Length);
    }

    [Fact]
    public void Replacing_with_a_project_that_breaks_the_rules_is_refused()
    {
        var p = _s.Document.Current;
        var broken = p with { Sets = [] }; // its cards would belong to no set

        Assert.Throws<InvalidEditException>(() => _s.Document.Edit("Restore", t => t.ReplaceProject(broken)));
        Assert.Same(p, _s.Document.Current);
    }

    [Fact]
    public void Comparing_two_projects_finds_every_difference_and_nothing_else()
    {
        var before = _s.Document.Current;
        _s.Document.Edit("Edit", t =>
        {
            t.SetValue(_s.CardIds[1], _s.Name.Id, new TextValue("Goblin"));
            t.RemoveCard(_s.CardIds[2]);
            t.MoveField(_s.Rules.Id, 0);
        });

        var changes = ChangeSet.Compare(before, _s.Document.Current);

        Assert.Equal([_s.CardIds[1]], changes.Cards.Changed);
        Assert.Equal([_s.CardIds[2]], changes.Cards.Removed);
        Assert.True(changes.Cards.Added.IsEmpty);
        Assert.True(changes.FieldOrderChanged);
        Assert.True(ChangeSet.Compare(before, before).IsEmpty);
    }
}
