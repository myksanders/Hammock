using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Model;
using Hammock.Model.Units;
using Hammock.Services.Layouts;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>The New project window (ADR 0057): from a spreadsheet, an idea or the example to a set of cards on screen.</summary>
public sealed class NewGameTests : IAsyncLifetime
{
    private const string Sheet =
        "Creature,Mana,Element,Ability,ATK,HP,Notes\n" +
        "Ember Scout,2,Fire,\"When this enters, deal 1 damage to any unit.\",2,1,\n" +
        "Tidecaller,3,Water,\"Draw a card, then put one back.\",1,4,redo sky\n" +
        "Cinder Wolf,3,Fire,\"Charge.\",3,2,\n" +
        "Mist Heron,2,Water,\"Flying.\",1,2,\n";

    private static readonly string[] Pages = ["StartPage", "SheetPage", "IdeaPage", "DesignPage", "PlacePage"];

    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();
    private MainWindowViewModel _vm = null!;

    public ValueTask InitializeAsync()
    {
        _vm = new MainWindowViewModel(
            _dialogs, new RecentProjects(_temp.Sub("recent.json")), layouts: new LayoutLibrary(null, ShippedLayouts.Read), projects: _temp.Sub("Hammock"));
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await _vm.DisposeAsync();
        _temp.Dispose();
    }

    private Project Current => _vm.Project!.Document.Current;

    [AvaloniaFact]
    public async Task A_spreadsheet_becomes_a_project_with_its_cards_drawn_on_the_chosen_layout()
    {
        _dialogs.NewGame = async game =>
        {
            Assert.True(game.IsStart);
            Assert.False(game.CanCreate);
            await ChooseSheetAsync(game);
            Assert.True(game.IsSheet);
            Assert.Equal("Creature", game.NameColumn!.Header);
            Assert.Equal(Wording.Cards(4), game.SheetSummary);
            game.Columns.Single(c => c.Header == "Notes").Kind = SheetKind.All.Single(k => k.Type is null);
            await game.Previews;
            Assert.NotNull(game.Shown!.Picture);

            game.NextCommand.Execute(null);
            game.Start = game.Starts.Single(s => s.Label == "Unit");
            Assert.Equal("Element", game.Rows.Single(r => r.Name == "Realm").Choice.Label);
            Assert.Equal("Creature", game.Rows.Single(r => r.Name == "Name").Choice.Label);
            game.NextCommand.Execute(null);
            Assert.Equal("skyfall", game.Name);
            Assert.Equal(Path.GetFullPath(_temp.Sub("Hammock/skyfall")), game.Folder);
            Assert.False(Directory.Exists(game.Folder));
            game.Name = "Skyfall";
            return game.CanCreate;
        };

        await _vm.NewProjectCommand.ExecuteAsync(null);

        Assert.Equal("Skyfall", Current.Name);
        Assert.Equal(4, Current.Cards.Count);
        Assert.Null(Current.Schema.FindByName("Notes"));
        Assert.Equal("Unit", Assert.Single(Current.Templates.Values).Name);
        Assert.Equal(Current.Templates.Keys.Single(), Current.Sets[0].Template);
        Assert.Contains(Current.Swatches, s => s.Name == "Fire");
        Assert.Contains(Current.Swatches, s => s.Name == "Water");
        Assert.True(_vm.IsDesignMode);
        Assert.True(_vm.ShowsNextSteps);
        Assert.NotEmpty(_vm.Project!.Session.Fonts.Files());
    }

