using System.Text;
using Avalonia.Headless.XUnit;
using Hammock.App.Editing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.Model;
using Hammock.Model.Units;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;
public sealed class MainWindowViewModelTests : IAsyncLifetime
{
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private MainWindowViewModel _vm = null!;

    public ValueTask InitializeAsync()
    {
        _vm = new MainWindowViewModel(_dialogs, new RecentProjects(_temp.Sub("recent.json")));
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _vm.DisposeAsync();
        _temp.Dispose();
    }

    private ProjectViewModel Project => _vm.Project!;

    private FieldDef Field(string name) => Project.Document.Current.Schema.FindByName(name)!;

    [AvaloniaFact]
    public async Task A_new_project_opens_with_one_set_and_joins_the_recent_list()
    {
        _dialogs.Folders.Enqueue(_temp.Sub("My game"));
        _dialogs.Prompts.Enqueue("My game");

        await _vm.NewProjectCommand.ExecuteAsync(null);

        Assert.True(_vm.HasProject);
        Assert.Equal(Wording.Format(Strings.WindowTitle, "My game"), _vm.Title);
        Assert.Equal([Strings.DefaultSetName], Project.Sets.Select(s => s.Name));
        Assert.Equal(["My game"], _vm.Recent.Select(r => r.Name));
        Assert.Equal(Strings.Save_Saved, _vm.SaveStatus);
    }

    [AvaloniaFact]
    public async Task An_empty_card_grid_shows_how_to_start_until_it_has_fields_and_cards()
    {
        _dialogs.Folders.Enqueue(_temp.Sub("My game"));
        _dialogs.Prompts.Enqueue("My game");
        await _vm.NewProjectCommand.ExecuteAsync(null);

        Assert.True(Project.Grid.NoFields);
        Assert.True(Project.Grid.ShowStart);
        Assert.True(_vm.EditFieldsCommand.CanExecute(null));
        Assert.True(_vm.ImportCsvCommand.CanExecute(null));

        Project.Session.Commands.AddField("Name", FieldType.Text);
        Assert.False(Project.Grid.NoFields);
        Assert.True(Project.Grid.NoCards);
        Assert.True(Project.Grid.ShowStart);

        Project.AddCardCommand.Execute(null);
        Assert.False(Project.Grid.ShowStart);
    }

    [AvaloniaFact]
    public async Task Opening_a_folder_that_is_not_a_project_shows_a_message_and_keeps_the_start_page()
    {
        await _vm.OpenAsync(_temp.Path);

        Assert.False(_vm.HasProject);
        Assert.Contains(Wording.Of(OpenProblem.NotAProject), _vm.Message, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Editing_a_cell_is_one_undoable_step_named_in_the_edit_menu()
    {
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        var row = Project.Grid.Rows[0];
        var cost = Field("Cost").Id.ToString();

        row[cost] = "7";

        Assert.Equal(new NumberValue(7), Project.Document.Current.Cards[row.Id].Get(Field("Cost").Id));
        Assert.Equal(Wording.Format(Strings.Menu_UndoWhat, EditLabelText.For(EditLabels.EditValue)), _vm.UndoText);

        _vm.UndoCommand.Execute(null);

        Assert.Equal("0", Project.Grid.Rows[0][cost]);
        Assert.Equal(Strings.Menu_Undo, _vm.UndoText);
        Assert.True(_vm.RedoCommand.CanExecute(null));
    }

    [AvaloniaFact]
    public async Task A_cell_refuses_a_choice_the_field_does_not_have_and_says_why()
    {
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        var row = Project.Grid.Rows[0];

        row[Field("Type").Id.ToString()] = "Wizard";

        Assert.Equal("Unit", row[Field("Type").Id.ToString()]);
        Assert.Equal(Wording.Format(Strings.Error_NotAChoice, "Wizard", "Type"), _vm.Message);
        Assert.False(Project.Document.CanUndo);
    }

    [AvaloniaFact]
    public async Task Importing_a_csv_adds_its_cards_as_one_undoable_step()
    {
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp, cards: 0));
        var csv = _temp.Sub("cards.csv");
        await File.WriteAllTextAsync(csv, "Name,Cost,Type\nWolf,2,Unit\nFireball,4,Spell\n", Encoding.UTF8, TestContext.Current.CancellationToken);
        _dialogs.Files.Enqueue(csv);
        _dialogs.Import = import => import.CanImport;

        await _vm.ImportCsvCommand.ExecuteAsync(null);

        Assert.Equal(["Wolf", "Fireball"], Project.Grid.Rows.Select(r => r[Field("Name").Id.ToString()]));
        Assert.Equal(Wording.Format(Strings.Menu_UndoWhat, EditLabelText.For(EditLabels.ImportCsv)), _vm.UndoText);
        Assert.Null(_vm.Message);
    }

