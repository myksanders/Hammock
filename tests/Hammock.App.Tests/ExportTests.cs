using System.Buffers.Binary;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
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
            Assert.Equal(Strings.Export_BadDpi, export.Problem);

            export.Dpi = "300";
            export.Pattern = "{Artwork}";
            await export.ExportCommand.ExecuteAsync(null);
            Assert.Equal(Wording.Format(Strings.Text_UnknownField, "Artwork"), export.Problem);
        };

        await vm.Project!.ShowExportCommand.ExecuteAsync(null);

        Assert.False(Directory.Exists(Out) && Directory.GetFiles(Out).Length > 0);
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
