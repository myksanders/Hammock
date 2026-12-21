using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Model;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>Phase 3 step 7: the Find and Replace window.</summary>
public sealed class FindReplaceTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Ctrl_H_opens_it_on_this_sets_text_fields()
    {
        var (window, vm, dialogs) = await OpenAsync();
        FindReplaceViewModel? shown = null;
        dialogs.FindReplace = f =>
        {
            shown = f;
            return Task.CompletedTask;
        };

        await vm.FindReplaceCommand.ExecuteAsync(null);

        Assert.Contains(nameof(IDialogs.ShowFindReplaceAsync), dialogs.Asked);
        Assert.Equal(FindScope.Set, shown!.Scope.Scope);
        Assert.Equal(["Name", "Rules"], shown.Fields.Select(f => f.Name));
        Assert.Equal(Strings.Find_TypeSomething, shown.Summary);
        Assert.False(shown.ReplaceTickedCommand.CanExecute(null));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Every_change_is_listed_and_only_the_ticked_ones_are_made_as_one_undo_step()
    {
        var (window, vm, _) = await OpenAsync();
        var project = vm.Project!;
        var (cards, rules) = Rules(project, "A goblin.", "Two goblins.", "No one.");
        var find = new FindReplaceViewModel(project) { Find = "goblin", Replace = "orc" };

        Assert.Equal(2, find.Rows.Count);
        Assert.Equal("Two goblins.", find.Rows[1].Before);
        Assert.Equal("Two orcs.", find.Rows[1].After);
        Assert.Equal(Wording.Format(Strings.Find_Changes, Wording.Format(Strings.Find_ChangeCount, 2), Wording.Cards(2)), find.Summary);

        find.Rows[0].IsChecked = false;
        Assert.Equal(Wording.Format(Strings.Find_ChangesTicked, 1, Wording.Format(Strings.Find_ChangeCount, 2), Wording.Cards(1)), find.Summary);
        var before = project.Document.Current;
        find.ReplaceTickedCommand.Execute(null);

        Assert.Equal("A goblin.", Text(project, cards[0], rules));
        Assert.Equal("Two orcs.", Text(project, cards[1], rules));
        Assert.Equal(EditLabels.ReplaceText, project.Document.UndoLabel);
        Assert.Single(find.Rows); // looked again: only the one left alone
        Assert.NotEmpty(find.Done);
        project.Document.Undo();
        Assert.Equal(before, project.Document.Current);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_cards_looked_through_follow_the_choice_and_the_fields_their_ticks()
    {
        var (window, vm, _) = await OpenAsync();
        var project = vm.Project!;
        var (cards, _) = Rules(project, "Fast", "Fast", "Fast");
        var name = project.Document.Current.Schema.FindByName("Name")!.Id;
        project.Session.Commands.SetValue(cards[0], name, new TextValue("Fast one"));
        project.Grid.Select([cards[1]]);
        var find = new FindReplaceViewModel(project) { Find = "Fast", Replace = "Quick" };
        Assert.Equal(4, find.Rows.Count);

        find.Scope = find.Scopes.Single(s => s.Scope == FindScope.Selected);
        Assert.Equal(cards[1], Assert.Single(find.Rows).Change.Card);

        find.Scope = find.Scopes.Single(s => s.Scope == FindScope.Project);
        find.Fields.Single(f => f.Name == "Rules").IsChecked = false;
        Assert.Equal(name, Assert.Single(find.Rows).Change.Field);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_pattern_that_cant_be_read_is_explained_and_finds_nothing()
    {
        var (window, vm, _) = await OpenAsync();
        var project = vm.Project!;
        Rules(project, "Deal 3 damage.", "", "");
        var find = new FindReplaceViewModel(project) { Find = @"(\d+ damage", UsePattern = true };

        Assert.Equal(Wording.Format(Strings.Find_ProblemUnreadableAt, 12), find.Problem);
        Assert.Empty(find.Rows);
        Assert.False(find.ReplaceTickedCommand.CanExecute(null));

        find.Find = @"(\d+) damage";
        find.Replace = "$1 {DMG}";
        Assert.Empty(find.Problem);
        Assert.Equal("Deal 3 {DMG}.", Assert.Single(find.Rows).After);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_window_lists_the_changes()
    {
        var (window, vm, _) = await OpenAsync();
        var project = vm.Project!;
        Rules(project, "A goblin.", "", "");
        var find = new FindReplaceWindow { DataContext = new FindReplaceViewModel(project) { Find = "goblin", Replace = "orc" } };
        find.Show();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(1, find.FindControl<ListBox>("ChangeList")!.ItemCount);
        Assert.True(find.FindControl<Button>("ReplaceButton")!.IsEffectivelyEnabled);
        find.Close();
        await CloseAsync(window);
    }

    private static (CardId[] Cards, FieldId Rules) Rules(ProjectViewModel project, params string[] texts)
    {
        var current = project.Document.Current;
        var rules = current.Schema.FindByName("Rules")!.Id;
        var cards = current.CardsIn(current.Sets[0].Id).Select(c => c.Id).ToArray();
        for (var i = 0; i < texts.Length; i++)
        {
            project.Session.Commands.SetValue(cards[i], rules, texts[i].Length == 0 ? null : new TextValue(texts[i]));
        }

        return (cards, rules);
    }

    private static string? Text(ProjectViewModel project, CardId card, FieldId field) =>
        (project.Document.Current.Cards[card].Get(field) as TextValue)?.Text;

    private async Task<(MainWindow Window, MainWindowViewModel Vm, FakeDialogs Dialogs)> OpenAsync()
    {
        var path = ProjectOnDisk.Sample(_temp, cards: 3);
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs, new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(path);
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
