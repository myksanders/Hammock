using System.Buffers.Binary;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>Step 9: exporting a set as PNG files.</summary>
public sealed class ExportTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Out => _temp.Sub("Export");

    [AvaloniaFact]
    public async Task Every_card_is_written_at_the_chosen_resolution_and_named_from_its_fields()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, DesignTool.Text);
        dialogs.Folders.Enqueue(Out);
        string? size = null;
        string? result = null;
        dialogs.Export = async export =>
        {
            Assert.Equal("{Name}", export.Pattern);
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "100";
            export.WithBleed = false;
            export.Pattern = "{Name} – front";
            size = export.SizeText;
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Null(export.Problem);
            result = export.Result;
        };

        await vm.Project!.ShowExportCommand.ExecuteAsync(null);

        Assert.Equal(["Card 0 – front.png", "Card 1 – front.png", "Card 2 – front.png"], Directory.GetFiles(Out).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        var template = vm.Project.Document.Current.Templates.Values.Single();
        var (width, height) = (Pixels(template.Size.Width.Inches * 100), Pixels(template.Size.Height.Inches * 100));
        var file = Path.Combine(Out, "Card 0 – front.png");
        using (var bitmap = SKBitmap.Decode(file))
        {
            Assert.Equal((width, height), (bitmap.Width, bitmap.Height));
        }

        Assert.Equal(Wording.Format(Strings.Export_Size, Wording.Format(Strings.Export_PixelSize, width, height)), size);
        Assert.Equal(100, PixelsPerInch(File.ReadAllBytes(file)), 1);
        Assert.StartsWith(Wording.Format(Strings.Export_Done, Wording.Cards(3), Out), result, StringComparison.Ordinal); // a later line may name a missing font
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Card_backs_are_written_beside_the_fronts_when_asked_for()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, DesignTool.Text);
        var front = vm.Project!.Document.Current.Templates.Values.Single();
        vm.Project.Session.Templates.NewBack(front.Id, "Back");
        dialogs.Folders.Enqueue(Out);
        string? result = null;
        dialogs.Export = async export =>
        {
            Assert.True(export.HasBacks);
            Assert.False(export.WithBacks);
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "50";
            export.WithBacks = true;
            await export.ExportCommand.ExecuteAsync(null);
            result = export.Result;
        };

        await vm.Project.ShowExportCommand.ExecuteAsync(null);

        Assert.Equal(["Card 0 back.png", "Card 0.png", "Card 1 back.png", "Card 1.png", "Card 2 back.png", "Card 2.png"],
            Directory.GetFiles(Out).Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.StartsWith(Wording.Format(Strings.Export_Done, Wording.Cards(3), Out), result, StringComparison.Ordinal);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Foil_shows_in_the_pictures_only_when_asked_for_and_a_print_setup_says_it_isnt_printed()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, DesignTool.Rectangle);
        var project = vm.Project!;
        var offered = new List<bool>();
        dialogs.PrintSetup = setup =>
        {
            offered.Add(setup.HasFinishes);
            return Task.CompletedTask;
        };
        dialogs.Export = export =>
        {
            offered.Add(export.HasFinishes);
            return Task.CompletedTask;
        };
        await project.ShowExportCommand.ExecuteAsync(null);
        await project.ShowPrintSetupCommand.ExecuteAsync(null);
        Assert.Equal([false, false], offered);

        project.Design.Session!.SetFinish(LayerFinish.Foil, true);
        await project.ShowPrintSetupCommand.ExecuteAsync(null);
        Assert.True(offered[^1]);

        var files = new List<byte[]>();
        foreach (var shows in (bool[])[false, true])
        {
            dialogs.Folders.Enqueue(Out);
            dialogs.Export = async export =>
            {
                Assert.True(export.HasFinishes);
                Assert.False(export.ShowsFinishes); // for printing, unless one asks
                await export.ChooseFolderCommand.ExecuteAsync(null);
                export.Dpi = "50";
                export.ShowsFinishes = shows;
                await export.ExportCommand.ExecuteAsync(null);
                Assert.Null(export.Problem);
            };
            await project.ShowExportCommand.ExecuteAsync(null);
            files.Add(File.ReadAllBytes(Path.Combine(Out, "Card 0.png")));
        }

        Assert.NotEqual(files[0], files[1]);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Bleed_makes_the_picture_bigger_by_the_bleed_on_every_side()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, DesignTool.Text);
        dialogs.Folders.Enqueue(Out);
        dialogs.Export = async export =>
        {
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "150";
            await export.ExportCommand.ExecuteAsync(null);
        };

        await vm.Project!.ShowExportCommand.ExecuteAsync(null);

        var template = vm.Project.Document.Current.Templates.Values.Single();
        var bleed = template.Bleed.Inches * 2;
        using var bitmap = SKBitmap.Decode(Path.Combine(Out, "Card 1.png"));
        Assert.Equal(Pixels((template.Size.Width.Inches + bleed) * 150), bitmap.Width);
        Assert.Equal(Pixels((template.Size.Height.Inches + bleed) * 150), bitmap.Height);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Cards_whose_art_is_missing_are_written_with_a_placeholder_and_named()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, DesignTool.ArtFrame);
        var art = _temp.Sub("Card art");
        Directory.CreateDirectory(art);
        using (var picture = new SKBitmap(200, 150))
        {
            picture.Erase(new SKColor(0x30, 0x60, 0xC0));
            using var data = picture.Encode(SKEncodedImageFormat.Png, 100);
            File.WriteAllBytes(Path.Combine(art, "Card 1.png"), data.ToArray());
        }

        vm.Project!.Session.Art.SetFolder(art);
        vm.Project.Session.Art.SetPattern(Model.Conversion.TextContent.Parse("{Name}.png", vm.Project.Document.Current.Schema).Parts);
        Dispatcher.UIThread.RunJobs();
        dialogs.Folders.Enqueue(Out);
        string? result = null;
        dialogs.Export = async export =>
        {
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "72";
            await export.ExportCommand.ExecuteAsync(null);
            result = export.Result;
        };

        await vm.Project.ShowExportCommand.ExecuteAsync(null);

        Assert.Equal(3, Directory.GetFiles(Out).Length);
        Assert.Contains(Wording.Format(Strings.Export_MissingPictures, Wording.List(["Card 0", "Card 2"])), result, StringComparison.Ordinal);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_set_without_a_template_writes_nothing_and_says_why()
    {
        var (window, vm, dialogs) = await OpenAsync();
        dialogs.Folders.Enqueue(Out);
        string? result = null;
        dialogs.Export = async export =>
        {
            await export.ChooseFolderCommand.ExecuteAsync(null);
            await export.ExportCommand.ExecuteAsync(null);
            result = export.Result;
        };

        await vm.Project!.ShowExportCommand.ExecuteAsync(null);

        Assert.Empty(Directory.GetFiles(Out));
        Assert.Contains(Wording.Format(Strings.Export_NoTemplate, Wording.Cards(3)), result, StringComparison.Ordinal);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_resolution_out_of_range_or_a_pattern_naming_an_unknown_field_is_refused()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, DesignTool.Text);
        dialogs.Folders.Enqueue(Out);
        dialogs.Export = async export =>
        {
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "5000";
            Assert.Equal("", export.SizeText);
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Equal(Wording.Format(Strings.Export_BadDpi, 2400), export.Problem);

            export.Dpi = "300";
            export.Pattern = "{Artwork}";
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Equal(Wording.Format(Strings.Text_UnknownField, "Artwork"), export.Problem);
        };

        await vm.Project!.ShowExportCommand.ExecuteAsync(null);

        Assert.False(Directory.Exists(Out) && Directory.GetFiles(Out).Length > 0);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Cards_for_3D_are_an_object_each_and_a_folder_with_the_same_maps_for_every_card()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, DesignTool.Rectangle);
        var project = vm.Project!;
        project.Design.Session!.SetFinish(LayerFinish.Foil, true);
        project.Session.Templates.NewBack(project.Document.Current.Templates.Values.Single().Id, "Back");
        project.Grid.Select([]);
        dialogs.Folders.Enqueue(Out);
        dialogs.Export3D = async export =>
        {
            Assert.False(export.HasSelection);
            Assert.True(export.WholeSet && export.HasBacks && export.WithBacks && export.Objects && export.Maps);
            Assert.Equal("600", export.Dpi);
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "60";
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Null(export.Problem);
            Assert.StartsWith(Wording.Format(Strings.Export_Done, Wording.Cards(3), Out), export.Result, StringComparison.Ordinal);
        };

        await project.ShowExport3DCommand.ExecuteAsync(null);

        Assert.Equal(["Card 0.glb", "Card 1.glb", "Card 2.glb"], Names(Directory.GetFiles(Out)));
        Assert.Equal(["Card 0", "Card 1", "Card 2"], Names(Directory.GetDirectories(Out)));
        string[] maps = ["BaseColor", "Clearcoat", "Height", "Metallic", "NormalGL", "Opacity", "Roughness"];
        var template = project.Document.Current.Templates.Values.First(t => t.Name == "Frame");
        foreach (var card in (string[])["Card 0", "Card 1", "Card 2"])
        {
            var files = Directory.GetFiles(Path.Combine(Out, card));
            Assert.Equal([.. maps.Select(m => $"{card}_Back_{m}.png"), .. maps.Select(m => $"{card}_Front_{m}.png")], Names(files));
            Assert.All(files, file =>
            {
                using var picture = SKBitmap.Decode(file);
                Assert.Equal((Pixels(template.Size.Width.Inches * 60), Pixels(template.Size.Height.Inches * 60)), (picture.Width, picture.Height));
                Assert.Equal(60, PixelsPerInch(File.ReadAllBytes(file)), 1);
            });
        }

        using (var metal = SKBitmap.Decode(Path.Combine(Out, "Card 1", "Card 1_Front_Metallic.png")))
        {
            Assert.Contains(metal.Pixels, p => p.Red == 255);
        }

        using (var metal = SKBitmap.Decode(Path.Combine(Out, "Card 1", "Card 1_Back_Metallic.png")))
        {
            Assert.All(metal.Pixels, p => Assert.Equal(0, p.Red));
        }

        await CloseAsync(window);

        static IEnumerable<string?> Names(string[] paths) => paths.Select(Path.GetFileName).Order(StringComparer.Ordinal);
    }

    [AvaloniaTheory]
    [InlineData(100)]
    [InlineData(50)]
    public async Task Words_can_be_foil_and_raised(int opacity)
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, DesignTool.Text);
        var project = vm.Project!;
        project.Design.Session!.SetFinish(LayerFinish.Foil, true);
        project.Design.Session.SetFinish(LayerFinish.Raised, true);
        project.Design.Opacity = $"{opacity}";
        project.Design.CommitProperties();
        project.Grid.Select([project.Grid.Rows[1].Id]);
        dialogs.Folders.Enqueue(Out);
        dialogs.Export3D = async export =>
        {
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "150";
            export.Objects = false;
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Null(export.Problem);
        };

        await project.ShowExport3DCommand.ExecuteAsync(null);

        // Half see-through words bring half as much. Raised is half the height to begin with, and strokes as thin as these don't reach it: their shoulders meet.
        // Drawn finely enough they reach 0.13 of the full height, and a little more at so few pixels a stroke.
        var full = 255 * opacity / 100.0;
        Assert.Equal(full, Most("Metallic"), 2.0);
        Assert.InRange(Most("Height"), full * 0.1, full * 0.51);
        await CloseAsync(window);

        int Most(string map)
        {
            using var picture = SKBitmap.Decode(Path.Combine(Out, "Card 1", $"Card 1_Front_{map}.png"));
            return picture.Pixels.Max(p => p.Red);
        }
    }

    [AvaloniaFact]
    public async Task Only_the_selected_cards_go_to_3D_with_normals_for_the_program_chosen_and_the_corners_are_remembered()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithTemplateAsync(vm, dialogs, DesignTool.Text);
        var project = vm.Project!;
        project.Session.Templates.SetFinishes(ProjectFinishes.Default with { Foil = FoilKind.Holographic });
        project.Grid.Select([project.Grid.Rows[1].Id]);
        dialogs.Folders.Enqueue(Out);
        dialogs.Export3D = async export =>
        {
            Assert.True(export.HasSelection && export.OnlySelected);
            Assert.Equal(Strings.Export3D_SelectedOne, export.SelectedText);
            Assert.Equal(Wording.Format(Strings.Export3D_All, project.SelectedSet!.Name, 3), export.AllText);
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "1201";
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Equal(Wording.Format(Strings.Export_BadDpi, 1200), export.Problem);
            export.Dpi = "40";
            export.Normals = (int)Rendering.NormalStyle.DirectX;
            export.Objects = false;

            export.Corners = "round";
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Equal(Wording.Format(Strings.Export3D_BadCorners, "20 mm"), export.Problem);
            export.Corners = "0";
            export.Thickness = "0";
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Equal(Wording.Format(Strings.Export3D_BadThickness, "5 mm"), export.Problem);
            Assert.False(Directory.Exists(Out));

            export.Corners = "2.5";
            export.Thickness = "0.4 mm";
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Null(export.Problem);

            export.Maps = false;
            Assert.False(export.ExportCommand.CanExecute(null)); // nothing to write
        };

        await project.ShowExport3DCommand.ExecuteAsync(null);

        Assert.Empty(Directory.GetFiles(Out));
        var files = Directory.GetFiles(Path.Combine(Out, "Card 1")).Select(Path.GetFileName).ToList();
        Assert.Equal([Path.Combine(Out, "Card 1")], Directory.GetDirectories(Out));
        Assert.Contains("Card 1_Front_NormalDX.png", files);
        Assert.Contains("Card 1_Front_FoilPattern.png", files);
        var stock = project.Document.Current.Finishes;
        Assert.Equal((Length.Millimetre(2.5m), Length.Millimetre(0.4m), FoilKind.Holographic), (stock.Corners, stock.Thickness, stock.Foil));

        project.Document.Undo();
        Assert.Equal(ProjectFinishes.Default.Corners, project.Document.Current.Finishes.Corners);
        await CloseAsync(window);
    }

    private static int Pixels(double exact) => (int)Math.Ceiling(exact - 1e-9);

    // The resolution a PNG's pHYs chunk records, in pixels per inch.
    private static double PixelsPerInch(byte[] png)
    {
        for (var at = 8; at + 8 <= png.Length;)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at));
            if (png.AsSpan(at + 4, 4).SequenceEqual("pHYs"u8))
            {
                Assert.Equal(1, png[at + 8 + 8]); // metres
                return BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at + 8)) * 0.0254;
            }

            at += 12 + length;
        }

        Assert.Fail("No pHYs chunk.");
        return 0;
    }

    private static async Task WithTemplateAsync(MainWindowViewModel vm, FakeDialogs dialogs, DesignTool tool)
    {
        dialogs.Prompts.Enqueue("Frame");
        var design = vm.Project!.Design;
        await design.NewTemplateCommand.ExecuteAsync(null);
        design.UseToolCommand.Execute(tool);
        var session = design.Session!;
        session.Press(new PointD(10, 10), default, 1);
        session.DragTo(new PointD(150, 100), default, 1);
        session.Release();
        if (tool == DesignTool.Text)
        {
            design.Text.Words = "{Name}";
            design.Text.CommitWords();
        }

        Dispatcher.UIThread.RunJobs();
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
