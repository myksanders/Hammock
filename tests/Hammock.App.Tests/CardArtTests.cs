using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Persistence;
using Hammock.Services.Art;
using Hammock.Services.Design;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>Card art linked from a folder outside the project (decision E), as the lead uses it.</summary>
public sealed class CardArtTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private string ArtFolder => _temp.Sub("Card art");

    [AvaloniaFact]
    public async Task Art_found_by_name_in_the_art_folder_is_drawn_in_the_frame_and_kept_shrunk_for_the_screen()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithArtFrameAsync(vm, dialogs);
        WriteArt("Card 0.png", 1200, 900, ppi: 600);
        await LinkByNameAsync(vm, "{Name}.png");
        var card = design.PreviewCard!.Id;

        await Until(() => design.Sources.Art(card) is not null);

        Assert.Empty(design.Sources.MissingArt);
        Assert.NotEmpty(Directory.GetFiles(Path.Combine(vm.Project!.Session.Path, ProjectFormat.WorkFolder, ProjectFormat.ArtCacheFolder), "*.png"));
        await Until(() => design.Art.Resolution.Length > 0);
        Assert.Equal(Wording.Format(Strings.Art_FoundByName, "Card 0.png"), design.Art.Status);
        Assert.False(design.Art.IsMissing);
        Assert.False(design.Art.IsLowResolution); // 1200 px filling 40 mm is 762 ppi
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Art_that_cannot_be_found_is_marked_and_low_resolution_is_flagged()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithArtFrameAsync(vm, dialogs);
        await LinkByNameAsync(vm, "{Name}");

        await Until(() => design.Sources.MissingArt.Count == 1);
        Assert.True(design.Art.IsMissing);
        Assert.Equal(Wording.Format(Strings.Art_Missing, "Card 0"), design.Art.Status);

        WriteArt("Card 0.jpg", 200, 150, ppi: 300); // appears in the folder: found without asking
        await Until(() => design.Sources.Art(design.PreviewCard!.Id) is not null);
        await Until(() => design.Art.Resolution.Length > 0);
        Assert.True(design.Art.IsLowResolution); // 200 px filling 40 mm is 127 ppi
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Scaling_a_cards_art_places_it_by_hand_for_that_card_and_fit_to_frame_undoes_it()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithArtFrameAsync(vm, dialogs);
        WriteArt("Card 0.png", 1200, 900, ppi: 600);
        await LinkByNameAsync(vm, "{Name}.png");
        await Until(() => design.Session!.Art is not null);
        var card = design.PreviewCard!.Id;

        design.Art.Scale = "120";
        design.Art.CommitScale();

        var crop = vm.Project!.Document.Current.Cards[card].Art!.Crop!;
        Assert.Equal(1.2, crop.Scale, 6);
        Assert.True(design.Art.IsPlacedByHand);
        Assert.All(vm.Project.Document.Current.Cards.Values.Where(c => c.Id != card), c => Assert.Null(c.Art));

        design.Art.ResetPlacementCommand.Execute(null);
        Assert.Null(vm.Project.Document.Current.Cards[card].Art);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_frame_fit_is_set_for_every_card()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var design = await WithArtFrameAsync(vm, dialogs);

        design.Art.Fit = (int)ImageFit.Fit;

        Assert.Equal(ImageFit.Fit, Assert.IsType<ArtFrameLayer>(Assert.Single(design.Session!.Template.Layers)).Fit);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_card_art_window_lists_every_cards_art_and_links_one_by_hand()
    {
        var (window, vm, dialogs) = await OpenAsync();
        await WithArtFrameAsync(vm, dialogs);
        WriteArt("Card 0.png", 1200, 1200);
        WriteArt("Card 1.png", 1200, 1200);
        var promo = WriteArt(Path.Combine("promos", "Shiny.png"), 1200, 1200);
        dialogs.Folders.Enqueue(ArtFolder);
        dialogs.ArtLinks = async links =>
        {
            await links.ChooseFolderCommand.ExecuteAsync(null);
            links.Pattern = "{Name}.png";
            links.CommitPattern();
            await Until(() => links.Rows.Count == 3 && !links.IsLoading && links.Rows.Count(r => r.Status == ArtStatus.Found) == 2);
            Assert.Equal(Wording.Format(Strings.Art_Summary, 2, 0, 1, 0), links.Summary);

            links.OnlyProblems = true;
            var missing = Assert.Single(links.Rows);
            Assert.Equal(("Card 2", "Card 2.png", ArtStatus.Missing), (missing.Label, missing.File, missing.Status));

            links.Selected = missing;
            dialogs.Files.Enqueue(promo);
            await links.LinkByHandCommand.ExecuteAsync(null);
            await Until(() => links.Summary == Wording.Format(Strings.Art_Summary, 3, 0, 0, 0));
        };

        await vm.Project!.ShowArtLinksCommand.ExecuteAsync(null);

        var linked = vm.Project.Document.Current.Cards.Values.Single(c => c.Art is not null);
        Assert.Equal(new ArtFile("promos/Shiny.png", InArtFolder: true), linked.Art!.File);
        Assert.Equal(EditLabels.LinkArt, vm.Project.Document.UndoLabel);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_pattern_naming_a_field_that_does_not_exist_is_refused_with_the_reason()
    {
        var (window, vm, dialogs) = await OpenAsync();
        dialogs.ArtLinks = links =>
        {
            links.Pattern = "{Artwork}.png";
            links.CommitPattern();
            Assert.Equal(Wording.Format(Strings.Text_UnknownField, "Artwork"), links.PatternProblem);
            return Task.CompletedTask;
        };

        await vm.Project!.ShowArtLinksCommand.ExecuteAsync(null);

        Assert.True(vm.Project.Document.Current.Art.Pattern.IsEmpty);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Restoring_a_snapshot_names_the_art_it_links_that_cannot_be_found()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var art = WriteArt("Card 0.png", 100, 100);
        await LinkByNameAsync(vm, "{Name}.png");
        dialogs.Prompts.Enqueue("With art");
        await vm.TakeSnapshotCommand.ExecuteAsync(null);
        File.Delete(art);
        vm.Project!.Session.Art.SetPattern([]);

        dialogs.Choices.Enqueue(0);
        dialogs.History = async history =>
        {
            history.Selected = history.Items.First(i => i.Message == "With art");
            await history.RestoreCommand.ExecuteAsync(null);
        };
        await vm.ShowHistoryCommand.ExecuteAsync(null);

        Assert.False(vm.Project.Document.Current.Art.Pattern.IsEmpty);
        Assert.Equal(Wording.Format(Strings.Art_MissingAfterRestore, Wording.Cards(3), "Card 0.png, Card 1.png, Card 2.png"), vm.Message);
        await CloseAsync(window);
    }

    private string WriteArt(string name, int width, int height, double ppi = 300)
    {
        var path = Path.Combine(ArtFolder, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        bitmap.Erase(new SkiaSharp.SKColor(0x30, 0x60, 0xC0));
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, WithResolution(data.ToArray(), ppi));
        return path;
    }

    // A pHYs chunk after IHDR, as Photoshop writes the resolution.
    private static byte[] WithResolution(byte[] png, double ppi)
    {
        var perMetre = (uint)Math.Round(ppi / 0.0254);
        var body = new byte[13];
        "pHYs"u8.CopyTo(body);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(4), perMetre);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(8), perMetre);
        body[12] = 1;
        var chunk = new byte[4 + body.Length + 4];
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(chunk, 9);
        body.CopyTo(chunk, 4);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(4 + body.Length), Crc(body));
        const int AfterIhdr = 8 + 25;
        return [.. png[..AfterIhdr], .. chunk, .. png[AfterIhdr..]];
    }

    private async Task LinkByNameAsync(MainWindowViewModel vm, string pattern)
    {
        Directory.CreateDirectory(ArtFolder);
        var art = vm.Project!.Session.Art;
        art.SetFolder(ArtFolder);
        var reading = Model.Conversion.TextContent.Parse(pattern, vm.Project.Document.Current.Schema);
        art.SetPattern(reading.Parts);
        await Task.Yield();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>A template with an art frame 40 × 30 mm, selected, previewed with the first card.</summary>
    private static async Task<DesignViewModel> WithArtFrameAsync(MainWindowViewModel vm, FakeDialogs dialogs)
    {
        dialogs.Prompts.Enqueue("Frame");
        var design = vm.Project!.Design;
        await design.NewTemplateCommand.ExecuteAsync(null);
        design.UseToolCommand.Execute(DesignTool.ArtFrame);
        var session = design.Session!;
        session.Press(new PointD(10, 10), default, 1);
        session.DragTo(new PointD(10 + Mm(40), 10 + Mm(30)), default, 1);
        session.Release();
        Dispatcher.UIThread.RunJobs();
        design.PreviewCard = design.PreviewCards.First(p => p.Label == "Card 0");
        return design;
    }

    private static double Mm(double mm) => mm * 72 / 25.4;

    private static uint Crc(byte[] bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320u : crc >> 1;
            }
        }

        return ~crc;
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
