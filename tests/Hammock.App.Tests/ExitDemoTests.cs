using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Editing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Model;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;
/// <summary>
/// The Phase 1 exit demo (docs/plans/phase-1.md, "What done looks like"), on an invented sheet with the same
/// quirks as the lead's: driven through the app's own screens and commands, as the lead would use them.
/// </summary>
public sealed class ExitDemoTests : IDisposable
{
    private static readonly string Sheet = Path.Combine(AppContext.BaseDirectory, "TestData", "invented-sheet.csv");
    private static readonly string EditedSheet = Path.Combine(AppContext.BaseDirectory, "TestData", "invented-sheet-edited.csv");
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Import_edit_undo_snapshot_close_reopen_and_reimport()
    {
        var recent = _temp.Sub("settings/recent.json");
        var (vm, window) = Start(recent);

        // 1. Create a project and import the sheet.
        _dialogs.Folders.Enqueue(_temp.Sub("Wolves"));
        _dialogs.Prompts.Enqueue("Wolves");
        await vm.NewProjectCommand.ExecuteAsync(null);
        await ImportAsync(vm, Sheet, import =>
        {
            Assert.Contains(import.Columns, c => c.Header == "DeckName"); // the header's stray spaces are trimmed
            Assert.Equal(FieldType.MultiChoice, import.Columns.Single(c => c.Header == "Keywords").NewType);
            import.Columns.Single(c => c.Header == "DeckName").NewType = FieldType.Text; // overridden, made a choice in step 4
            import.Rows.Single(r => r.Preview.StartsWith("TEST ROW", StringComparison.Ordinal)).Include = false;
            Assert.StartsWith(Wording.Format("{0}", 8), import.Summary, StringComparison.Ordinal);
        });
        var p = vm.Project!;
        Assert.Equal(8, p.Grid.Rows.Count); // blank row skipped, test row left out
        Assert.Equal(["Unit", "Spell", "Special"], Field(p, "Type").Choices); // "special" merged into "Special"
        Assert.Equal("Deal X damage.\nThen draw a card.", Cell(p, "Fireball", "Rules"));

        // 2. Browse: sort, filter, select several and edit them together.
        p.Grid.SortBy(Field(p, "Cost").Id);
        Assert.Equal(["1", "1"], [Cell(p, 0, "Cost"), Cell(p, 1, "Cost")]);
        p.Grid.Filter = "Blue";
        Assert.Equal(3, p.Grid.Rows.Count);
        p.Grid.Select([.. p.Grid.Rows.Select(r => r.Id)]);
        Editor<TextEditor>(p, "Art").Text = "200";
        p.Grid.Filter = "";
        Assert.Equal(["200", "200", "200"], Rows(p).Where(r => Cell(p, r, "DeckName") == "Blue").Select(r => Cell(p, r, "Art")));
        Assert.Equal(Wording.Format(Strings.Menu_UndoWhat, EditLabelText.For(EditLabels.EditValues)), vm.UndoText);

        // 3. Edit one card in the detail form; undo and redo anything, including the import.
        p.Grid.Select([Card(p, "Troll")]);
        Editor<TextEditor>(p, "Rules").Text = "Regenerates at night.";
        vm.UndoCommand.Execute(null);
        Assert.Equal("Regenerates.", Cell(p, "Troll", "Rules"));
        vm.RedoCommand.Execute(null);
        Assert.Equal("Regenerates at night.", Cell(p, "Troll", "Rules"));

        // 4. Add, rename and reorder fields; turn the text field DeckName into a choice field.
        var fields = new FieldsEditorViewModel(p.Session.Commands, _dialogs, vm.ShowError);
        _dialogs.Prompts.Enqueue("Rarity");
        _dialogs.Choices.Enqueue(Wording.AllTypes.ToList().IndexOf(FieldType.Text));
        await fields.AddFieldCommand.ExecuteAsync(null);
        _dialogs.Choices.Enqueue(Wording.AllTypes.Where(t => t != FieldType.Text).ToList().IndexOf(FieldType.Choice));
        _dialogs.Choices.Enqueue(0); // apply
        fields.Selected = fields.Fields.Single(f => f.Name == "DeckName");
        await fields.ChangeTypeCommand.ExecuteAsync(null);
        fields.Selected = fields.Fields.Single(f => f.Name == "Art");
        _dialogs.Prompts.Enqueue("Art ID");
        await fields.RenameFieldCommand.ExecuteAsync(null);
        fields.MoveFieldUpCommand.Execute(null);
        fields.Dispose();
        Assert.Equal(FieldType.Choice, Field(p, "DeckName").Type);
        Assert.Equal(["Red", "Green", "Blue"], Field(p, "DeckName").Choices);
        Assert.Equal(["Card Name", "DeckName", "Cost", "Type", "Keywords", "Art ID", "Rules", "Rarity"], p.Document.Current.Schema.Fields.Select(f => f.Name));
        Assert.Equal("Regenerates at night.", Cell(p, "Troll", "Rules")); // values survive

        // 5. Take a snapshot and find it in the history.
        _dialogs.Prompts.Enqueue("Imported card list; fixed the Troll");
        await vm.TakeSnapshotCommand.ExecuteAsync(null);
        var cardsBefore = p.Document.Current.Cards;

        // 6. Quit and reopen: same project, same history, undo history fresh.
        await Stop(vm, window);
        (vm, window) = Start(recent);
        Assert.Equal(["Wolves"], vm.Recent.Select(r => r.Name));
        await vm.OpenRecentCommand.ExecuteAsync(vm.Recent[0]);
        p = vm.Project!;
        Assert.Equal(cardsBefore.Values, p.Document.Current.Cards.Values);
        Assert.False(vm.UndoCommand.CanExecute(null));
        Assert.Equal(["Imported card list; fixed the Troll"], p.Session.Snapshots.List().Select(s => s.Message));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(8, window.GetVisualDescendants().OfType<DataGrid>().Single().ItemsSource!.Cast<object>().Count());

        // 7. Re-import the sheet after editing it in Google Sheets: changes update, nothing is duplicated.
        await ImportAsync(vm, EditedSheet, import =>
        {
            import.Rows.Single(r => r.Preview.StartsWith("TEST ROW", StringComparison.Ordinal)).Include = false;
            Assert.Equal("Card Name", import.Match.ToString()); // matched by card name
        });
        Assert.Equal(9, p.Grid.Rows.Count);
        Assert.Equal(p.Grid.Rows.Count, Rows(p).Select(r => Cell(p, r, "Card Name")).Distinct().Count());
        Assert.Equal("Hits first. Cannot be blocked.", Cell(p, "Goblin", "Rules"));
        Assert.Equal("Regenerates.", Cell(p, "Troll", "Rules")); // the sheet's text, as asked; the snapshot keeps the edit

        await Stop(vm, window);
    }

