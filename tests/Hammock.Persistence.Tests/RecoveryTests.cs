using System.Text;
using Hammock.Tests.Shared;

namespace Hammock.Persistence.Tests;

/// <summary>A save interrupted at any point leaves the project entirely as before or entirely as after.</summary>
public sealed class RecoveryTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public RecoveryTests() => ProjectFolder.Create(Game, Golden.Project());

    private string Game => _temp.Sub("game");

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void A_save_interrupted_after_its_journal_is_finished_when_the_project_opens()
    {
        var renamed = Golden.Project() with { Name = "Renamed" };
        var (writes, deletes) = ProjectWriter.Differences(Golden.Project(), renamed with { Cards = renamed.Cards.Remove(renamed.Cards.Keys.First()) });

        AtomicCommit.Prepare(Game, writes, deletes); // the process "dies" here, before swapping files in

        var opened = ProjectFolder.Open(Game);
        Assert.Equal("Renamed", opened.Saved.Name);
        Assert.Equal(2, opened.Saved.Cards.Count);
        Assert.False(File.Exists(Path.Combine(Game, AtomicCommit.JournalFile)));
    }

    [Fact]
    public void A_save_interrupted_before_its_journal_is_discarded_when_the_project_opens()
    {
        // Half-written new files but no journal: the save never committed.
        File.WriteAllText(Path.Combine(Game, ProjectFormat.ProjectFile + AtomicCommit.NewSuffix), "{ \"format\": 1, \"na");
        File.WriteAllText(Path.Combine(Game, "cards", "x.json" + AtomicCommit.NewSuffix), "garbage");

        var opened = ProjectFolder.Open(Game);

        Assert.Equal("Golden game", opened.Saved.Name);
        Assert.Empty(Directory.EnumerateFiles(Game, "*" + AtomicCommit.NewSuffix, SearchOption.AllDirectories));
    }

    [Fact]
    public void A_journal_that_points_outside_the_project_is_refused()
    {
        Directory.CreateDirectory(Path.Combine(Game, ".hammock"));
        File.WriteAllText(Path.Combine(Game, AtomicCommit.JournalFile), "{ \"writes\": [], \"deletes\": [\"../outside.txt\"] }", Encoding.UTF8);
        File.WriteAllText(_temp.Sub("outside.txt"), "keep me");

        var refused = Assert.Throws<ProjectLoadException>(() => ProjectFolder.Open(Game));

        Assert.Equal(LoadProblem.Unreadable, refused.Problem);
        Assert.True(File.Exists(_temp.Sub("outside.txt")));
    }
}
