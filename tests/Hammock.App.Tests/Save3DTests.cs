using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Controls;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering.Space;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>Save picture and Save turning card (ADR 0064).</summary>
public sealed class Save3DTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Out(string name) => _temp.Sub(name);

    [AvaloniaFact]
    public async Task A_picture_is_saved_in_the_shape_chosen_as_the_card_is_held()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var card = await ShowAsync(vm, dialogs);
        card.Motion.Place(new CardPose(0.4, 0.1));
        dialogs.Files.Enqueue(Out("Hero.png"));
        dialogs.Save3D = async save =>
        {
            Assert.True(save.IsStill && save.IsPictures && !save.IsFolder);
            Assert.Equal(card.Motion.Pose, save.Motion.Pose);
            save.Shape = 2;
            save.PictureSize = 0;
            Assert.Equal(new SKSizeI(1080, 608), save.Size);
            Assert.Equal(Wording.Format(Strings.Export_PixelSize, 1080, 608), save.SizeText);
            await SaveAsync(save);
            Assert.Null(save.Problem);
            Assert.StartsWith(Wording.Format(Strings.Save3D_Saved, "Hero.png", "")[..^2], save.Result, StringComparison.Ordinal);
            await save.ShowFolderCommand.ExecuteAsync(null);
        };
        await card.SavePictureCommand.ExecuteAsync(null);

        using var picture = SKBitmap.Decode(Out("Hero.png"));
        Assert.Equal((1080, 608), (picture.Width, picture.Height));
        Assert.Equal(255, picture.GetPixel(0, 0).Alpha);
        Assert.Equal(Path.GetDirectoryName(Out("Hero.png")), Assert.Single(dialogs.ShownFolders));
        Assert.Empty(Directory.GetFiles(Path.GetDirectoryName(Out("Hero.png"))!, "*.part"));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task See_through_means_nothing_or_only_a_shadow_round_the_card()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var card = await ShowAsync(vm, dialogs);
        card.Motion.Place(default);
        dialogs.Save3D = async save =>
        {
            save.Shape = 1;
            save.PictureSize = 0;
            foreach (var (backdrop, name) in ((CardBackdrop, string)[])[(CardBackdrop.Shadow, "shadow.png"), (CardBackdrop.None, "card.png")])
            {
                save.Backdrop = (int)backdrop;
                Assert.True(save.IsSeeThrough);
                dialogs.Files.Enqueue(Out(name));
                await SaveAsync(save);
            }
        };
        await card.SavePictureCommand.ExecuteAsync(null);

        using var shadow = SKBitmap.Decode(Out("shadow.png"));
        using var alone = SKBitmap.Decode(Out("card.png"));
        var (right, below) = ((int)(1080 * 0.78), (int)(1080 * 0.7)); // beside the card, away from the light
        Assert.InRange(shadow.GetPixel(right, below).Alpha, 20, 230);
        Assert.Equal(0, alone.GetPixel(right, below).Alpha);
        Assert.Equal((255, 255), (shadow.GetPixel(540, 540).Alpha, alone.GetPixel(540, 540).Alpha));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_turning_card_is_a_GIF_that_goes_round_or_a_new_folder_of_pictures()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var card = await ShowAsync(vm, dialogs);
        Directory.CreateDirectory(Out("pictures"));
        var name = Wording.Format(Strings.Save3D_TurningName, card.Label);
        Directory.CreateDirectory(Path.Combine(Out("pictures"), name));
        dialogs.Save3D = async save =>
        {
            Assert.True(save.IsTurning && save.IsGif);

            // The pictures themselves are looked at elsewhere; here it is how many and which.
            var painter = new Painter();
            save.Painter = painter;
            save.Backdrop = (int)CardBackdrop.None;
            Assert.False(save.CanBeSeeThrough);
            Assert.Equal(CardBackdrop.Scene, save.ShownBackdrop);
            save.GifSize = 0;
            save.Length = 0;
            Assert.Equal(Wording.Format(Strings.Save3D_Frames, 50, Wording.Format(Strings.Export_PixelSize, 384, 480)), save.SizeText);
            dialogs.Files.Enqueue(Out("turning.gif"));
            await SaveAsync(save);
            Assert.Null(save.Problem);
            Assert.Equal((50, 50), (save.Done, save.Total));
            Assert.Equal(50, painter.Views.Count);
            Assert.All(painter.Views, v => Assert.Equal(CardBackdrop.Scene, v.Backdrop));
            Assert.Equal(25, painter.Views.Count(v => v.Pose.ShowsBack), 1.0);

            painter.Views.Clear();
            save.Format = 1;
            Assert.True(save.IsFolder && save.CanBeSeeThrough);
            save.Rate = 0;
            save.PictureSize = 0;
            dialogs.Folders.Enqueue(Out("pictures"));
            await SaveAsync(save);
            Assert.Null(save.Problem);
            Assert.Equal(48, painter.Views.Count);
            Assert.All(painter.Views, v => Assert.Equal(CardBackdrop.None, v.Backdrop));
        };
        await card.SaveTurningCommand.ExecuteAsync(null);

        using (var gif = SKCodec.Create(Out("turning.gif")))
        {
            Assert.Equal((384, 480, 50, -1), (gif.Info.Width, gif.Info.Height, gif.FrameCount, gif.RepetitionCount));
        }

        // Not among what was in the folder of that name already.
        Assert.Empty(Directory.GetFiles(Path.Combine(Out("pictures"), name)));
        var files = Directory.GetFiles(Path.Combine(Out("pictures"), name + " (2)")).Select(Path.GetFileName).Order(StringComparer.Ordinal).ToList();
        Assert.Equal(48, files.Count);
        Assert.Equal((name + "_0001.png", name + "_0048.png"), (files[0], files[^1]));

        // What was chosen is chosen the next time.
        dialogs.Save3D = save =>
        {
            Assert.True(save.IsFolder);
            Assert.Equal((0, 0, 0), (save.Length, save.Rate, save.PictureSize));
            return Task.CompletedTask;
        };
        await card.SaveTurningCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Stopping_half_way_leaves_no_file_and_keeps_the_one_there_was()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var card = await ShowAsync(vm, dialogs);
        await File.WriteAllTextAsync(Out("old.gif"), "still here", TestContext.Current.CancellationToken);
        dialogs.Files.Enqueue(Out("old.gif"));
        dialogs.Save3D = async save =>
        {
            save.Painter = new Painter { After = 10, Then = () => save.CancelCommand.Execute(null) };
            await SaveAsync(save);
            Assert.Equal(Strings.Export_Cancelled, save.Result);
            Assert.False(save.HasFolder);
            Assert.True(save.CanChoose);
        };
        await card.SaveTurningCommand.ExecuteAsync(null);

        Assert.Equal("still here", await File.ReadAllTextAsync(Out("old.gif"), TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Out("old.gif") + ".part"));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_file_that_cant_be_written_is_said_in_words()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var card = await ShowAsync(vm, dialogs);
        dialogs.Files.Enqueue(Path.Combine(Out("no such folder"), "a", "b.png"));
        dialogs.Save3D = async save =>
        {
            save.Painter = new Painter();
            await SaveAsync(save);
            Assert.NotNull(save.Problem);
            Assert.Null(save.Result);
        };
        await card.SavePictureCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task The_window_shows_the_card_in_the_shape_of_the_picture()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var card = await ShowAsync(vm, dialogs);
        using var save = new Save3DViewModel(vm.Project!, card, dialogs, isTurning: true);
        var shown = new Save3DWindow { DataContext = save };
        shown.Show();
        Dispatcher.UIThread.RunJobs();
        var space = shown.FindControl<CardInSpace>("Space")!;
        Assert.Equal(4 / 5.0, space.Bounds.Width / space.Bounds.Height, 2);
        Assert.Same(space, save.Painter);
        Assert.False(shown.FindControl<ComboBox>("BackdropBox")!.IsEffectivelyVisible);
        Assert.False(shown.FindControl<ComboBox>("RateBox")!.IsEffectivelyVisible);
        Assert.False(shown.FindControl<Button>("FolderButton")!.IsEffectivelyVisible);

        save.Shape = 2;
        save.Format = 1;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(16 / 9.0, space.Bounds.Width / space.Bounds.Height, 2);
        Assert.True(shown.FindControl<ComboBox>("BackdropBox")!.IsEffectivelyVisible);
        Assert.True(shown.FindControl<ComboBox>("RateBox")!.IsEffectivelyVisible);

        shown.Close();
        await CloseAsync(window);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_loop_ends_as_it_began_and_never_jumps(bool allRound)
    {
        var (loop, held) = (new CardLoop(allRound, 4), new CardPose(0.3, 0.2));
        var poses = Enumerable.Range(0, 101).Select(i => loop.At(held, i / 100.0)).ToList();
        Assert.Equal(poses[0].Tip, poses[100].Tip, 6);
        Assert.Equal(0, Math.Sin((poses[0].Turn - poses[100].Turn) / 2), 6);
        for (var i = 0; i < 100; i++)
        {
            // Through the seam as well: the hundredth is the first again, a whole round on.
            var step = Math.Abs(poses[i + 1].Turn - poses[i].Turn);
            Assert.True(Math.Min(step, Math.Abs(step - (2 * Math.PI))) < 0.1, $"{i}: {step}");
        }

        Assert.Equal(allRound, poses.Any(p => p.ShowsBack));
    }

    [AvaloniaFact]
    public async Task If_the_window_isnt_drawn_the_processor_does_the_pictures()
    {
        var asked = 0;
        var painter = new GraphicsCardPainter(() => asked++) { Patience = TimeSpan.FromMilliseconds(50) };
        using var blank = CardFace.Blank(ProjectFinishes.Default);
        var body = new CardBody(PhysicalSize.Cards.Poker, ProjectFinishes.Default.Corners, ProjectFinishes.Default.Thickness, blank, blank);
        var view = new CardView(default, 1, CardLighting.Studio, default);

        var pixels = await painter.DrawAsync(view, new SKSizeI(40, 50), body, TestContext.Current.CancellationToken);

        Assert.True(asked > 0);
        Assert.Equal(CardPictures.Draw(view, new SKSizeI(40, 50), body, cancel: TestContext.Current.CancellationToken), pixels);
    }

    // Gives every view a plain picture, at once.
    private sealed class Painter : ICardPainter3D
    {
        public List<CardView> Views { get; } = [];

        public int After { get; init; } = int.MaxValue;

        public Action? Then { get; init; }

        public async Task<byte[]> DrawAsync(CardView view, SKSizeI size, CardBody card, CancellationToken cancel)
        {
            Views.Add(view);
            await Task.Yield();
            if (Views.Count == After)
            {
                Then?.Invoke();
            }

            cancel.ThrowIfCancellationRequested();
            var pixels = new byte[size.Width * size.Height * 4];
            Array.Fill(pixels, (byte)255);
            return pixels;
        }
    }

    private static Task SaveAsync(Save3DViewModel save)
    {
        Assert.True(save.SaveCommand.CanExecute(null));
        return save.SaveCommand.ExecuteAsync(null);
    }

    private static async Task<Card3DViewModel> ShowAsync(MainWindowViewModel vm, FakeDialogs dialogs)
    {
        vm.Project!.ShowIn3DCommand.Execute(null);
        var card = dialogs.In3D[0];
        card.Motion.Sways = false;
        await DrawnAsync(card);
        return card;
    }

    private static async Task DrawnAsync(Card3DViewModel card)
    {
        for (var i = 0; i < 1000 && card.Body is null; i++)
        {
            await Task.Delay(10);
        }

        Assert.NotNull(card.Body);
    }

    private async Task<(MainWindow Window, MainWindowViewModel Vm, FakeDialogs Dialogs)> OpenAsync()
    {
        var dialogs = new FakeDialogs();
        var vm = new MainWindowViewModel(dialogs, new RecentProjects(_temp.Sub("recent.json")));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        await vm.OpenAsync(ProjectOnDisk.Sample(_temp));
        dialogs.Prompts.Enqueue("Frame");
        var design = vm.Project!.Design;
        await design.NewTemplateCommand.ExecuteAsync(null);
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        design.Session!.Press(new PointD(20, 20), default, 1);
        design.Session.DragTo(new PointD(120, 180), default, 1);
        design.Session.Release();
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
