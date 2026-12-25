using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>Outlines around text, blend modes and pixel art in the Design tab (ADR 0051).</summary>
public sealed class OutlinesAndBlendingTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Text_gets_an_outline_that_stands_out_from_its_words_and_undo_takes_it_away()
    {
        var (window, vm, _) = await OpenAsync();
        var design = vm.Project!.Design;
        var text = Text(design);

        Assert.True(design.Appearance.CanOutline);
        Assert.False(design.Appearance.HasShapes); // no fill, dashes or line ends for words
        design.Appearance.HasOutline = true;

        var stroke = Assert.IsType<Stroke>(Layer<TextLayer>(design, text).Stroke);
        Assert.Equal(new SolidPaint(new CmykColour(0, 0, 0, 0)), stroke.Paint); // white around black words
        Assert.Equal(LineJoin.Round, stroke.Join);
        Assert.Equal("1 pt", design.Appearance.OutlineWidth);

        design.Appearance.OutlineWidth = "2 pt";
        design.Appearance.CommitOutline();
        Assert.Equal(2, Layer<TextLayer>(design, text).Stroke!.Width.Points, 6);

        vm.Project.Document.Undo();
        vm.Project.Document.Undo();
        Dispatcher.UIThread.RunJobs();
        Assert.Null(Layer<TextLayer>(design, text).Stroke);
        Assert.False(design.Appearance.HasOutline);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_outline_is_drawn_behind_the_letters_so_they_keep_their_full_weight()
    {
        var (window, vm, _) = await OpenAsync();
        var design = vm.Project!.Design;
        var text = Text(design);
        var before = Dark(design, vm.Project);

        design.Appearance.HasOutline = true;
        design.Appearance.ApplyOutline(new RgbColour(255, 0, 0));
        Dispatcher.UIThread.RunJobs();

        // As many black pixels as without it, and red around them.
        Assert.InRange(Dark(design, vm.Project), before * 0.97, before * 1.03);
        Assert.True(Count(design, vm.Project, c => c is { Red: > 200, Green: < 60, Blue: < 60 }) > before / 2);
        Assert.Equal(new SolidPaint(new RgbColour(255, 0, 0)), Layer<TextLayer>(design, text).Stroke!.Paint);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Creating_outlines_from_outlined_text_keeps_the_line_as_a_path_beneath_the_letters()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = vm.Project!.Design;
        var text = Text(design);
        dialogs.FontFiles.Enqueue([Path.Combine(Repo.Root, "src", "Hammock.App", "Assets", "Fonts", "ChakraPetch-Bold.ttf")]);
        await design.Text.AddFontCommand.ExecuteAsync(null);
        design.Session!.SetTextStyle("Font", s => s with { FontFamily = "Chakra Petch", Weight = 700 });
        design.Appearance.HasOutline = true;
        Dispatcher.UIThread.RunJobs();

        design.CreateOutlinesCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();

        var group = Layer<GroupLayer>(design, text);
        var paths = group.Layers.Cast<PathLayer>().ToList();
        Assert.Equal(2, paths.Count);
        Assert.Null(paths[0].Fill);
        Assert.Equal(2, paths[0].Stroke!.Width.Points, 6); // twice the outline's width: half of it hides behind the letters
        Assert.Null(paths[1].Stroke);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_blend_list_changes_how_the_layer_mixes_as_one_undo_step()
    {
        var (window, vm, _) = await OpenAsync();
        var design = vm.Project!.Design;
        var box = Rectangle(design);
        var list = window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "BlendBox");
        Assert.Equal(Enum.GetValues<LayerBlend>().Length, design.Blends.Count);
        Assert.Equal((int)LayerBlend.Normal, list.SelectedIndex);

        list.SelectedIndex = (int)LayerBlend.Multiply;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(LayerBlend.Multiply, Layer<RectangleLayer>(design, box).Blend);
        Assert.False(window.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ScalingBox").IsVisible); // not a picture
        vm.Project.Document.Undo();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(LayerBlend.Normal, Layer<RectangleLayer>(design, box).Blend);
        Assert.Equal((int)LayerBlend.Normal, list.SelectedIndex);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Choosing_another_layer_shows_its_blend_mode_and_changes_neither()
    {
        var (window, vm, _) = await OpenAsync();
        var design = vm.Project!.Design;
        var text = Text(design);
        var box = Rectangle(design);
        design.Blend = (int)LayerBlend.Screen;
        var version = vm.Project.Document.Current;

        design.Session!.Select([text]);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal((int)LayerBlend.Normal, design.Blend);
        design.Session.Select([]);
        Dispatcher.UIThread.RunJobs();
        design.Session.Select([box]);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((int)LayerBlend.Screen, design.Blend);
        Assert.Same(version, vm.Project.Document.Current);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Pixel_art_is_a_choice_for_pictures_and_drops_their_low_resolution_warning()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var design = project.Design;
        dialogs.GraphicFiles.Enqueue([WritePng("Tiny.png", 32, 32)]);
        await design.PlaceCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        var picture = design.Session!.Selection.Single();
        Assert.True(design.IsPicture);
        project.Session.Templates.Apply("SetFill", design.Session.TemplateId, t => t.UpdateLayer(picture, l => ((ImageLayer)l) with { Width = Length.Millimetre(20), Height = Length.Millimetre(20) }));
        Dispatcher.UIThread.RunJobs();

        Assert.Contains(PreflightKind.PictureLowResolution, await KindsAsync(project, dialogs));
        design.Scaling = (int)PictureScaling.Pixels;

        Assert.Equal(PictureScaling.Pixels, Layer<ImageLayer>(design, picture).Scaling);
        Assert.DoesNotContain(PreflightKind.PictureLowResolution, await KindsAsync(project, dialogs));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Preflight_warns_about_an_outline_too_thin_to_print()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var design = project.Design;
        Text(design);
        design.Appearance.HasOutline = true;
        Assert.DoesNotContain(PreflightKind.OutlineTooThin, await KindsAsync(project, dialogs));

        design.Appearance.OutlineWidth = "0.1 pt";
        design.Appearance.CommitOutline();

        Assert.Contains(PreflightKind.OutlineTooThin, await KindsAsync(project, dialogs));
        await CloseAsync(window);
    }

    private static async Task<List<PreflightKind>> KindsAsync(ProjectViewModel project, FakeDialogs dialogs)
    {
        var kinds = new List<PreflightKind>();
        dialogs.PrintSetup = async setup =>
        {
            await setup.Checking;
            kinds.AddRange(setup.Checks.Select(c => c.Item.Kind));
        };
        await project.ShowPrintSetupCommand.ExecuteAsync(null);
        return kinds;
    }

    private static T Layer<T>(DesignViewModel design, LayerId id)
        where T : Layer => Assert.IsType<T>(design.Session!.Template.FindLayer(id));

    private static double Dark(DesignViewModel design, ProjectViewModel project) => Count(design, project, c => c is { Red: < 60, Green: < 60, Blue: < 60 });

    private static double Count(DesignViewModel design, ProjectViewModel project, Func<SKColor, bool> wanted)
    {
        using var image = SkiaRenderer.Render(design.Drawing!, 200, withBleed: false, project.Prepare(design.Drawing!));
        using var pixels = SKBitmap.FromImage(image);
        return pixels.Pixels.Count(wanted);
    }

    // A frame of its own in the empty lower half of the card, with black words.
    private static LayerId Text(DesignViewModel design)
    {
        var id = Draw(design, DesignTool.Text, new PointD(20, 150), new PointD(160, 200));
        design.Session!.SetTextContent([new LiteralText("Words")]);
        design.Session.SetTextStyle("SetFill", s => s with { Size = Length.Point(30), Colour = new CmykColour(0, 0, 0, 100) });
        Dispatcher.UIThread.RunJobs();
        return id;
    }

    private static LayerId Rectangle(DesignViewModel design) => Draw(design, DesignTool.Rectangle, new PointD(20, 100), new PointD(80, 140));

    private static LayerId Draw(DesignViewModel design, DesignTool tool, PointD from, PointD to)
    {
        design.UseToolCommand.Execute(tool);
        design.Session!.Press(from, default, 1);
        design.Session.DragTo(to, default, 1);
        design.Session.Release();
        Dispatcher.UIThread.RunJobs();
        return design.Session.Selection.Single();
    }

    private string WritePng(string name, int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Teal);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        var path = _temp.Sub(name);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private async Task<(MainWindow Window, MainWindowViewModel Model, FakeDialogs Dialogs)> OpenAsync()
    {
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs, new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(ProjectOnDisk.Sample(_temp, cards: 2));
        vm.Mode = 1;
        dialogs.Prompts.Enqueue("Frame");
        await vm.Project!.Design.NewTemplateCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
