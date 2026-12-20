using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Model.Tests.Editing;
using Hammock.Persistence;
using Hammock.Services.Projects;
using Hammock.Services.Snapshots;
using Hammock.Tests.Shared;
using LibGit2Sharp;

namespace Hammock.Services.Tests;

public sealed class SnapshotTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly Sample _s = new();
    private ProjectSession _session = null!;

    public void Dispose() => _temp.Dispose();

    // Runs a test on one thread, as the app does, with a session on the sample project.
    private void Run(Func<Task> test) => UiThread.Run(async () =>
    {
        ProjectFolder.Create(_temp.Sub("game"), _s.Document.Current);
        _session = ProjectSession.Open(_temp.Sub("game"));
        try
        {
            await test();
        }
        finally
        {
            await _session.DisposeAsync();
        }
    });

    private ProjectSnapshots Snapshots => _session.Snapshots;

    private Project Current => _session.Document.Current;

    private void Rename(int card, string name) => _session.Commands.SetValue(_s.CardIds[card], _s.Name.Id, new TextValue(name));

    private string OwnFile(string path) => Path.Combine(_temp.Sub("game"), path);

    private void Write(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(OwnFile(path))!);
        File.WriteAllText(OwnFile(path), content);
    }

    [Fact]
    public void A_snapshot_keeps_the_projects_graphics_and_fonts() => Run(async () =>
    {
        Write("assets/frame.png", "frame v1");
        Write("fonts/Display.otf", "font");
        Write("assets/.DS_Store", "noise");
        await _session.TakeSnapshotAsync("With graphics");

        var first = Snapshots.List().Single();
        Assert.True(first.Changes.FilesChanged);
        Assert.Equal(["assets/frame.png", "fonts/Display.otf"], Snapshots.ReadOwnFiles(first.Id).Keys.Order(StringComparer.Ordinal));

        Write("assets/frame.png", "frame v2");
        Assert.Equal(SnapshotResult.Taken, await _session.TakeSnapshotAsync("Redrawn frame"));
        var second = Snapshots.List()[0];
        Assert.Equal(new SnapshotChanges(false, 0, 0, 0, false, false, false, FilesChanged: true), second.Changes);
        Assert.Equal(SnapshotResult.NothingChanged, await _session.TakeSnapshotAsync("Again"));
    });

    [Fact]
    public void Restoring_writes_the_graphics_back_and_keeps_the_ones_it_replaces() => Run(async () =>
    {
        Write("assets/frame.png", "frame v1");
        await _session.TakeSnapshotAsync("v1");
        var v1 = Snapshots.List().Single().Id;
        Write("assets/frame.png", "frame v2");
        Write("assets/new.png", "added later");
        var told = 0;
        _session.OwnFilesChanged += (_, _) => told++;

        await _session.RestoreSnapshotAsync(v1, "Before restoring");

        Assert.Equal("frame v1", File.ReadAllText(OwnFile("assets/frame.png")));
        Assert.Equal("added later", File.ReadAllText(OwnFile("assets/new.png")));
        Assert.Equal(1, told);
        var safety = Snapshots.List()[0];
        Assert.Equal("Before restoring", safety.Message);
        Assert.Equal("frame v2"u8.ToArray(), Snapshots.ReadOwnFiles(safety.Id)["assets/frame.png"]);
        Assert.False(File.Exists(OwnFile("assets/frame.png.partial")));
    });

    [Fact]
    public void The_first_snapshot_records_the_whole_project() => Run(async () =>
    {
        Assert.False(Snapshots.Any);
        Assert.Null(await _session.ChangesSinceSnapshotAsync());

        Assert.Equal(SnapshotResult.Taken, await _session.TakeSnapshotAsync("  Before playtest  "));

        var only = Assert.Single(Snapshots.List());
        Assert.Equal("Before playtest", only.Message);
        Assert.Equal(new SnapshotChanges(IsFirst: true, CardsAdded: 3, CardsChanged: 0, CardsRemoved: 0, FieldsChanged: true, TemplatesChanged: false, ProjectChanged: true), only.Changes);
        Assert.True(Snapshots.Any);
        Assert.Equal(Sample.Fingerprint(Current), Sample.Fingerprint(Snapshots.ReadLatest()!));
    });

    [Fact]
    public void A_snapshot_with_nothing_new_is_not_taken() => Run(async () =>
    {
        await _session.TakeSnapshotAsync("One");

        Assert.Equal(SnapshotResult.NothingChanged, await _session.TakeSnapshotAsync("Two"));
        Assert.Single(Snapshots.List());
        Assert.True((await _session.ChangesSinceSnapshotAsync())!.IsEmpty);
    });

    [Fact]
    public void The_history_lists_snapshots_newest_first_with_what_each_changed() => Run(async () =>
    {
        await _session.TakeSnapshotAsync("One");
        Rename(0, "Goblin");
        _session.Commands.DeleteCards([_s.CardIds[2]]);
        await _session.TakeSnapshotAsync("Two");
        _session.Commands.RenameField(_s.Cost.Id, "Mana");
        await _session.TakeSnapshotAsync("Three");

        var history = Snapshots.List();

        Assert.Equal(["Three", "Two", "One"], history.Select(h => h.Message));
        Assert.Equal(new SnapshotChanges(false, 0, 1, 1, false, false, false), history[1].Changes);
        Assert.Equal(new SnapshotChanges(false, 0, 0, 0, true, false, false), history[0].Changes);
        Assert.Equal(Environment.UserName, history[0].Author);
    });

    [Fact]
    public void A_snapshot_of_template_edits_says_templates_changed() => Run(async () =>
    {
        await _session.TakeSnapshotAsync("One");
        _session.Document.Edit("Add template", t => t.AddTemplate(Template.Create("Unit frame", PhysicalSize.Cards.Poker)));
        await _session.TakeSnapshotAsync("Two");

        Assert.Equal(new SnapshotChanges(false, 0, 0, 0, false, true, false), Snapshots.List()[0].Changes);
    });

    [Fact]
    public void Any_snapshot_reads_back_exactly_as_it_was() => Run(async () =>
    {
        await _session.TakeSnapshotAsync("One");
        var first = Current;
        Rename(0, "Goblin");
        await _session.TakeSnapshotAsync("Two");

        var read = Snapshots.Read(Snapshots.List()[1].Id);

        Assert.Equal(Sample.Fingerprint(first), Sample.Fingerprint(read));
    });

    [Fact]
    public void Restoring_is_one_undoable_step_and_first_keeps_unsnapshotted_work_in_a_snapshot() => Run(async () =>
    {
        await _session.TakeSnapshotAsync("One");
        var one = Current;
        Rename(0, "Goblin");
        var unsaved = Current;

        await _session.RestoreSnapshotAsync(Snapshots.List()[0].Id, "Before restoring");

        Assert.Equal(Sample.Fingerprint(one), Sample.Fingerprint(Current));
        Assert.Equal(["Before restoring", "One"], Snapshots.List().Select(h => h.Message));
        Assert.Equal(Sample.Fingerprint(unsaved), Sample.Fingerprint(Snapshots.ReadLatest()!));
        _session.Document.Undo();
        Assert.Same(unsaved, Current);
    });

    [Fact]
    public void Restoring_without_new_work_takes_no_safety_snapshot() => Run(async () =>
    {
        await _session.TakeSnapshotAsync("One");
        Rename(0, "Goblin");
        await _session.TakeSnapshotAsync("Two");

        await _session.RestoreSnapshotAsync(Snapshots.List()[1].Id, "Before restoring");

        Assert.Equal(["Two", "One"], Snapshots.List().Select(h => h.Message));
        Assert.Equal(new TextValue("Card 0"), Current.Cards[_s.CardIds[0]].Get(_s.Name.Id));
    });

    [Fact]
    public void The_folder_is_a_clean_git_repository_without_hammocks_working_files_after_saving() => Run(async () =>
    {
        Rename(1, "Wolf");
        await _session.Autosaver.FlushAsync();
        await _session.TakeSnapshotAsync("One");

        using var repo = new Repository(_temp.Sub("game"));
        Assert.False(repo.RetrieveStatus().IsDirty);
        Assert.Equal("refs/heads/main", repo.Head.CanonicalName);
        Assert.DoesNotContain(repo.Head.Tip.Tree, e => e.Name == ".hammock");
        Assert.True(Directory.Exists(Path.Combine(_temp.Sub("game"), ".hammock")));
    });

    [Fact]
    public void Reading_a_snapshot_that_does_not_exist_says_so() => Run(async () =>
    {
        await _session.TakeSnapshotAsync("One");

        Assert.Throws<KeyNotFoundException>(() => Snapshots.Read(new string('0', 40)));
    });
}
