using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.App.Tests;

/// <summary>Phase 4 step 6: preflight in Print Setup, before a PDF goes to the printer.</summary>
public sealed class PreflightTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Preflight_lists_what_will_print_wrong_and_Show_goes_to_the_card_and_its_layer()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var design = project.Design;

        // A second frame starting 2 points from the edge, inside the safe area's 3 mm margin.
        var edge = Frame(design, new PointD(2, 2), new PointD(60, 30));

        // A picture placed at its own size (300 pixels at 300 ppi), then printed at 600 ppi.
        dialogs.GraphicFiles.Enqueue([WritePng("Gold frame.png", 300, 150)]);
        await design.PlaceCommand.ExecuteAsync(null);
        var picture = Assert.IsType<ImageLayer>(design.Session!.Template.Layers[^1]);

        // A name far too long for its frame, on the second card.
        var cards = project.Document.Current.Cards.Values.ToList();
        var name = project.Document.Current.Schema.FindByName("Name")!.Id;
        project.Session.Commands.SetValue(cards[1].Id, name, new TextValue(string.Concat(Enumerable.Repeat("Much too long a name ", 40))));
        var longName = project.Document.Current.Cards[cards[1].Id];

        PrintSetupViewModel? shown = null;
        var closed = false;
        dialogs.PrintSetup = async setup =>
        {
            shown = setup;
            setup.CloseRequested += (_, _) => closed = true;
            setup.CopyCommand.Execute(null);
            setup.Resolution = "600";
            await setup.Checking;

            var kinds = setup.Checks.Select(c => c.Item.Kind).ToList();
            Assert.Contains(PreflightKind.Overset, kinds);
            Assert.Contains(PreflightKind.PictureLowResolution, kinds);
            Assert.Contains(PreflightKind.TextOutsideSafeArea, kinds);
            Assert.DoesNotContain(PreflightKind.PicturesConverted, kinds); // RGB setup: nothing is converted

            var overset = setup.Checks.Single(c => c.Item.Kind == PreflightKind.Overset && c.Item.Layer != edge);
            Assert.Equal(longName.Id, overset.Item.Card!.Id);
            Assert.EndsWith(Wording.Format(", on {0}.", project.CardLabel(longName)), overset.Text, StringComparison.Ordinal);

            var low = setup.Checks.Single(c => c.Item.Kind == PreflightKind.PictureLowResolution);
            Assert.Equal(picture.Id, low.Item.Layer);
            Assert.Equal(3, low.Item.Cards); // a picture of the template: once, for every card
            Assert.Contains("300 ppi", low.Text, StringComparison.Ordinal);
            Assert.Equal(edge, setup.Checks.Single(c => c.Item.Kind == PreflightKind.TextOutsideSafeArea).Item.Layer);
            Assert.Equal(Wording.Format(Strings.Preflight_Problems, setup.Checks.Count(c => !c.IsNote)), setup.CheckSummary);

            // Show: the window closes, and the Design tab shows the card with the frame selected.
            vm.Mode = 0;
            setup.ShowCommand.Execute(overset);
        };

        await project.ShowPrintSetupCommand.ExecuteAsync(null);

        Assert.True(closed);
        Assert.Equal(1, vm.Mode);
        Assert.Equal(longName.Id, project.Design.PreviewCard!.Id);
        Assert.Equal([shown!.Checks.Single(c => c.Item.Kind == PreflightKind.Overset && c.Item.Layer != edge).Item.Layer!.Value], design.Session!.Selection);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Export_asks_before_writing_a_PDF_with_problems_and_writes_it_only_when_told_to()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var name = project.Document.Current.Schema.FindByName("Name")!.Id;
        project.Session.Commands.SetValue(project.Document.Current.Cards.Keys.First(), name, new TextValue(string.Concat(Enumerable.Repeat("Much too long a name ", 40))));
        var folder = Directory.CreateDirectory(_temp.Sub("Out")).FullName;
        var pdf = Path.Combine(folder, "cards.pdf");
        dialogs.PrintSetup = async setup =>
        {
            await setup.Checking;
            Assert.Contains(setup.Checks, c => c.Item.Kind == PreflightKind.Overset);

            dialogs.Choices.Enqueue(1); // Cancel
            await setup.ExportCommand.ExecuteAsync(null);
            Assert.False(File.Exists(pdf));

            dialogs.Choices.Enqueue(0); // Export anyway
            dialogs.Files.Enqueue(pdf);
            await setup.ExportCommand.ExecuteAsync(null);
            Assert.True(File.Exists(pdf));
        };

        await project.ShowPrintSetupCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Preflight_notes_a_look_too_big_for_the_setups_resolution_and_one_slow_to_draw_for_print()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var design = project.Design;

        // A glow on a panel the size of the card.
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        design.Session!.Press(new PointD(0, 0), default, 1);
        design.Session.DragTo(new PointD(178, 249), default, 1);
        design.Session.Release();
        Dispatcher.UIThread.RunJobs();
        var panel = design.Session.Selection.Single();
        var nodes = design.Nodes;
        nodes.AddLookCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        nodes.Add(nodes.Choices.Single(c => c.Title == Strings.Recipe_outer_glow), new Avalonia.Point(200, 0));
        var glow = Assert.Single(nodes.Selected);
        var (input, output) = (nodes.Graph!.Nodes.Single(n => n.Kind == NodeCatalogue.LayerIn), nodes.Graph.Nodes.Single(n => n.Kind == NodeCatalogue.LookOut));
        Assert.True(nodes.Connect(input.Id, "Picture", glow, "Picture"));
        Assert.True(nodes.Connect(glow, "Picture", output.Id, "Look"));
        Dispatcher.UIThread.RunJobs();

        PrintSetupViewModel? shown = null;
        dialogs.PrintSetup = async setup =>
        {
            shown = setup;
            setup.CopyCommand.Execute(null);
            await setup.Checking;
            Assert.DoesNotContain(setup.Checks, c => c.Item.Kind == PreflightKind.LookLowResolution); // 300 ppi: drawn as asked

            setup.Resolution = "2400";
            await setup.Checking;
            var low = setup.Checks.Single(c => c.Item.Kind == PreflightKind.LookLowResolution);
            Assert.Equal(panel, low.Item.Layer);
            Assert.Equal(3, low.Item.Cards);
            Assert.InRange(low.Item.Ppi, 300, 2399);
            Assert.False(low.IsNote);
            Assert.Contains("2400 ppi", low.Text, StringComparison.Ordinal);

            // Slow: every drawing seems to take 30 seconds; the glow is the same on every card, so it's drawn once.
            var pages = new PrintPages(project, setup.SelectedSetup!);
            var items = await Preflight.RunAsync(project, pages, new SlowClock(TimeSpan.FromSeconds(30)));
            var slow = items.Single(i => i.Kind == PreflightKind.LookSlow);
            Assert.Equal((panel, 1, TimeSpan.FromSeconds(30)), (slow.Layer!.Value, slow.Cards, slow.Time));
            Assert.True(slow.IsNote);
            Assert.DoesNotContain(await Preflight.RunAsync(project, pages, new SlowClock(TimeSpan.FromSeconds(5))), i => i.Kind == PreflightKind.LookSlow);
        };

        await project.ShowPrintSetupCommand.ExecuteAsync(null);
        Assert.NotNull(shown);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Preflight_warns_of_more_ink_than_the_shop_allows_only_when_printing_in_CMYK()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var design = project.Design;

        // A panel in a swatch of 340 % ink.
        design.UseToolCommand.Execute(DesignTool.Rectangle);
        design.Session!.Press(new PointD(20, 80), default, 1);
        design.Session.DragTo(new PointD(100, 160), default, 1);
        design.Session.Release();
        Dispatcher.UIThread.RunJobs();
        var panel = design.Session.Selection.Single();
        var heavy = Swatch.Create("Heavy", new CmykColour(90, 80, 70, 100));
        project.Document.Edit(EditLabels.NewTemplate, t =>
        {
            t.AddSwatch(heavy);
            t.UpdateTemplate(t.Project.Templates[design.Session.Template.Id].UpdateLayer(panel, l => (RectangleLayer)l with { Fill = new SolidPaint(new SwatchColour(heavy.Id)) }));
        });

        var ran = false;
        dialogs.PrintSetup = async setup =>
        {
            setup.CopyCommand.Execute(null);
            await setup.Checking;
            Assert.False(setup.PrintsInInks);
            Assert.DoesNotContain(setup.Checks, c => c.Item.Kind == PreflightKind.TooMuchInk); // RGB: no inks to add up

            dialogs.Files.Enqueue(Path.Combine(AppContext.BaseDirectory, "TestData", "hammock-test-cmyk.icc"));
            await setup.AddProfileCommand.ExecuteAsync(null);
            Assert.True(setup.PrintsInInks);
            Assert.Equal("300", setup.InkLimit);
            await setup.Checking;
            var ink = setup.Checks.Single(c => c.Item.Kind == PreflightKind.TooMuchInk);
            Assert.Equal((panel, 3, 340), (ink.Item.Layer!.Value, ink.Item.Cards, (int)Math.Round(ink.Item.Ink)));
            Assert.False(ink.IsNote);
            Assert.Contains("340 %", ink.Text, StringComparison.Ordinal);

            setup.InkLimit = "90";
            Assert.Equal(Wording.Format(Strings.PrintSetup_BadInkLimit, 100, 400), setup.Problem);
            setup.InkLimit = "340 %";
            await setup.Checking;
            Assert.Null(setup.Problem);
            Assert.Equal(340, setup.SelectedSetup!.InkLimit);
            Assert.DoesNotContain(setup.Checks, c => c.Item.Kind == PreflightKind.TooMuchInk);

            setup.InkLimit = "";
            Assert.Null(setup.SelectedSetup!.InkLimit);
            ran = true;
        };

        await project.ShowPrintSetupCommand.ExecuteAsync(null);
        Assert.True(ran);
        await CloseAsync(window);
    }

    // A clock on which each reading is later than the last by a step: whatever is timed takes that long.
    private sealed class SlowClock(TimeSpan step) : TimeProvider
    {
        private long _now;

        public override long GetTimestamp() => _now += (long)(step.TotalSeconds * TimestampFrequency);
    }

    private static LayerId Frame(DesignViewModel design, PointD from, PointD to)
    {
        design.UseToolCommand.Execute(DesignTool.Text);
        var session = design.Session!;
        session.Press(from, default, 1);
        session.DragTo(to, default, 1);
        session.Release();
        design.Text.Words = "{Name}";
        design.Text.CommitWords();
        Dispatcher.UIThread.RunJobs();
        return session.Selection.Single();
    }

    private string WritePng(string name, int width, int height)
    {
        var path = _temp.Sub(name);
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        bitmap.Erase(new SkiaSharp.SKColor(0xC0, 0x90, 0x30));
        using var data = bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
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

        dialogs.Prompts.Enqueue("Frame");
        var design = vm.Project!.Design;
        await design.NewTemplateCommand.ExecuteAsync(null);
        Frame(design, new PointD(20, 20), new PointD(150, 60));
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
