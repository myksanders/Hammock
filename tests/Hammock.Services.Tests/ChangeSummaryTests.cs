using Hammock.Model;
using Hammock.Model.Templates;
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
    public void Linking_art_counts_cards_as_edited_and_the_folder_and_pattern_are_noted()
    {
        var art = new Hammock.Services.Art.ArtCommands(_s.Document);
        art.SetFolder(Path.GetTempPath());
        art.SetPattern([new FieldText(_s.Name.Id)]);
        art.Place(_s.CardIds[0], new ArtCrop(default, 2));

        Assert.Equal(1, Summary.CardsEdited);
        Assert.True(Summary.ArtFolderChanged);
        Assert.True(Summary.ArtPatternChanged);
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
        Assert.Empty(Summary.SetsResized); // the expansion is new, so its size isn't a change
        Assert.Equal(new Rename("Sample game", "Wolves"), Summary.ProjectRenamed);
        Assert.True(Summary.FieldsReordered);
    }

    [Fact]
    public void Templates_are_named_when_added_removed_renamed_or_edited_and_sets_when_their_template_changes()
    {
        var mm = Length.Millimetre;
        var kept = Template.Create("Unit frame", PhysicalSize.Cards.Poker);
        var gone = Template.Create("Old frame", PhysicalSize.Cards.Poker);
        _s.Document.Edit("Setup", t =>
        {
            t.AddTemplate(kept);
            t.AddTemplate(gone);
        });
        var before = _s.Document.Current;

        var added = Template.Create("Spell frame", PhysicalSize.Cards.Poker);
        _s.Document.Edit("Change", t =>
        {
            t.AddTemplate(added);
            t.RemoveTemplate(gone.Id);
            t.UpdateTemplate(kept.Id, x => x.AddLayer(RectangleLayer.Create("Box", mm(0), mm(0), mm(5), mm(5))) with { Name = "Creature frame" });
            t.UpdateSet(t.Project.Sets[0] with { Template = kept.Id });
        });
        var summary = ChangeSummary.Between(before, _s.Document.Current);

        Assert.Equal(["Spell frame"], summary.TemplatesAdded);
        Assert.Equal(["Old frame"], summary.TemplatesRemoved);
        Assert.Equal([new Rename("Unit frame", "Creature frame")], summary.TemplatesRenamed);
        Assert.Equal(["Creature frame"], summary.TemplatesEdited);
        Assert.Equal(["Core set"], summary.SetsRetemplated);
        Assert.False(summary.IsEmpty);
    }

    [Fact]
    public void A_template_that_is_only_renamed_is_not_also_edited()
    {
        var frame = Template.Create("Unit frame", PhysicalSize.Cards.Poker);
        _s.Document.Edit("Add", t => t.AddTemplate(frame));
        var before = _s.Document.Current;

        _s.Document.Edit("Rename", t => t.UpdateTemplate(frame.Id, x => x with { Name = "Frame" }));
        var summary = ChangeSummary.Between(before, _s.Document.Current);

        Assert.Single(summary.TemplatesRenamed);
        Assert.Empty(summary.TemplatesEdited);
    }

    [Fact]
    public void Swatches_are_named_when_added_removed_renamed_recoloured_or_reordered()
    {
        Swatch gold = Swatch.Create("Gold", RgbColour.Black), ink = Swatch.Create("Ink", RgbColour.Black), old = Swatch.Create("Old", RgbColour.White);
        _s.Document.Edit("Start", t =>
        {
            t.AddSwatch(gold);
            t.AddSwatch(ink);
            t.AddSwatch(old);
        });
        var before = _s.Document.Current;

        _s.Document.Edit("Change", t =>
        {
            t.UpdateSwatch(gold with { Name = "Amber", Colour = RgbColour.White });
            t.RemoveSwatch(old.Id);
            t.MoveSwatch(ink.Id, 0);
            t.AddSwatch(Swatch.Create("Teal", RgbColour.White));
        });
        var summary = ChangeSummary.Between(before, _s.Document.Current);

        Assert.Equal(["Teal"], summary.SwatchesAdded);
        Assert.Equal(["Old"], summary.SwatchesRemoved);
        Assert.Equal([new Rename("Gold", "Amber")], summary.SwatchesRenamed);
        Assert.Equal(["Amber"], summary.SwatchesRecoloured);
        Assert.True(summary.SwatchesReordered);
    }
}
