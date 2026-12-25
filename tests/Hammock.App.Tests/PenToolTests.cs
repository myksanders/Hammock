using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Controls;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>The pen, the tools under it and direct selection in the real window (0.18, ADR 0052).</summary>
public sealed class PenToolTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Undo_works_on_the_path_being_drawn_a_point_at_a_time_then_on_the_project()
    {
        var (window, vm, design, canvas) = await OpenAsync();
        Rectangle(design);
        var undoRectangle = vm.UndoText;

        Key(window, PhysicalKey.P);
        ClickAt(window, canvas, 100, 100);
        ClickAt(window, canvas, 140, 100);
        ClickAt(window, canvas, 140, 140);
        Assert.Equal(3, design.Session!.PenAnchors!.Count);
        Assert.Equal(Wording.Format(Strings.Menu_UndoWhat, Strings.Edit_PenPoint), vm.UndoText);
        Assert.False(vm.RedoCommand.CanExecute(null));

        Key(window, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Equal(2, design.Session.PenAnchors.Count);
        Key(window, PhysicalKey.Y, RawInputModifiers.Control);
        Assert.Equal(3, design.Session.PenAnchors.Count);
        for (var i = 0; i < 3; i++)
        {
            Key(window, PhysicalKey.Z, RawInputModifiers.Control);
        }

        Assert.Null(design.Session.PenAnchors);
        Assert.Single(design.Session.Template.Layers); // the rectangle was left alone
        Assert.Equal(undoRectangle, vm.UndoText);
        Key(window, PhysicalKey.Z, RawInputModifiers.Control);
        Assert.Empty(design.Session.Template.Layers);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_keys_pick_the_tools_under_the_pen_and_its_button_shows_the_last_one()
    {
        var (window, _, design, canvas) = await OpenAsync();
        Rectangle(design);
        ClickAt(window, canvas, 5, 5); // the canvas has the keys

        Key(window, PhysicalKey.C);
        Assert.Equal(DesignTool.Scissors, design.Tool);
        Assert.Equal("Icon.Scissors", design.PenGroupIcon);
        Key(window, PhysicalKey.C, RawInputModifiers.Shift);
        Assert.Equal(DesignTool.AnchorPoint, design.Tool);
        Key(window, PhysicalKey.Minus);
        Assert.Equal(DesignTool.DeleteAnchor, design.Tool);
        Key(window, PhysicalKey.Equal, RawInputModifiers.Shift);
        Assert.Equal(DesignTool.AddAnchor, design.Tool);

        Key(window, PhysicalKey.V);
        Assert.False(design.IsPenTool);
        Assert.Equal(DesignTool.AddAnchor, design.PenGroupTool);
        var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "PenButton");
        button.Command!.Execute(button.CommandParameter);
        Assert.Equal(DesignTool.AddAnchor, design.Tool);
        Key(window, PhysicalKey.P);
        Assert.Equal(DesignTool.Pen, design.PenGroupTool);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_rectangles_point_is_dragged_at_once_with_no_question_and_undo_brings_the_rectangle_back()
    {
        var (window, vm, design, canvas) = await OpenAsync();
        Rectangle(design);
        design.UseToolCommand.Execute(DesignTool.DirectSelect);
        Dispatcher.UIThread.RunJobs();

        var from = At(canvas, window, 80, 60);
        window.MouseMove(from);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(At(canvas, window, 90, 70));
        window.MouseMove(At(canvas, window, 100, 80));
        window.MouseUp(At(canvas, window, 100, 80), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        var path = Assert.IsType<PathLayer>(design.Session!.Template.Layers.Single());
        Assert.Equal(4, PathEdits.Anchors(path.Path).Single().Anchors.Count);
        vm.UndoCommand.Execute(null);
        Assert.IsType<RectangleLayer>(design.Session.Template.Layers.Single());
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Properties_shows_the_picked_points_place_and_changes_it_and_its_kind()
    {
        var (window, _, design, canvas) = await OpenAsync();
        Rectangle(design);
        Assert.False(design.HasPoints);
        design.UseToolCommand.Execute(DesignTool.DirectSelect);
        ClickAt(window, canvas, 80, 60);

        Assert.True(design.HasPoints);
        Assert.Equal("28.22 mm", design.PointX);
        Assert.Equal("21.17 mm", design.PointY);

        // Leaving the boxes as they are changes nothing: it is still a rectangle.
        design.CommitPoints();
        Assert.IsType<RectangleLayer>(design.Session!.Template.Layers.Single());

        design.PointX = "30";
        design.CommitPoints();
        Assert.Equal("30 mm", design.PointX);
        Assert.Equal(new PointD(30 * 72 / 25.4, 60), design.Session.PickedPlaces.Single(), (a, b) => Math.Abs(a.X - b.X) < 0.01 && Math.Abs(a.Y - b.Y) < 0.01);

        design.PointX = "nonsense";
        design.CommitPoints();
        Assert.Equal("30 mm", design.PointX);

        design.MakeSmoothCommand.Execute(null);
        Assert.True(design.Session.EditablePaths.Single().Figures[0].Anchors[2].IsSmooth);
        design.MakeCornersCommand.Execute(null);
        Assert.False(design.Session.EditablePaths.Single().Figures[0].Anchors[2].HasHandles);

        design.CutAtPointsCommand.Execute(null);
        Assert.False(design.Session.EditablePaths.Single().Figures[0].Closed);
        Assert.False(design.HasPoints);
        await CloseAsync(window);
    }

    private static void Rectangle(DesignViewModel design)
    {
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        design.Session!.Press(new PointD(20, 20), default, 1);
        design.Session.DragTo(new PointD(80, 60), default, 1);
        design.Session.Release();
        Dispatcher.UIThread.RunJobs();
    }

    private static Point At(CardCanvas canvas, Window window, double x, double y) => canvas.TranslatePoint(canvas.ToScreen(new PointD(x, y)), window)!.Value;

    private static void ClickAt(Window window, CardCanvas canvas, double x, double y)
    {
        var at = At(canvas, window, x, y);
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Key(Window window, PhysicalKey key, RawInputModifiers modifiers = RawInputModifiers.None)
    {
        window.KeyPressQwerty(key, modifiers);
        window.KeyReleaseQwerty(key, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private async Task<(MainWindow Window, MainWindowViewModel Vm, DesignViewModel Design, CardCanvas Canvas)> OpenAsync()
    {
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs, new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(ProjectOnDisk.Sample(_temp, cards: 1));
        vm.Mode = 1;
        dialogs.Prompts.Enqueue("Frame");
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
        var canvas = window.GetVisualDescendants().OfType<CardCanvas>().First(c => c.Name == "Canvas" && c.Session is not null);
        canvas.Focus();
        return (window, vm, vm.Project.Design, canvas);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
