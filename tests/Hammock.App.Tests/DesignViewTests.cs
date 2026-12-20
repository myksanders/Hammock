using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

public sealed class DesignViewTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task The_design_tab_shows_the_designer_in_place_of_the_cards()
    {
        var (window, vm, _) = await OpenAsync();

        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();

        Assert.False(window.FindControl<ProjectView>("ProjectView")!.IsVisible);
        Assert.True(window.FindControl<DesignView>("DesignView")!.IsVisible);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_new_template_is_used_by_the_selected_set_and_opens_on_the_canvas()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = vm.Project!.Design;

        dialogs.Prompts.Enqueue("Unit frame");
        await design.NewTemplateCommand.ExecuteAsync(null);

        var item = Assert.Single(design.Templates);
        Assert.Equal("Unit frame", item.Name);
        Assert.True(item.IsSetTemplate);
        Assert.Same(item, design.SelectedTemplate);
        Assert.NotNull(design.Session);
        Assert.NotNull(design.Drawing);
        Assert.Equal(3, design.PreviewCards.Count);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Drawing_a_rectangle_adds_a_selected_layer_whose_size_shows_in_millimetres()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);

        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));

        var row = Assert.Single(design.Layers);
        Assert.Equal(Strings.Layer_Rectangle, row.Name);
        Assert.Equal([row], design.SelectedLayers);
        Assert.True(design.HasSingleSelection);
        Assert.Equal("20 mm", design.Width);
        Assert.Equal("10 mm", design.Height);
        Assert.True(design.IsSelectTool);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Typing_a_width_resizes_the_layer_and_undo_puts_it_back()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));

        design.Width = "30";
        design.CommitProperties();

        Assert.Equal("30 mm", design.Width);
        var layer = design.Session!.Template.Layers.Single();
        Assert.Equal(Mm(30), LayerGeometry.LocalBounds(layer).Width * layer.Transform.ScaleX, 2);

        vm.UndoCommand.Execute(null);
        Assert.Equal("20 mm", design.Width);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Text_that_is_not_a_length_is_put_back()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 20, 10 + Mm(20), 20 + Mm(10));

        design.X = "left a bit";
        design.CommitProperties();

        Assert.NotEqual("left a bit", design.X);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Hiding_a_layer_from_its_row_hides_it_on_the_card()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 20, 60, 50);

        design.Layers.Single().ToggleVisibleCommand.Execute(null);

        Assert.False(design.Layers.Single().Visible);
        Assert.False(design.Session!.Template.Layers.Single().Visible);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Choosing_layers_in_the_panel_selects_them_on_the_canvas()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        DrawRectangle(design, 10, 10, 40, 40);
        DrawRectangle(design, 60, 60, 90, 90);

        design.SelectLayers(design.Layers.Select(r => r.Id));

        Assert.Equal(2, design.Session!.Selection.Count);
        Assert.Equal(2, design.SelectedLayers.Count);
        Assert.False(design.HasSingleSelection);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Keys_choose_tools_and_group_like_illustrator()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithTemplateAsync(vm, dialogs);
        vm.Mode = 1;
        Dispatcher.UIThread.RunJobs();
        DrawRectangle(design, 10, 10, 40, 40);
        DrawRectangle(design, 60, 60, 90, 90);
        var view = window.FindControl<DesignView>("DesignView")!;
        view.FindControl<Controls.CardCanvas>("Canvas")!.Focus();

        window.KeyPress(Key.L, RawInputModifiers.None, PhysicalKey.L, "l");
        Assert.True(design.IsEllipseTool);
        window.KeyPress(Key.V, RawInputModifiers.None, PhysicalKey.V, "v");
        Assert.True(design.IsSelectTool);

        window.KeyPress(Key.A, RawInputModifiers.Control, PhysicalKey.A, "a");
        window.KeyPress(Key.G, RawInputModifiers.Control, PhysicalKey.G, "g");
        var group = Assert.IsType<GroupLayer>(design.Session!.Template.Layers.Single());
        Assert.Equal(3, design.Layers.Count);
        Assert.Equal(group.Id, design.Layers[0].Id);

        window.KeyPress(Key.G, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.G, "G");
        Assert.Equal(2, design.Session.Template.Layers.Count);
        await CloseAsync(window);
    }

    private static double Mm(double mm) => mm * 72 / 25.4;

    private static void DrawRectangle(DesignViewModel design, double x1, double y1, double x2, double y2)
    {
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        var session = design.Session!;
        session.Press(new PointD(x1, y1), default, 1);
        session.DragTo(new PointD(x2, y2), default, 1);
        session.Release();
        Dispatcher.UIThread.RunJobs();
    }

    private static async Task<DesignViewModel> WithTemplateAsync(MainWindowViewModel vm, FakeDialogs dialogs)
    {
        dialogs.Prompts.Enqueue("Frame");
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        return vm.Project.Design;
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
