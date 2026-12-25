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

/// <summary>Reflecting layers and symmetrical paths in the real window (0.19, ADR 0055).</summary>
public sealed class SymmetryTests : IDisposable
{
    // The sample card is 63 mm wide: its middle, in points.
    private const double Middle = 31.5 * 72 / 25.4;

    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Mirror_mode_draws_both_sides_with_the_pen_and_edits_them_from_either()
    {
        var (window, vm, design, canvas) = await OpenAsync();

        Key(window, PhysicalKey.M, RawInputModifiers.Shift); // nothing selected: takes up the pen
        Assert.Equal(DesignTool.Pen, design.Tool);
        Assert.True(design.IsSymmetryOn);
        Assert.Contains("active", Named<Button>(window, "SymmetryButton").Classes);
        Assert.Contains("active", Named<Button>(window, "PenLeftRightButton").Classes);

        ClickAt(window, canvas, Middle, 40);
        ClickAt(window, canvas, 40, 80);
        ClickAt(window, canvas, Middle, 140);
        var path = Assert.IsType<PathLayer>(Assert.Single(design.Session!.Template.Layers));
        Assert.True(Assert.Single(path.Outline.Figures).Closed);
        Assert.Equal("31.5 mm", design.AxisX);
        Assert.False(design.HasAxisY);

        Key(window, PhysicalKey.A);
        Dispatcher.UIThread.RunJobs();
        var right = (2 * Middle) - 40;
        window.MouseMove(At(canvas, window, right, 80));
        window.MouseDown(At(canvas, window, right, 80), MouseButton.Left);
        window.MouseMove(At(canvas, window, right - 5, 85));
        window.MouseMove(At(canvas, window, right - 10, 90));
        window.MouseUp(At(canvas, window, right - 10, 90), MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        var box = LayerGeometry.CardBounds(design.Session.Template, path.Id);
        Assert.Equal(50, box.X, 0);
        Assert.Equal(right - 10, box.Right, 0);

        vm.UndoCommand.Execute(null);
        Assert.Equal(40, LayerGeometry.CardBounds(design.Session.Template, path.Id).X, 0);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_Symmetry_buttons_turn_a_shape_symmetrical_each_way_and_back()
    {
        var (window, vm, design, _) = await OpenAsync();
        Rectangle(design); // beside the middle of the card
        design.UseToolCommand.Execute(DesignTool.Select);
        Dispatcher.UIThread.RunJobs();
        Assert.True(Named<StackPanel>(window, "SymmetrySection").IsVisible);
        Assert.False(Named<StackPanel>(window, "PenSymmetryRow").IsVisible);

        Press(window, "SymmetryLeftRightButton");
        Assert.True(design.IsLeftRight);
        Assert.Equal(2, Path(design).Outline.Figures.Count);
        Assert.Equal(Strings.Edit_EditSymmetry, vm.Project!.Document.UndoLabel is { } label ? Strings.ResourceManager.GetString("Edit_" + label, Wording.Culture) : null);

        Assert.True(design.CanCentreOnShape);
        Press(window, "SymmetryOnShapeButton");
        Assert.Single(Path(design).Outline.Figures);
        Assert.False(design.CanCentreOnShape);
        Press(window, "SymmetryOnCardButton");
        Assert.Equal("31.5 mm", design.AxisX);

        design.AxisX = "35";
        design.CommitAxes();
        Assert.Equal("35 mm", design.AxisX);

        Press(window, "SymmetryTopBottomButton");
        Assert.True(design.IsLeftRight && design.IsTopBottom && design.HasAxisY);
        Press(window, "SymmetryLeftRightButton");
        Press(window, "SymmetryTopBottomButton");
        Assert.Null(Path(design).Mirror);
        Assert.False(design.IsSymmetrical);
        await CloseAsync(window);

        static PathLayer Path(DesignViewModel design) => Assert.IsType<PathLayer>(Assert.Single(design.Session!.Template.Layers));
    }

    [AvaloniaFact]
    public async Task Keys_and_buttons_flip_in_place_and_copy_to_the_other_side()
    {
        var (window, vm, design, canvas) = await OpenAsync();
        Key(window, PhysicalKey.P);
        ClickAt(window, canvas, 20, 20);
        ClickAt(window, canvas, 60, 30);
        ClickAt(window, canvas, 20, 60);
        ClickAt(window, canvas, 20, 20);
        Key(window, PhysicalKey.V);
        var path = Assert.Single(design.Session!.Template.Layers).Id;
        design.SelectLayers([path]);
        Assert.Equal(20, Points()[0].X, 1);

        Key(window, PhysicalKey.H, RawInputModifiers.Shift);
        Assert.Equal(60, Points()[0].X, 1);
        Press(window, "FlipAcrossButton");
        Assert.Equal(20, Points()[0].X, 1);

        Key(window, PhysicalKey.H, RawInputModifiers.Shift | RawInputModifiers.Alt);
        Assert.Equal(2, design.Session.Template.Layers.Count);
        Assert.Equal((2 * Middle) - 20, Points()[0].X, 1);
        Assert.NotEqual(path, design.Session.Selection.Single());
        vm.UndoCommand.Execute(null);
        Assert.Single(design.Session.Template.Layers);
        await CloseAsync(window);

        List<PointD> Points()
        {
            var id = design.Session!.Selection.Single();
            var toCard = LayerGeometry.ToCard(design.Session.Template, id);
            return [.. PathEdits.AnchorsOf(design.Session.Template.FindLayer(id))![0].Anchors.Select(a => toCard.Apply(a.At))];
        }
    }

    private static T Named<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Press(Window window, string button)
    {
        var it = Named<Button>(window, button);
        Assert.True(it.IsEffectivelyEnabled && it.IsEffectivelyVisible, button);
        it.Command!.Execute(it.CommandParameter);
        Dispatcher.UIThread.RunJobs();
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