    [AvaloniaFact]
    public async Task An_idea_becomes_a_project_with_the_cards_typed()
    {
        _dialogs.NewGame = async game =>
        {
            game.StartWithCommand.Execute(NewGameRoute.Idea);
            game.IdeaFields.Single(f => f.Label == Strings.Idea_Stats).IsOn = true;
            game.IdeaFields.Single(f => f.Label == Strings.Idea_Type).Choices = "Beast, Relic";
            Cell(game, 0, Strings.Idea_Name).Text = "Lantern Fox";
            Cell(game, 0, Strings.Idea_Type).Text = "Beast";
            Cell(game, 0, Strings.Idea_Attack).Text = "3";

            // What was typed is still there when a field goes and comes back, and more cards can be added.
            game.IdeaFields.Single(f => f.Label == Strings.Idea_Stats).IsOn = false;
            game.IdeaFields.Single(f => f.Label == Strings.Idea_Stats).IsOn = true;
            Assert.Equal("3", Cell(game, 0, Strings.Idea_Attack).Text);
            game.AddIdeaCardCommand.Execute(null);
            Cell(game, 1, Strings.Idea_Name).Text = "Old Bell";
            Assert.Equal(Wording.Format(Strings.NewGame_CardOf, 2, 2), game.CardCaption);
            game.AddIdeaCardCommand.Execute(null); // left blank

            game.NextCommand.Execute(null);
            game.CardSize.Choice = SizePickerViewModel.Choices.Single(s => s.Size == PhysicalSize.Cards.Tarot);
            Assert.NotNull(game.SizeNote);
            game.NextCommand.Execute(null);
            await game.Previews;
            return true;
        };

        await _vm.NewProjectCommand.ExecuteAsync(null);

        Assert.Equal(Strings.NewGame_DefaultName, Current.Name);
        Assert.Equal(PhysicalSize.Cards.Tarot, Current.Sets[0].CardSize);
        var name = Current.Schema.FindByName(Strings.Idea_Name)!.Id;
        Assert.Equal(["Lantern Fox", "Old Bell"], Current.Cards.Values.Select(c => ((TextValue)c.Get(name)!).Text).Order(StringComparer.Ordinal));
        Assert.Equal(["Beast", "Relic"], Current.Schema.FindByName(Strings.Idea_Type)!.Choices);
        Assert.Contains(Current.Cards.Values, c => Equals(c.Get(Current.Schema.FindByName(Strings.Idea_Attack)!.Id), new NumberValue(3)));
        Assert.Contains(Current.Swatches, s => s.Name == "Relic");
    }

    [AvaloniaFact]
    public async Task The_example_opens_with_ten_cards_and_their_art()
    {
        _dialogs.NewGame = async game =>
        {
            game.StartWithCommand.Execute(NewGameRoute.Example);
            Assert.True(game.IsPlace);
            Assert.Equal(Wording.Format(Strings.NewGame_CardOf, 1, 10), game.CardCaption);
            game.TurnCommand.Execute("-1");
            Assert.Equal(Wording.Format(Strings.NewGame_CardOf, 10, 10), game.CardCaption);
            await game.Previews;
            Assert.NotNull(game.Shown!.Picture);
            return true;
        };

        await _vm.NewProjectCommand.ExecuteAsync(null);

        Assert.Equal(Strings.NewGame_ExampleName, Current.Name);
        Assert.Equal(10, Current.Cards.Count);
        Assert.All(Current.Cards.Values, c => Assert.True(File.Exists(_vm.Project!.LocateArt(c).Path)));
    }

    [AvaloniaFact]
    public async Task Cancelling_makes_nothing_and_leaves_the_open_project_open()
    {
        _dialogs.Folders.Enqueue(_temp.Sub("first"));
        _dialogs.Prompts.Enqueue("First");
        await _vm.NewProjectCommand.ExecuteAsync(null);
        Assert.True(_vm.IsCardsMode);
        Assert.False(_vm.ShowsNextSteps);
        _dialogs.NewGame = async game =>
        {
            await ChooseSheetAsync(game);
            game.NextCommand.Execute(null);
            game.NextCommand.Execute(null);
            return false;
        };

        await _vm.NewProjectCommand.ExecuteAsync(null);

        Assert.Equal("First", Current.Name);
        Assert.False(Directory.Exists(_temp.Sub("Hammock")));
    }

    [AvaloniaFact]
    public async Task Back_returns_page_by_page_and_another_way_can_be_chosen()
    {
        await using var game = Game();
        await ChooseSheetAsync(game);
        game.NextCommand.Execute(null);
        game.Rows.Single(r => r.Name == "Cost").Choice = game.Rows.Single(r => r.Name == "Cost").Choices[^1];
        game.NextCommand.Execute(null);
        game.BackCommand.Execute(null);
        Assert.True(game.IsDesign);
        game.BackCommand.Execute(null);
        Assert.True(game.IsSheet);
        game.NextCommand.Execute(null);
        Assert.True(game.Rows.Single(r => r.Name == "Cost").IsLeftOut); // nothing on the page before was changed

        game.BackCommand.Execute(null);
        game.BackCommand.Execute(null);
        Assert.True(game.IsStart);
        Assert.False(game.BackCommand.CanExecute(null));
        game.StartWithCommand.Execute(NewGameRoute.Idea);
        Assert.Equal(Strings.NewGame_DefaultName, game.Name);
        Assert.Equal(Strings.NewGame_SampleCard, game.CardCaption);
    }

