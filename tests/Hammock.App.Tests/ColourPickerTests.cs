using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Controls;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>The colour picker (ADR 0027): Adobe's layout, swatches inside, hex and CMYK, and colour by field.</summary>
public sealed class ColourPickerTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task A_colour_chosen_on_the_square_fills_the_shape_as_one_undo_step()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        var before = vm.Project!.Document.UndoCount;
        dialogs.Colour = picker =>
        {
            picker.Hue = 120;
            picker.Saturation = 1;
            picker.Brightness = 1;
            Assert.Equal("00FF00", picker.Hex);
            Assert.Equal("100", picker.Cyan);
            return true;
        };

        await design.Appearance.PickFillCommand.ExecuteAsync(null);

        Assert.Equal(new SolidPaint(new RgbColour(0, 255, 0)), Shape(design).Fill);
        Assert.Equal(before + 1, vm.Project.Document.UndoCount);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Typed_inks_make_a_cmyk_colour_and_a_typed_hex_an_rgb_one()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        dialogs.Colour = picker =>
        {
            (picker.Cyan, picker.Magenta, picker.Yellow, picker.Black) = ("0", "20", "80", "10");
            picker.CommitCmyk();
            Assert.Equal("E6B82E", picker.Hex);
            return true;
        };
        await design.Appearance.PickFillCommand.ExecuteAsync(null);
        Assert.Equal(new SolidPaint(new CmykColour(0, 20, 80, 10)), Shape(design).Fill);

        dialogs.Colour = picker =>
        {
            Assert.Equal("10", picker.Black);
            picker.Hex = "#c0392b";
            picker.CommitHex();
            Assert.Equal("192", picker.Red);
            return true;
        };
        await design.Appearance.PickFillCommand.ExecuteAsync(null);
        Assert.Equal(new SolidPaint(RgbColour.FromHex("#C0392B")), Shape(design).Fill);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_swatch_chosen_in_the_picker_is_followed_and_the_old_colour_can_be_taken_back()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        var gold = Swatch.Create("Gold", new CmykColour(0, 20, 80, 10));
        vm.Project!.Document.Edit("Swatch", t => t.AddSwatch(gold));
        var start = Shape(design).Fill;
        dialogs.Colour = picker =>
        {
            picker.ChooseSwatchCommand.Execute(picker.Swatches.Single());
            Assert.True(picker.Swatches.Single().IsChosen);
            Assert.NotNull(picker.SwatchNote);
            picker.RevertCommand.Execute(null);
            Assert.False(picker.Swatches.Single().IsChosen);
            picker.ChooseSwatchCommand.Execute(picker.Swatches.Single());
            return true;
        };

        await design.Appearance.PickFillCommand.ExecuteAsync(null);

        Assert.NotEqual(start, Shape(design).Fill);
        Assert.Equal(new SolidPaint(new SwatchColour(gold.Id)), Shape(design).Fill);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Add_to_swatches_keeps_the_colour_as_a_named_swatch_and_uses_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        dialogs.Prompts.Enqueue("Fire");
        dialogs.Colour = picker =>
        {
            picker.Hex = "E04A2F";
            picker.CommitHex();
            picker.AddSwatchCommand.ExecuteAsync(null).GetAwaiter().GetResult();
            return true;
        };

        await design.Appearance.PickFillCommand.ExecuteAsync(null);

        var fire = Assert.Single(vm.Project!.Document.Current.Swatches);
        Assert.Equal("Fire", fire.Name);
        Assert.Equal(RgbColour.FromHex("#E04A2F"), fire.Colour);
        Assert.Equal(new SolidPaint(new SwatchColour(fire.Id)), Shape(design).Fill);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Changing_a_swatchs_colour_uses_the_picker_without_swatches()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        vm.Project!.Document.Edit("Swatch", t => t.AddSwatch(Swatch.Create("Gold", new CmykColour(0, 20, 80, 10))));
        Dispatcher.UIThread.RunJobs();
        dialogs.Colour = picker =>
        {
            Assert.False(picker.OfferSwatches);
            Assert.False(picker.OffersFields);
            Assert.Equal("80", picker.Yellow);
            picker.Yellow = "60";
            picker.CommitCmyk();
            return true;
        };

        await design.Swatches.Swatches.Single().EditColourCommand.ExecuteAsync(null);

        Assert.Equal(new CmykColour(0, 20, 60, 10), vm.Project.Document.Current.Swatches.Single().Colour);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Cancelling_the_picker_changes_nothing()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithRectangleAsync(vm, dialogs);
        var before = vm.Project!.Document.Current;
        dialogs.Colour = picker =>
        {
            picker.Hex = "00FF00";
            picker.CommitHex();
            return false;
        };

        await design.Appearance.PickFillCommand.ExecuteAsync(null);

        Assert.Same(before, vm.Project.Document.Current);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Dragging_on_the_square_and_the_strip_of_the_window_chooses_the_colour()
    {
        var (main, vm, dialogs) = await OpenAsync();
        await WithRectangleAsync(vm, dialogs);
        var picker = new ColourPickerViewModel(vm.Project!, dialogs, RgbColour.Black);
        var window = new ColourPickerWindow { DataContext = picker };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();

        var strip = window.GetVisualDescendants().OfType<HueStrip>().Single();
        var top = strip.TranslatePoint(new Point(strip.Bounds.Width / 2, strip.Bounds.Height * 2 / 3), window)!.Value;
        window.MouseDown(top, MouseButton.Left);
        window.MouseUp(top, MouseButton.Left);
        Assert.Equal(120, picker.Hue, 0);

        var field = window.GetVisualDescendants().OfType<ColourField>().Single();
        var corner = field.TranslatePoint(new Point(field.Bounds.Width - 1, 1), window)!.Value;
        window.MouseDown(corner, MouseButton.Left);
        window.MouseUp(corner, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();

        var green = Assert.IsType<RgbColour>(picker.Colour);
        Assert.True(green.R < 4 && green.G > 250 && green.B < 4, green.Hex);
        Assert.Equal("120", picker.HueText);
        window.Close();
        await CloseAsync(main);
    }

    private static ShapeLayer Shape(DesignViewModel design) => (ShapeLayer)design.Session!.Template.Layers.Single();

    private static async Task<DesignViewModel> WithRectangleAsync(MainWindowViewModel vm, FakeDialogs dialogs)
    {
        dialogs.Prompts.Enqueue("Frame");
        var design = vm.Project!.Design;
        await design.NewTemplateCommand.ExecuteAsync(null);
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        var session = design.Session!;
        session.Press(new PointD(10, 10), default, 1);
        session.DragTo(new PointD(60, 80), default, 1);
        session.Release();
        Dispatcher.UIThread.RunJobs();
        return design;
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
