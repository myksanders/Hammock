using Avalonia.Headless.XUnit;
using Hammock.App.Editing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.Model;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;
public sealed class SnapshotViewModelTests : IAsyncLifetime
{
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private MainWindowViewModel _vm = null!;
    private string? _suggested;

    public async ValueTask InitializeAsync()
    {
        _vm = new MainWindowViewModel(_dialogs, new RecentProjects(_temp.Sub("recent.json")));
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp));
    }

    public async ValueTask DisposeAsync()
    {
        await _vm.DisposeAsync();
        _temp.Dispose();
    }

    private ProjectViewModel Project => _vm.Project!;

    private FieldDef Field(string name) => Project.Document.Current.Schema.FindByName(name)!;

    // Takes a snapshot, accepting the suggested message (recorded in _suggested) or replacing it.
    private async Task SnapshotAsync(string? message = null)
    {
        var history = Project.Session.Snapshots.List().Count;
        _dialogs.Prompts.Enqueue(message);
        await _vm.TakeSnapshotCommand.ExecuteAsync(null);
        _suggested = Project.Session.Snapshots.List() is { } after && after.Count > history ? after[0].Message : null;
    }

    [AvaloniaFact]
    public async Task The_first_snapshot_suggests_a_message_and_shows_it_was_taken()
    {
        _dialogs.Prompts.Enqueue(null);
        await _vm.TakeSnapshotCommand.ExecuteAsync(null);
        Assert.Empty(Project.Session.Snapshots.List()); // cancelled

        await SnapshotAsync("Before playtest");

        Assert.Equal("Before playtest", _suggested);
        Assert.Equal(Strings.Snapshot_Taken, _vm.SaveStatus);
    }

    [AvaloniaFact]
    public async Task The_suggested_message_says_what_changed_since_the_last_snapshot()
    {
        await SnapshotAsync("One");
        Project.Grid.Rows[0][Field("Name").Id.ToString()] = "Goblin";
        Project.Grid.Rows[1][Field("Name").Id.ToString()] = "Wolf";
        Project.Session.Commands.AddField("Cooldown", FieldType.Number);

        var changes = await Project.Session.ChangesSinceSnapshotAsync();

        Assert.Equal("Edited 2 cards; added field Cooldown", SnapshotText.Suggest(changes, Project.Document.Current));
    }

    [AvaloniaFact]
    public async Task With_nothing_new_no_snapshot_is_offered()
    {
        await SnapshotAsync("One");

        await _vm.TakeSnapshotCommand.ExecuteAsync(null);

        Assert.Equal(Strings.Snapshot_NothingNew, _vm.Message);
        Assert.Single(Project.Session.Snapshots.List());
    }

    [AvaloniaFact]
    public async Task The_history_lists_snapshots_and_restoring_one_is_an_undoable_edit()
    {
        var name = Field("Name").Id.ToString();
        await SnapshotAsync("One");
        Project.Grid.Rows[0][name] = "Goblin";
        await SnapshotAsync("Two");
        Project.Grid.Rows[0][name] = "Troll";
        _dialogs.Choices.Enqueue(0); // confirm
        _dialogs.History = async history =>
        {
            Assert.Equal(["Two", "One"], history.Items.Select(i => i.Message));
            Assert.Equal(Wording.Format(Strings.History_CardsEdited, Strings.Count_OneCard), history.Items[0].Changes);
            history.Selected = history.Items[1];
            await history.RestoreCommand.ExecuteAsync(null);
        };

        await _vm.ShowHistoryCommand.ExecuteAsync(null);

        Assert.Equal("Card 0", Project.Grid.Rows[0][name]);
        Assert.Equal(Wording.Format(Strings.Menu_UndoWhat, EditLabelText.For(EditLabels.RestoreSnapshot)), _vm.UndoText);
        Assert.Equal(Wording.Format(Strings.Snapshot_BeforeRestore, "One"), Project.Session.Snapshots.List()[0].Message);
        _vm.UndoCommand.Execute(null);
        Assert.Equal("Troll", Project.Grid.Rows[0][name]);
    }

    [AvaloniaFact]
    public async Task Declining_the_restore_question_changes_nothing()
    {
        await SnapshotAsync("One");
        Project.Grid.Rows[0][Field("Name").Id.ToString()] = "Goblin";
        _dialogs.Choices.Enqueue(1); // cancel
        _dialogs.History = async history =>
        {
            history.Selected = history.Items[0];
            await history.RestoreCommand.ExecuteAsync(null);
        };

        await _vm.ShowHistoryCommand.ExecuteAsync(null);

        Assert.Equal("Goblin", Project.Grid.Rows[0][Field("Name").Id.ToString()]);
        Assert.Single(Project.Session.Snapshots.List());
    }

    [AvaloniaFact]
    public async Task An_empty_history_says_how_to_take_a_snapshot()
    {
        var history = new HistoryViewModel(Project.Session, _dialogs, _vm.ShowError);

        Assert.True(await history.LoadAsync());

        Assert.True(history.IsEmpty);
        Assert.False(history.RestoreCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public void One_card_is_counted_as_one_card() =>
        Assert.Equal([Strings.Count_OneCard, Wording.Format(Strings.Grid_Count, 3)], [Wording.Cards(1), Wording.Cards(3)]);
}
