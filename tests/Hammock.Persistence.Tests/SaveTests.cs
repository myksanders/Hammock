using Hammock.Model;
using Hammock.Tests.Shared;

namespace Hammock.Persistence.Tests;

public sealed class SaveTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly ProjectFolder _folder;
    private readonly Project _start = Golden.Project();

    public SaveTests() => _folder = ProjectFolder.Create(_temp.Sub("game"), _start);

    private string Game => _temp.Sub("game");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void Saving_an_unchanged_project_writes_nothing() => Assert.Equal(0, _folder.Save(_start));

    [Fact]
    public void Changing_one_card_rewrites_only_that_card_file()
    {
        var before = RoundTripTests.Snapshot(Game);
        var card = _start.Cards.Values.First();

        var written = _folder.Save(_start with { Cards = _start.Cards.SetItem(card.Id, card.With(Golden.Rare.Id, new YesNoValue(true))) });

        Assert.Equal(1, written);
        var after = RoundTripTests.Snapshot(Game);
        Assert.Equal([ProjectFormat.CardFile(card.Id)], after.Keys.Where(k => !before[k].SequenceEqual(after[k])));
    }

    [Fact]
    public void Changing_only_the_swatches_or_the_art_source_rewrites_the_project_file()
    {
        var swatch = _start.Swatches[0];
        var recoloured = _start with { Swatches = _start.Swatches.SetItem(0, swatch with { Name = "Old gold" }) };

        Assert.Equal(1, _folder.Save(recoloured));
        Assert.Equal(recoloured.Swatches, ProjectFolder.Open(Game).Saved.Swatches);

        var moved = recoloured with { Art = recoloured.Art with { Folder = "/elsewhere" } };
        Assert.Equal(1, _folder.Save(moved));
        Assert.Equal("/elsewhere", ProjectFolder.Open(Game).Saved.Art.Folder);
    }

    [Fact]
    public void Removing_a_card_deletes_its_file()
    {
        var card = _start.Cards.Keys.First();

        _folder.Save(_start with { Cards = _start.Cards.Remove(card) });

        Assert.False(File.Exists(Path.Combine(Game, "cards", $"{card}.json")));
        Assert.Equal(2, ProjectFolder.Open(Game).Saved.Cards.Count);
    }

    [Fact]
    public void Reordering_fields_rewrites_only_the_schema()
    {
        var fields = _start.Schema.Fields;

        var written = _folder.Save(_start with { Schema = new Schema(fields.RemoveAt(0).Add(fields[0])) });

        Assert.Equal(1, written);
        Assert.Equal("Cost", ProjectFolder.Open(Game).Saved.Schema.Fields[0].Name);
    }

    [Fact]
    public void Renaming_a_set_rewrites_only_the_project_file()
    {
        var written = _folder.Save(_start with { Sets = _start.Sets.SetItem(0, _start.Sets[0] with { Name = "Base" }) });

        Assert.Equal(1, written);
        Assert.Equal("Base", ProjectFolder.Open(Game).Saved.Sets[0].Name);
    }

    [Fact]
    public void Saving_leaves_no_working_files_behind()
    {
        var card = _start.Cards.Values.First();
        _folder.Save(_start with { Cards = _start.Cards.SetItem(card.Id, card.With(Golden.Rare.Id, new YesNoValue(true))) });

        Assert.Empty(Directory.EnumerateFiles(Game, "*" + AtomicCommit.NewSuffix, SearchOption.AllDirectories));
        Assert.False(File.Exists(Path.Combine(Game, AtomicCommit.JournalFile)));
    }

    [Fact]
    public void Saving_into_a_folder_that_was_deleted_fails_instead_of_recreating_part_of_it()
    {
        Directory.Delete(Game, recursive: true);

        Assert.Throws<DirectoryNotFoundException>(() => _folder.Save(_start with { Name = "Renamed" }));
        Assert.False(Directory.Exists(Game));
    }
}
