using Hammock.Model;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Editing;
using Hammock.Services.Snapshots;

namespace Hammock.Services.Tests;

public sealed class ChangeSummaryTests
{
    private readonly Sample _s = new(cards: 4);
    private readonly ProjectCommands _commands;
    private readonly Project _before;

    public ChangeSummaryTests()
    {
        _commands = new ProjectCommands(_s.Document);
        _before = _s.Document.Current;
    }

    private ChangeSummary Summary => ChangeSummary.Between(_before, _s.Document.Current);

    [Fact]
    public void Nothing_changed_is_empty() => Assert.True(Summary.IsEmpty);

    [Fact]
    public void Cards_are_counted_as_added_edited_and_removed()
    {
        _commands.AddCard(_s.Set);
        _commands.SetValue(_s.CardIds[0], _s.Name.Id, new TextValue("Goblin"));
        _commands.SetValue(_s.CardIds[1], _s.Name.Id, new TextValue("Wolf"));
        _commands.DeleteCards([_s.CardIds[3]]);

        Assert.Equal((1, 2, 1), (Summary.CardsAdded, Summary.CardsEdited, Summary.CardsRemoved));
        Assert.False(Summary.IsEmpty);
    }

    [Fact]
    public void Fields_are_named_when_added_removed_renamed_or_retyped()
    {
        _commands.AddField("Cooldown", FieldType.Number);
        _commands.DeleteField(_s.Rules.Id);
        _commands.RenameField(_s.Cost.Id, "Mana");
        _commands.AddChoice(_s.Type.Id, "Relic");

        Assert.Equal(["Cooldown"], Summary.FieldsAdded);
        Assert.Equal(["Rules"], Summary.FieldsRemoved);
        Assert.Equal([new Rename("Cost", "Mana")], Summary.FieldsRenamed);
        Assert.Equal(["Type"], Summary.FieldsOtherwiseChanged);
    }

    [Fact]
    public void Cards_that_only_lost_a_deleted_fields_value_are_not_counted_as_edited()
    {
        _commands.DeleteField(_s.Cost.Id); // every sample card has a cost

        Assert.Equal(0, Summary.CardsEdited);
        Assert.Equal(["Cost"], Summary.FieldsRemoved);
    }

    [Fact]
    public void Sets_and_the_project_name_are_named()
    {
        var expansion = _commands.AddSet("Expansion");
        _commands.RenameSet(_s.Set, "Base game");
        _commands.ChangeCardSize(expansion, PhysicalSize.Cards.Tarot);
        _commands.RenameProject("Wolves");
        _commands.MoveField(_s.Rare.Id, 0);

        Assert.Equal(["Expansion"], Summary.SetsAdded);
        Assert.Equal([new Rename("Core set", "Base game")], Summary.SetsRenamed);
        Assert.Empty(Summary.SetsOtherwiseChanged); // the expansion is new, so its size isn't a change
        Assert.Equal(new Rename("Sample game", "Wolves"), Summary.ProjectRenamed);
        Assert.True(Summary.FieldsReordered);
    }
}