    private (MainWindowViewModel Vm, MainWindow Window) Start(string recentFile)
    {
        var vm = new MainWindowViewModel(_dialogs, new RecentProjects(recentFile));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        return (vm, window);
    }

    private static async Task Stop(MainWindowViewModel vm, MainWindow window)
    {
        await vm.DisposeAsync(); // waits for the last save, as closing the window does
        window.Close();
    }

    private async Task ImportAsync(MainWindowViewModel vm, string file, Action<ImportViewModel> review)
    {
        _dialogs.Files.Enqueue(file);
        _dialogs.Import = import =>
        {
            review(import);
            Assert.True(import.CanImport, import.Warnings);
            return true;
        };
        await vm.ImportCsvCommand.ExecuteAsync(null);
        Assert.Null(vm.Message);
    }

    private static FieldDef Field(ProjectViewModel p, string name) => p.Document.Current.Schema.FindByName(name)!;

    private static IEnumerable<CardId> Rows(ProjectViewModel p) => p.Grid.Rows.Select(r => r.Id);

    private static CardId Card(ProjectViewModel p, string name) => Rows(p).Single(r => Cell(p, r, "Card Name") == name);

    private static string Cell(ProjectViewModel p, CardId card, string field) => Wording.Of(p.Document.Current.Cards[card].Get(Field(p, field).Id));

    private static string Cell(ProjectViewModel p, string card, string field) => Cell(p, Card(p, card), field);

    private static string Cell(ProjectViewModel p, int row, string field) => Cell(p, p.Grid.Rows[row].Id, field);

    private static T Editor<T>(ProjectViewModel p, string field)
        where T : FieldEditor => p.Detail.Editors.OfType<T>().Single(e => e.Name == field);
}