    [AvaloniaFact]
    public async Task A_file_that_isnt_a_sheet_and_a_folder_that_cant_be_made_are_explained_in_the_window()
    {
        var times = 0;
        _dialogs.NewGame = async game =>
        {
            if (++times == 1)
            {
                _dialogs.Files.Enqueue(_temp.Sub("missing.csv"));
                await game.ChooseSheetCommand.ExecuteAsync(null);
                Assert.True(game.IsStart);
                Assert.NotNull(game.Message);

                await ChooseSheetAsync(game);
                Assert.Null(game.Message);
                game.NextCommand.Execute(null);
                game.NextCommand.Execute(null);
                await File.WriteAllTextAsync(_temp.Sub("Hammock"), "a file where the folder should go", TestContext.Current.CancellationToken);
                return true;
            }

            // The window comes back as it was, and another place does.
            Assert.True(game.IsPlace);
            Assert.NotNull(game.Message);
            _dialogs.Folders.Enqueue(_temp.Sub("elsewhere"));
            await game.ChooseFolderCommand.ExecuteAsync(null);
            return true;
        };

        await _vm.NewProjectCommand.ExecuteAsync(null);

        Assert.Equal(2, times);
        Assert.Equal(4, Current.Cards.Count);
        Assert.StartsWith(_temp.Sub("elsewhere"), _vm.Project!.Session.Path, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task The_window_shows_one_page_at_a_time_and_its_lists_keep_what_was_chosen()
    {
        await using var game = Game();
        var window = new NewGameWindow { DataContext = game };
        window.Show();
        string Page() => Pages.Single(n => window.FindControl<Control>(n)!.IsVisible);
        Assert.Equal("StartPage", Page());

        await ChooseSheetAsync(game);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("SheetPage", Page());
        Assert.Equal("Creature", ((MatchChoice)window.FindControl<ComboBox>("NameColumn")!.SelectedItem!).Header);
        Assert.Equal(7, window.FindControl<ItemsControl>("ColumnList")!.GetVisualDescendants().OfType<ComboBox>().Count(c => c.SelectedItem is SheetKind));

        game.NextCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("DesignPage", Page());
        var before = game.Start!.Matches;
        window.FindControl<ListBox>("LayoutList")!.SelectedIndex = 3;
        Dispatcher.UIThread.RunJobs();
        window.FindControl<ListBox>("LayoutList")!.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(before, game.Start!.Matches);

        game.NextCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("PlacePage", Page());
        Assert.True(window.FindControl<Button>("CreateButton")!.IsEffectivelyEnabled);
        game.Name = " ";
        Dispatcher.UIThread.RunJobs();
        Assert.False(window.FindControl<Button>("CreateButton")!.IsEffectivelyEnabled);
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_three_things_to_try_can_be_tried_and_the_bar_closed()
    {
        _dialogs.NewGame = async game =>
        {
            await ChooseSheetAsync(game);
            game.NextCommand.Execute(null);
            game.NextCommand.Execute(null);
            return true;
        };
        await _vm.NewProjectCommand.ExecuteAsync(null);
        _vm.Mode = 0;

        _vm.TryColoursCommand.Execute(null);
        Assert.True(_vm.IsDesignMode);
        var design = _vm.Project!.Design.Session!;
        var selected = Assert.Single(design.Selection);
        Assert.Contains(design.Template.Bindings, b => b.Layer == selected);

        _vm.DismissNextStepsCommand.Execute(null);
        Assert.False(_vm.ShowsNextSteps);
    }

    private NewGameViewModel Game() =>
        new(_dialogs, new LayoutLibrary(null, ShippedLayouts.Read), () => new ExampleGame(ShippedProjects.Example(), Strings.DefaultSetName), _temp.Sub("Hammock"));

    private static IdeaCell Cell(NewGameViewModel game, int card, string field) => game.IdeaCards[card].Cells.Single(c => c.Label == field);

    private async Task ChooseSheetAsync(NewGameViewModel game)
    {
        var file = _temp.Sub("skyfall.csv");
        await File.WriteAllTextAsync(file, Sheet, TestContext.Current.CancellationToken);
        _dialogs.Files.Enqueue(file);
        await game.ChooseSheetCommand.ExecuteAsync(null);
    }
}