    [AvaloniaFact]
    public async Task Cancelling_an_import_changes_nothing()
    {
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        var csv = _temp.Sub("cards.csv");
        await File.WriteAllTextAsync(csv, "Name\nWolf\n", TestContext.Current.CancellationToken);
        _dialogs.Files.Enqueue(csv);
        _dialogs.Import = _ => false;

        await _vm.ImportCsvCommand.ExecuteAsync(null);

        Assert.False(Project.Document.CanUndo);
    }

    [AvaloniaFact]
    public async Task A_damaged_csv_shows_a_message_instead_of_crashing()
    {
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        var csv = _temp.Sub("broken.csv");
        await File.WriteAllTextAsync(csv, "Name\n\"Wolf\n", TestContext.Current.CancellationToken);
        _dialogs.Files.Enqueue(csv);

        await _vm.ImportCsvCommand.ExecuteAsync(null);

        Assert.NotNull(_vm.Message);
        Assert.DoesNotContain(nameof(FakeDialogs.ShowImportAsync), _dialogs.Asked);
    }

    [AvaloniaFact]
    public async Task Exported_csv_can_be_imported_back_without_changes()
    {
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        var csv = _temp.Sub("export.csv");
        var before = Project.Document.Current;
        _dialogs.Files.Enqueue(csv);
        await _vm.ExportCsvCommand.ExecuteAsync(null);

        _dialogs.Files.Enqueue(csv);
        _dialogs.Import = import => import.CanImport;
        await _vm.ImportCsvCommand.ExecuteAsync(null);

        Assert.Equal(before.Cards.Values, Project.Document.Current.Cards.Values);
    }

    [AvaloniaFact]
    public async Task The_last_set_cannot_be_deleted()
    {
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp));

        await Project.DeleteSetCommand.ExecuteAsync(Project.Sets[0]);

        Assert.Single(Project.Document.Current.Sets);
        Assert.Equal(Strings.Error_LastSet, _vm.Message);
    }

    [AvaloniaFact]
    public async Task A_message_fades_when_the_person_switches_tools_but_a_failure_stays_until_closed()
    {
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        Assert.Equal(TimeSpan.FromSeconds(6), MainWindowViewModel.FadeAfter);

        _vm.ShowError("Why that didn't happen");
        Project.FadeMessage();
        Assert.Null(_vm.Message);

        _vm.ShowFailure("The project couldn't be saved");
        Project.FadeMessage();
        Assert.Equal("The project couldn't be saved", _vm.Message);
        _vm.DismissMessageCommand.Execute(null);
        Assert.Null(_vm.Message);
    }

    [AvaloniaFact]
    public async Task Deleting_a_set_with_cards_asks_first_and_can_move_its_cards_to_another_set()
    {
        await _vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        _dialogs.Prompts.Enqueue("Expansion");
        await Project.AddSetCommand.ExecuteAsync(null);
        var core = Project.Sets[0];

        _dialogs.Choices.Enqueue(null);
        await Project.DeleteSetCommand.ExecuteAsync(core);
        Assert.Equal(2, Project.Document.Current.Sets.Count);

        _dialogs.Choices.Enqueue(0); // move the cards
        await Project.DeleteSetCommand.ExecuteAsync(core);
        Assert.Equal(["Expansion"], Project.Document.Current.Sets.Select(s => s.Name));
        Assert.Equal(3, Project.Document.Current.Cards.Count);
    }

    [AvaloniaFact]
    public void A_card_size_names_its_unit_once() =>
        Assert.Equal("63 mm × 88 mm", ProjectViewModel.SizeText(PhysicalSize.Cards.Poker));

    [AvaloniaFact]
    public void Settings_live_at_a_full_path_even_on_a_fresh_system() =>
        Assert.True(Path.IsPathFullyQualified(App.SettingsFile("recent-projects.json")));

    [AvaloniaFact]
    public void The_libgit2_licence_ships_next_to_the_app() =>
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "licenses", "libgit2.txt")));
}
