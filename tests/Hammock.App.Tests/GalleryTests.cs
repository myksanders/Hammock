using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>Step 9: the set gallery beside the grid.</summary>
public sealed class GalleryTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Without_a_template_the_gallery_says_how_to_get_one()
    {
        var (window, vm, _) = await OpenAsync();

        Assert.True(vm.Project!.Gallery.NeedsTemplate);
        Assert.Equal(3, vm.Project.Gallery.Items.Count);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Every_card_is_drawn_and_an_edit_redraws_only_its_card()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var gallery = vm.Project!.Gallery;
        await Until(() => gallery.Items.All(i => i.Thumbnail is not null));
        Assert.False(gallery.NeedsTemplate);
        Assert.Equal(300, gallery.Thumbnails.DrawnWidth(gallery.Items[0].Id)); // twice the 150 shown, for sharp screens
        var before = gallery.Items.ToDictionary(i => i.Id, i => i.Thumbnail);

        var edited = gallery.Items[1].Id;
        vm.Project.Session.Commands.SetValue(edited, vm.Project.Document.Current.Schema.FindByName("Name")!.Id, new TextValue("Renamed"));
        await Until(() => gallery.Items[1].Thumbnail != before[edited] && vm.Project.Gallery.Thumbnails.Pending == 0);

        Assert.Equal("Renamed", gallery.Items[1].Label);
        Assert.Same(before[gallery.Items[0].Id], gallery.Items[0].Thumbnail);
        Assert.Same(before[gallery.Items[2].Id], gallery.Items[2].Thumbnail);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Choosing_a_thumbnail_selects_its_card_and_the_gallery_follows_the_filter()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;

        project.Gallery.Selected = project.Gallery.Items[2];
        Assert.Equal([project.Gallery.Items[2].Id], project.Grid.Selection);

        project.Grid.Filter = "Card 1";
        Assert.Equal(["Card 1"], project.Gallery.Items.Select(i => i.Label));

        // Find cards' clear button shows while it holds words, and empties it.
        Assert.True(project.Grid.IsFiltered);
        project.Grid.ClearFilterCommand.Execute(null);
        Assert.False(project.Grid.IsFiltered);
        Assert.True(project.Gallery.Items.Count > 1);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_card_chosen_in_Cards_is_the_one_Design_previews_and_the_other_way_round()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;
        var design = project.Design;
        var (first, third) = (project.Gallery.Items[0].Id, project.Gallery.Items[2].Id);

        project.Gallery.Selected = project.Gallery.Items[2];
        Assert.Equal(third, design.PreviewCard!.Id);

        design.PreviewCard = design.PreviewCards.Single(p => p.Id == first);
        Assert.Equal([first], project.Grid.Selection);
        Assert.Equal(first, project.Gallery.Selected?.Id);

        // Several cards chosen: a preview among them stays.
        project.Grid.SetSelection([third, first]);
        Assert.Equal(first, design.PreviewCard!.Id);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_bigger_size_draws_the_cards_again_at_that_size()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var gallery = vm.Project!.Gallery;

        gallery.Size = 250;

        await Until(() => gallery.Items.All(i => gallery.Thumbnails.DrawnWidth(i.Id) == 500));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Closing_the_project_waits_for_the_card_being_drawn_before_freeing_what_it_is_drawn_with()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;
        project.Gallery.Size = 400;
        Assert.True(project.Gallery.Thumbnails.Pending > 0);

        await CloseAsync(window);

        // Nothing is still drawing with the pictures, kept looks or proof profile the project has freed.
        Assert.True(project.Gallery.StopAsync().IsCompleted);
        Assert.Equal(0, project.Looks.Count);
    }

    [AvaloniaFact]
    public async Task Text_that_doesnt_fit_is_marked_in_the_grid_and_gallery_and_listed_until_it_fits()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs);
        var project = vm.Project!;
        await project.TextChecks.Idle;
        Assert.False(project.Problems.HasProblems);

        // A name far too long for its frame, on the second card.
        var card = project.Gallery.Items[1].Id;
        var name = project.Document.Current.Schema.FindByName("Name")!.Id;
        project.Session.Commands.SetValue(card, name, new TextValue(string.Concat(Enumerable.Repeat("Much too long a name ", 40))));
        await Until(() => project.TextChecks.Idle.IsCompleted && project.Problems.HasProblems);

        var frame = Assert.Single(project.TextChecks.Overset(card));
        Assert.Equal(project.Design.Session!.Template.AllLayers().OfType<Model.Templates.TextLayer>().Single().Name, frame.Name);
        Assert.True(project.Grid.Rows.Single(r => r.Id == card).Overset);
        Assert.True(project.Gallery.Items[1].Overset);
        Assert.False(project.Gallery.Items[0].Overset);
        Assert.True(project.Design.PreviewCards.Single(p => p.Id == card).Overset); // Design's "Preview with" too
        Assert.All(project.Design.PreviewCards.Where(p => p.Id != card), p => Assert.False(p.Overset));
        var row = Assert.Single(project.Problems.Rows);
        Assert.Equal(card, row.Card);
        Assert.Equal(Hammock.App.Resources.Strings.Problems_OneCard, project.Problems.Summary);
        Assert.Equal("1", project.Problems.Count);
        Assert.Contains(frame.Name, row.Frames, StringComparison.Ordinal);

        // Choosing it shows the card, even past a filter that hid it.
        project.Grid.Filter = "nothing matches this";
        project.Problems.ShowCommand.Execute(row);
        Assert.Equal([card], project.Grid.Selection);

        // Shortened, it fits again.
        project.Session.Commands.SetValue(card, name, new TextValue("Short"));
        await Until(() => project.TextChecks.Idle.IsCompleted && !project.Problems.HasProblems);
        Assert.False(project.Gallery.Items[1].Overset);
        Assert.False(project.Design.PreviewCards.Single(p => p.Id == card).Overset);
        await CloseAsync(window);
    }

    private static async Task WithTemplateAsync(MainWindowViewModel vm, FakeDialogs dialogs)
    {
        dialogs.Prompts.Enqueue("Frame");
        var design = vm.Project!.Design;
        await design.NewTemplateCommand.ExecuteAsync(null);
        design.UseToolCommand.Execute(DesignTool.Text);
        var session = design.Session!;
        session.Press(new PointD(10, 10), default, 1);
        session.DragTo(new PointD(150, 40), default, 1);
        session.Release();
        design.Text.Words = "{Name}";
        design.Text.CommitWords();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 250 && !condition(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.True(condition(), "Gave up waiting.");
    }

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
