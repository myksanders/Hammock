using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Services.Layouts;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>The New template window's gallery, and the person's own starting layouts (ADR 0056).</summary>
public sealed class NewTemplateGalleryTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task The_gallery_shows_every_layout_drawn_with_a_card_of_the_set()
    {
        var (window, vm) = await OpenAsync();
        await EmptyFrameAsync(vm, "Mine");
        _dialogs.InNewTemplate = async asked =>
        {
            Assert.Equal([Strings.NewTemplate_Empty, "Classic", "Full art", "Unit", "Saga", "Sideways", "Mine"], asked.Starts.Select(s => s.Label));
            Assert.True(asked.HasCards);
            await asked.Previews;
            Assert.All(asked.Starts.Skip(1), s => Assert.NotNull(s.Picture));
        };
        _dialogs.NewTemplate = _ => false;

        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);

        Assert.Single(vm.Project.Document.Current.Templates);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Choosing_a_layout_adds_it_with_its_fonts_and_swatches_as_one_step()
    {
        var (window, vm) = await OpenAsync();
        var project = vm.Project!;
        var fields = project.Document.Current.Schema.Fields.Count;
        _dialogs.NewTemplate = asked =>
        {
            asked.Start = asked.Starts.Single(s => s.Label == "Unit");
            Assert.Equal("Unit", asked.Name);
            Assert.True(asked.HasRows);
            Assert.Equal("Cost", Row(asked, "Cost").Choice.Label);
            return true;
        };

        await project.Design.NewTemplateCommand.ExecuteAsync(null);

        var made = Assert.Single(project.Document.Current.Templates.Values);
        Assert.Equal("Unit", made.Name);
        Assert.Equal("Unit", project.Design.SelectedTemplate!.Name);
        Assert.Equal(fields, project.Document.Current.Schema.Fields.Count);
        Assert.NotEmpty(project.Document.Current.Swatches);
        Assert.All(LayoutUses.FontFamilies(made), f => Assert.NotEmpty(project.Typesetter.Fonts.FilesOf(f)));

        project.Document.Undo();
        Assert.Empty(project.Document.Current.Templates);
        Assert.Empty(project.Document.Current.Swatches);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_match_can_be_changed_which_draws_the_layout_again()
    {
        var (window, vm) = await OpenAsync();
        var project = vm.Project!;
        _dialogs.InNewTemplate = async asked =>
        {
            var classic = asked.Start = asked.Starts.Single(s => s.Label == "Classic");
            await asked.Previews;
            var before = classic.Picture;

            Choose(Row(asked, "Cost"), Strings.NewTemplate_LeaveOut);
            Choose(Row(asked, "Flavour"), Wording.Format(Strings.NewTemplate_AddField, "Flavour"));
            await asked.Previews;
            Assert.NotSame(before, classic.Picture);
            Assert.True(Row(asked, "Cost").IsLeftOut);

            // Looking at another layout and coming back keeps what was chosen.
            asked.Start = asked.Starts.Single(s => s.Label == "Saga");
            asked.Start = classic;
            Assert.True(Row(asked, "Cost").IsLeftOut);
        };
        _dialogs.NewTemplate = _ => true;

        await project.Design.NewTemplateCommand.ExecuteAsync(null);

        var current = project.Document.Current;
        var uses = LayoutUses.Fields(current.Templates.Values.Single());
        Assert.DoesNotContain(current.Schema.FindByName("Cost")!.Id, uses);
        Assert.Contains(current.Schema.FindByName("Flavour")!.Id, uses);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_template_saved_as_a_layout_is_offered_in_another_project()
    {
        var (window, vm) = await OpenAsync();
        await EmptyFrameAsync(vm, "Relic frame");
        _dialogs.Prompts.Enqueue("Relic");
        await vm.Project!.Design.SaveLayoutCommand.ExecuteAsync(null);
        Assert.Equal(Wording.Format(Strings.Layouts_Saved, "Relic"), vm.Message);
        await CloseAsync(window);

        (window, vm) = await OpenAsync();
        _dialogs.NewTemplate = asked =>
        {
            var own = asked.Starts.Single(s => s.IsOwn);
            Assert.Equal(("Relic", Strings.NewTemplate_FromYou), (own.Label, own.Source));
            asked.Start = own;
            return true;
        };
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        Assert.Equal("Relic", vm.Project.Document.Current.Templates.Values.Single().Name);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Saving_under_a_name_already_used_asks_before_replacing()
    {
        var (window, vm) = await OpenAsync();
        await EmptyFrameAsync(vm, "Relic");
        var design = vm.Project!.Design;
        _dialogs.Prompts.Enqueue("Relic");
        await design.SaveLayoutCommand.ExecuteAsync(null);

        _dialogs.Prompts.Enqueue("Relic");
        _dialogs.Choices.Enqueue(1);
        await design.SaveLayoutCommand.ExecuteAsync(null);
        _dialogs.Prompts.Enqueue("Relic");
        _dialogs.Choices.Enqueue(0);
        await design.SaveLayoutCommand.ExecuteAsync(null);

        Assert.Empty(_dialogs.Choices);
        Assert.Single(vm.Layouts.Own());
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_layout_can_be_shared_as_a_file_brought_in_and_removed()
    {
        var (window, vm) = await OpenAsync();
        await EmptyFrameAsync(vm, "Relic");
        var design = vm.Project!.Design;
        _dialogs.Prompts.Enqueue("Relic");
        await design.SaveLayoutCommand.ExecuteAsync(null);
        var file = _temp.Sub("shared" + LayoutLibrary.Extension);
        _dialogs.InNewTemplate = async asked =>
        {
            asked.Start = asked.Starts.Single(s => s.IsOwn);
            _dialogs.Files.Enqueue(file);
            await asked.ExportLayoutCommand.ExecuteAsync(null);
            Assert.True(File.Exists(file));

            _dialogs.Choices.Enqueue(0);
            await asked.RemoveLayoutCommand.ExecuteAsync(null);
            Assert.DoesNotContain(asked.Starts, s => s.IsOwn);
            Assert.True(asked.Start!.IsEmpty);
            Assert.Empty(vm.Layouts.Own());

            _dialogs.Files.Enqueue(file);
            await asked.ImportLayoutCommand.ExecuteAsync(null);
            Assert.Same(asked.Start, asked.Starts[6]);
            Assert.Equal("Relic", asked.Start.Label);
            Assert.True(asked.IsOwn);
            Assert.Null(asked.Message);

            await File.WriteAllTextAsync(file, "not a layout", TestContext.Current.CancellationToken);
            _dialogs.Files.Enqueue(file);
            await asked.ImportLayoutCommand.ExecuteAsync(null);
            Assert.Equal(Wording.Format(Strings.Layouts_CantRead, Path.GetFileName(file)), asked.Message);
        };
        _dialogs.NewTemplate = _ => false;

        await design.NewTemplateCommand.ExecuteAsync(null);

        Assert.Single(vm.Layouts.Own());
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_window_lists_the_choices_and_the_fields_of_the_one_chosen()
    {
        var (window, vm) = await OpenAsync();
        _dialogs.InNewTemplate = async asked =>
        {
            var shown = new NewTemplateWindow { DataContext = asked };
            shown.Show();
            await asked.Previews;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(asked.Starts.Count, shown.GetVisualDescendants().OfType<ListBoxItem>().Count(i => i.DataContext is TemplateStart));
            var fields = shown.FindControl<ItemsControl>("FieldList")!;
            Assert.Empty(fields.GetVisualDescendants().OfType<ComboBox>());

            shown.FindControl<ListBox>("StartList")!.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Classic", asked.Start!.Label);
            Assert.Equal(asked.Rows.Count, fields.GetVisualDescendants().OfType<ComboBox>().Count());
            Assert.All(fields.GetVisualDescendants().OfType<ComboBox>(), c => Assert.NotNull(c.SelectedItem));

            // Going to another layout must not lose the first one's matches.
            var before = asked.Start.Matches;
            shown.FindControl<ListBox>("StartList")!.SelectedIndex = 3;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(before, asked.Starts[1].Matches);
            shown.Close();
        };
        _dialogs.NewTemplate = _ => false;

        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }

    private static MatchRow Row(NewTemplateViewModel asked, string field) => asked.Rows.Single(r => r.Name == field);

    private static void Choose(MatchRow row, string label) => row.Choice = row.Choices.Single(c => c.Label == label);

    private async Task EmptyFrameAsync(MainWindowViewModel vm, string name)
    {
        _dialogs.Prompts.Enqueue(name);
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
    }

    // The same person, so the same layouts, each time it opens.
    private async Task<(MainWindow Window, MainWindowViewModel Vm)> OpenAsync()
    {
        _dialogs.InNewTemplate = _ => Task.CompletedTask;
        _dialogs.NewTemplate = null;
        var vm = new MainWindowViewModel(
            _dialogs, new Hammock.Services.Projects.RecentProjects(_temp.Sub("recent.json")), layouts: new LayoutLibrary(_temp.Sub("layouts"), ShippedLayouts.Read));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(ProjectOnDisk.Sample(_temp, cards: 3));
        Dispatcher.UIThread.RunJobs();
        return (window, vm);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
