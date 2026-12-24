using System.Text;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model.Printing;
using Hammock.Persistence;
using Hammock.Services.Design;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>Phase 4 step 5: the Print Setup window, its preview, and Export PDF.</summary>
public sealed class PrintSetupTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private static string TestProfile(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", name);

    [AvaloniaFact]
    public async Task The_starting_setups_are_shown_unchangeable_with_a_preview_of_the_cards_on_their_sheet()
    {
        var (window, vm, dialogs) = await OpenAsync();
        dialogs.PrintSetup = async setup =>
        {
            Assert.Equal(PrintSetup.Starting.Select(s => s.Name), setup.Setups.Select(s => s.Name));
            Assert.True(setup.IsStarting);
            Assert.False(setup.CanEdit);
            await setup.Drawing;
            Assert.NotNull(setup.Preview);
            Assert.Equal(Wording.Format(Strings.PrintSetup_SheetFront, 1, 1), setup.SheetLabel);
            Assert.Contains(Wording.Cards(3), setup.Summary, StringComparison.Ordinal);

            // Typing into a starting setup changes nothing.
            var before = vm.Project!.Document.Current;
            setup.MarginTop = "20 mm";
            Assert.Same(before, vm.Project.Document.Current);
        };

        await vm.Project!.ShowPrintSetupCommand.ExecuteAsync(null);

        Assert.Contains(nameof(FakeDialogs.ShowPrintSetupAsync), dialogs.Asked);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_copy_changes_one_undoable_step_at_a_time_and_a_value_that_does_not_read_is_explained()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var document = vm.Project!.Document;
        dialogs.PrintSetup = async setup =>
        {
            setup.CopyCommand.Execute(null);
            Assert.Equal("Home US Letter copy", setup.SelectedSetup!.Name);
            Assert.True(setup.CanEdit);

            setup.Paper = setup.Papers.First(p => p.Size == Model.Units.PhysicalSize.Papers.A4);
            Assert.Equal(Model.Units.PhysicalSize.Papers.A4, document.Current.PrintSetups.Single().Paper);
            Assert.Equal(Wording.Format(Strings.Edit_ChangePrintSetup), Strings.ResourceManager.GetString("Edit_" + document.UndoLabel, Strings.Culture));

            setup.MarginTop = "lots";
            Assert.Equal(Wording.Format(Strings.PrintSetup_BadValue, Strings.PrintSetup_Top), setup.Problem);
            Assert.Equal(Length(5), document.Current.PrintSetups.Single().Margins.Top);
            setup.MarginTop = "5 mm";
            Assert.Null(setup.Problem);

            // One card a sheet: three sheets to page through.
            setup.Columns = "1";
            setup.Rows = "1";
            Assert.Equal(3, setup.SheetCount);
            setup.NextSheetCommand.Execute(null);
            await setup.Drawing;
            Assert.Equal(Wording.Format(Strings.PrintSetup_SheetFront, 2, 3), setup.SheetLabel);
            Assert.False(setup.PreviousSheetCommand.CanExecute(null) && setup.SheetIndex == 0);

            // Undo brings back the setup as it was, and the window shows it.
            document.Undo();
            Assert.Equal("1", setup.Columns);
            Assert.Equal("", setup.Rows);
            Assert.Equal(1, setup.SheetCount);
        };

        await vm.Project.ShowPrintSetupCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Looking_at_a_setup_changes_nothing_however_its_settings_are_set()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var document = vm.Project!.Document;
        var set = document.Current.Sets[0].Id;
        dialogs.PrintSetup = setup =>
        {
            // A setup of the project's own, with a set ticked and backs: showing it must leave it as it is.
            setup.CopyCommand.Execute(null);
            var own = setup.SelectedSetup!;
            vm.Project.Session.PrintSetups.Change(own with { Sets = [set], Backs = BackPrinting.LongEdge, Slug = true });
            var before = document.Current;

            setup.SelectedSetup = setup.Setups[0];
            setup.SelectedSetup = setup.Setups.Single(s => s.Id == own.Id);

            Assert.Same(before, document.Current);
            Assert.True(Assert.Single(setup.Sets).IsChecked);
            Assert.Equal(BackPrinting.LongEdge, setup.Backs!.Value);
            Assert.Equal(own.Id, setup.SelectedSetup!.Id);
            return Task.CompletedTask;
        };

        await vm.Project.ShowPrintSetupCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task Only_cards_meeting_the_setups_conditions_print()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var document = vm.Project!.Document;
        var name = document.Current.Schema.FindByName("Name")!.Id;
        dialogs.ShowWhen = only =>
        {
            Assert.Equal(Strings.PrintSetup_OnlyTitle, only.Title);
            Assert.Equal(Wording.Format(Strings.PrintSetup_OnlyMatches, 3, 3), only.MatchSummary);
            only.AddConditionCommand.Execute(null);
            only.SetClause(0, new Model.Templates.Clause(name, Model.Templates.Test.IsNot, [new Model.TextValue("Card 1")]));
            Assert.Equal(Wording.Format(Strings.PrintSetup_OnlyMatches, 2, 3), only.MatchSummary);
            return true;
        };
        dialogs.PrintSetup = async setup =>
        {
            Assert.False(setup.ChooseOnlyCommand.CanExecute(null)); // a starting setup
            setup.CopyCommand.Execute(null);
            Assert.Equal(Strings.PrintSetup_OnlyNone, setup.OnlyText);

            await setup.ChooseOnlyCommand.ExecuteAsync(null);

            Assert.NotNull(document.Current.PrintSetups.Single().Only);
            Assert.Equal(Wording.Format(Strings.PrintSetup_OnlySome, Strings.PrintSetup_OneCondition), setup.OnlyText);
            Assert.Contains(Wording.Cards(2), setup.Summary, StringComparison.Ordinal);
        };

        await vm.Project.ShowPrintSetupCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_playtest_build_takes_a_snapshot_named_for_it_and_exports_its_pdf()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var project = vm.Project!;
        var folder = Directory.CreateDirectory(_temp.Sub("Builds")).FullName;
        dialogs.PrintSetup = async setup =>
        {
            dialogs.Prompts.Enqueue("  Playtest 1  ");
            dialogs.Files.Enqueue(Path.Combine(folder, "one.pdf"));
            await PlaytestAsync(setup, dialogs);

            Assert.Equal(Wording.Format(Strings.Playtest_Suggested, 1), dialogs.Suggested[^1]);
            Assert.Equal("Playtest 1", project.Session.Snapshots.List()[0].Message);
            Assert.True(File.Exists(Path.Combine(folder, "one.pdf")));
            Assert.StartsWith(Wording.Format(Strings.Playtest_SnapshotTaken, "Playtest 1") + "\n", setup.Result, StringComparison.Ordinal);

            // Again with nothing changed: no second snapshot, and the build says it matches the last one.
            dialogs.Prompts.Enqueue("Playtest 2");
            dialogs.Files.Enqueue(Path.Combine(folder, "two.pdf"));
            await PlaytestAsync(setup, dialogs);

            Assert.Equal(Wording.Format(Strings.Playtest_Suggested, 2), dialogs.Suggested[^1]);
            Assert.Single(project.Session.Snapshots.List(), s => s.Message.StartsWith("Playtest", StringComparison.Ordinal));
            Assert.StartsWith(Strings.Playtest_NothingNew, setup.Result, StringComparison.Ordinal);
            Assert.True(File.Exists(Path.Combine(folder, "two.pdf")));

            // Naming it, then not saving: the snapshot stays, and says so.
            project.Session.Commands.SetValue(project.Document.Current.Cards.Keys.First(), project.Document.Current.Schema.FindByName("Name")!.Id, new Model.TextValue("Renamed"));
            dialogs.Prompts.Enqueue("Playtest 3");
            dialogs.Files.Enqueue(null);
            await PlaytestAsync(setup, dialogs);
            Assert.Equal(Wording.Format(Strings.Playtest_SnapshotTaken, "Playtest 3"), setup.Result);
        };

        await project.ShowPrintSetupCommand.ExecuteAsync(null);
        await CloseAsync(window);
    }

    // A playtest build, saying "Export anyway" when preflight found something.
    private static async Task PlaytestAsync(PrintSetupViewModel setup, FakeDialogs dialogs)
    {
        await setup.Checking;
        if (setup.Checks.Any(c => !c.IsNote))
        {
            dialogs.Choices.Enqueue(0);
        }

        await setup.PlaytestBuildCommand.ExecuteAsync(null);
    }

    [AvaloniaFact]
    public async Task Export_PDF_writes_every_sheet_in_CMYK_with_the_profile_added_to_the_project()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var pdf = Path.Combine(Directory.CreateDirectory(_temp.Sub("Out")).FullName, "cards.pdf");
        dialogs.PrintSetup = async setup =>
        {
            setup.CopyCommand.Execute(null);

            // An RGB profile is refused, and says why; a CMYK one is copied in and chosen.
            dialogs.Files.Enqueue(TestProfile("hammock-test-rgb.icc"));
            await setup.AddProfileCommand.ExecuteAsync(null);
            Assert.Equal(Strings.PrintSetup_NotCmyk, setup.Problem);
            dialogs.Files.Enqueue(TestProfile("hammock-test-cmyk.icc"));
            await setup.AddProfileCommand.ExecuteAsync(null);
            Assert.Null(setup.Problem);
            Assert.Equal("hammock-test-cmyk.icc", setup.Profile!.Value);
            Assert.True(File.Exists(Path.Combine(vm.Project!.Session.Path, ProjectFormat.ProfilesFolder, "hammock-test-cmyk.icc")));

            setup.Columns = "2";
            setup.Rows = "1";
            setup.Slug = true;
            await ExportAnywayAsync(setup, dialogs, pdf);
            Assert.Null(setup.Problem);
            // A later line may name a font drawn with a stand-in, as PNG export does.
            Assert.StartsWith(Wording.Format(Strings.PrintSetup_Done, "cards.pdf", Wording.Cards(3), Wording.Format(Strings.PrintSetup_Sheets, 2)), setup.Result, StringComparison.Ordinal);
        };

        await vm.Project!.ShowPrintSetupCommand.ExecuteAsync(null);

        var text = Encoding.Latin1.GetString(File.ReadAllBytes(pdf));
        Assert.Equal(2, Occurrences(text, "/Type /Page /Parent"));
        Assert.Contains("/S /GTS_PDFX", text, StringComparison.Ordinal);
        Assert.Contains("/TrimBox", text, StringComparison.Ordinal);
        Assert.False(File.Exists(pdf + ".part"));
        await CloseAsync(window);
    }

    [AvaloniaFact]
    public async Task A_setup_whose_profile_has_gone_exports_nothing_and_says_so()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var pdf = Path.Combine(Directory.CreateDirectory(_temp.Sub("Out")).FullName, "cards.pdf");
        dialogs.PrintSetup = async setup =>
        {
            setup.CopyCommand.Execute(null);
            dialogs.Files.Enqueue(TestProfile("hammock-test-cmyk.icc"));
            await setup.AddProfileCommand.ExecuteAsync(null);
            File.Delete(Path.Combine(vm.Project!.Session.Path, ProjectFormat.ProfilesFolder, "hammock-test-cmyk.icc"));

            await ExportAnywayAsync(setup, dialogs, pdf);
            Assert.Equal(Wording.Format(Strings.PrintSetup_ProfileMissing, "hammock-test-cmyk.icc"), setup.Problem);
        };

        await vm.Project!.ShowPrintSetupCommand.ExecuteAsync(null);

        Assert.False(File.Exists(pdf));
        await CloseAsync(window);
    }

    // Exports to pdf, saying "Export anyway" when preflight found something (a stand-in font on a machine without it).
    private static async Task ExportAnywayAsync(PrintSetupViewModel setup, FakeDialogs dialogs, string pdf)
    {
        await setup.Checking;
        if (setup.Checks.Any(c => !c.IsNote))
        {
            dialogs.Choices.Enqueue(0);
        }

        dialogs.Files.Enqueue(pdf);
        await setup.ExportCommand.ExecuteAsync(null);
    }

    private static Model.Units.Length Length(decimal mm) => Model.Units.Length.Millimetre(mm);

    private static int Occurrences(string text, string what)
    {
        var (count, at) = (0, 0);
        while ((at = text.IndexOf(what, at, StringComparison.Ordinal)) >= 0)
        {
            count++;
            at += what.Length;
        }

        return count;
    }

    [AvaloniaFact]
    public async Task A_sheet_still_being_drawn_keeps_its_pictures_after_its_setup_is_let_go()
    {
        var (window, vm, dialogs) = await OpenAsync();
        var file = _temp.Sub("frame.png");
        using (var picture = new SKBitmap(200, 150))
        {
            picture.Erase(SKColors.SteelBlue);
            using var data = picture.Encode(SKEncodedImageFormat.Png, 100);
            await File.WriteAllBytesAsync(file, data.ToArray(), TestContext.Current.CancellationToken);
        }

        dialogs.GraphicFiles.Enqueue([file]);
        await vm.Project!.Design.PlaceCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();
        var pages = new PrintPages(vm.Project, PrintSetup.Starting[0]);
        var sheet = pages.Imposed.Sheets[0];
        var asset = pages.Drawing(0, sheet.Side)!.Pictures().Single().Picture.Asset;
        var first = await pages.SourcesAsync(sheet, 72, cancel: TestContext.Current.CancellationToken);
        var second = await pages.SourcesAsync(sheet, 150, cancel: TestContext.Current.CancellationToken);
        var (small, large) = (first.Sources.Asset(asset)!.Image, second.Sources.Asset(asset)!.Image);

        pages.Dispose();
        first.Dispose();
        first.Dispose(); // more than once does no harm
        Assert.NotEqual(IntPtr.Zero, small.Handle);
        Assert.NotEqual(IntPtr.Zero, large.Handle);

        second.Dispose();
        Assert.Equal(IntPtr.Zero, small.Handle);
        Assert.Equal(IntPtr.Zero, large.Handle);
        await CloseAsync(window);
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

        // A template for the set, with the card's name on it.
        dialogs.Prompts.Enqueue("Frame");
        var design = vm.Project!.Design;
        await design.NewTemplateCommand.ExecuteAsync(null);
        design.UseToolCommand.Execute(DesignTool.Text);
        var session = design.Session!;
        session.Press(new PointD(10, 10), default, 1);
        session.DragTo(new PointD(150, 100), default, 1);
        session.Release();
        design.Text.Words = "{Name}";
        design.Text.CommitWords();
        design.UseForSetCommand.Execute(null);
        Dispatcher.UIThread.RunJobs();
        return (window, vm, dialogs);
    }

    private static async Task CloseAsync(MainWindow window)
    {
        await ((MainWindowViewModel)window.DataContext!).DisposeAsync();
        window.Close();
    }
}
