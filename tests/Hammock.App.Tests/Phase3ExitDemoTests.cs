using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Editing;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>
/// The Phase 3 exit demo (docs/plans/phase-3.md, step 8), on an invented sheet of rich card text: Markdown in the data,
/// a rules box of two paragraphs (rules, then flavour in a paragraph style under a line), symbols, keywords with
/// reminders, text rules, Find and Replace with a pattern, text that doesn't fit found and fixed by typing on the card,
/// and the whole set exported and compared with approved pictures. Driven through the app's own screens and commands,
/// as the lead would use them. The symbols are drawn here in code.
/// </summary>
public sealed class Phase3ExitDemoTests : IDisposable
{
    private static readonly string Sheet = Path.Combine(AppContext.BaseDirectory, "TestData", "invented-rich-sheet.csv");
    private static readonly string FontFolder = Path.Combine(AppContext.BaseDirectory, "Fonts");
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();

    public void Dispose() => _temp.Dispose();

    [AvaloniaFact]
    public async Task Style_rich_card_text_find_and_fix_it_and_export_the_set()
    {
        var recent = _temp.Sub("settings/recent.json");
        var (vm, window) = Start(recent);

        // 1. A project with the invented sheet's six cards.
        _dialogs.Folders.Enqueue(_temp.Sub("Skyfall"));
        _dialogs.Prompts.Enqueue("Skyfall");
        await vm.NewProjectCommand.ExecuteAsync(null);
        _dialogs.Files.Enqueue(Sheet);
        _dialogs.Import = _ => true;
        await vm.ImportCsvCommand.ExecuteAsync(null);
        var p = vm.Project!;
        Assert.Equal(6, p.Grid.Rows.Count);

        // 2. A frame: a dark border to the bleed, a light panel, a picture area, a cost disc, the name and the cost.
        vm.Mode = 1;
        var design = p.Design;
        _dialogs.Prompts.Enqueue("Skyfall frame");
        await design.NewTemplateCommand.ExecuteAsync(null);
        _dialogs.FontFiles.Enqueue([.. Directory.GetFiles(FontFolder, "*.ttf").Order(StringComparer.Ordinal)]);
        await design.Text.AddFontCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        Draw(design, DesignTool.Rectangle, -9, -9, 188, 259);
        Fill(design, "#1C2430");
        Draw(design, DesignTool.Rectangle, 9, 9, 170, 241);
        Fill(design, "#F2EEE4");
        Draw(design, DesignTool.Rectangle, 15, 40, 164, 112);
        Fill(design, "#9DB4C8");
        Draw(design, DesignTool.Ellipse, 143, 13, 165, 35);
        Fill(design, "#1C2430");
        TextFrame(design, 15, 13, 140, 35, "{Card Name}", "Chakra Petch", "Bold", "13");
        TextFrame(design, 143, 13, 165, 35, "{Cost}", "Chakra Petch", "Bold", "12", TextAlignment.Centre, "#FFFFFF");

        // 3. The rules box: the rules, styled as rules text; then the flavour, in its own paragraph style under a line.
        var box = TextFrame(design, 15, 118, 164, 234, "{Rules}", "IBM Plex Mono", "Regular", "8", top: true);
        var text = design.Text;
        text.RulesText = true;
        text.AddParagraphCommand.Execute(null);
        text.Words = "{Flavour}";
        text.CommitWords();
        text.Face = text.Faces.Single(f => f.Label == Strings.Face_Italic);
        text.Size = "7";
        text.CommitSize();
        text.Colour = "#5A5A5A";
        text.CommitColour();
        text.SpaceBefore = "6";
        text.CommitSpaceBefore();
        text.Divider = true;
        text.DividerColour = "#B4AA96";
        text.CommitDivider();
        _dialogs.Prompts.Enqueue("Flavour");
        await text.NewParagraphStyleCommand.ExecuteAsync(null);
        Assert.Equal("Flavour", Assert.Single(p.Document.Current.ParagraphStyles).Name);
        Assert.Equal(2, ((TextLayer)design.Session!.Template.FindLayer(box)!).Paragraphs.Count);

        // 4. Symbols, from pictures drawn here: {ATK}, {MANA} and {FIRE}.
        _dialogs.GraphicFiles.Enqueue(
        [
            Symbol("ATK", new SKColor(0xC0, 0x30, 0x20), sword: true),
            Symbol("MANA", new SKColor(0x20, 0x60, 0xC0), sword: false),
            Symbol("FIRE", new SKColor(0xE8, 0x80, 0x10), sword: false),
        ]);
        await design.Symbols.AddFromFilesCommand.ExecuteAsync(null);
        Assert.Equal(["ATK", "MANA", "FIRE"], p.Document.Current.Symbols.Select(s => s.Name));

        // 5. Keywords, bold, with reminder text after their first use on a card.
        Keyword(design, "Flying", "Only units with Flying can block it.");
        Keyword(design, "Guard", "Attackers must hit this first.");

        // 6. Text rules: anything in brackets in italic, +N and -N in bold.
        design.TextRules.AddCommand.Execute("Brackets");
        design.TextRules.AddCommand.Execute("PlusMinus");
        Assert.Equal(2, p.Document.Current.TextRules.Count);

        // 7. Find and Replace, with a pattern: "N damage" becomes "N {FIRE}", on the spell only (the guard keeps its words).
        _dialogs.FindReplace = find =>
        {
            find.Scope = find.Scopes.Single(s => s.Scope == FindScope.Project);
            find.UsePattern = true;
            find.Find = @"(\d+) damage";
            find.Replace = "$1 {FIRE}";
            Assert.Equal(["Stone Guard", "Fire Bolt"], find.Rows.Select(r => r.Card));
            find.Rows.Single(r => r.Card == "Stone Guard").IsChecked = false;
            find.ReplaceTickedCommand.Execute(null);
            Assert.Single(find.Rows); // the guard's change, left alone
            return Task.CompletedTask;
        };
        await vm.FindReplaceCommand.ExecuteAsync(null);
        Assert.Equal(EditLabels.ReplaceText, p.Document.UndoLabel);
        Assert.Equal("Deal 3 {FIRE}. **Burn:** deal 1 {FIRE} more.", Rules(p, "Fire Bolt"));

        // 8. The long tale doesn't fit: it's marked and listed. Typing a shorter one on the card fixes it.
        await Until(() => p.TextChecks.Idle.IsCompleted && p.Problems.HasProblems);
        var problem = Assert.Single(p.Problems.Rows);
        Assert.Equal("Long Tale", problem.Label);
        Assert.Contains(design.Session!.Template.FindLayer(box)!.Name, problem.Frames, StringComparison.Ordinal);
        design.PreviewCard = design.PreviewCards.Single(c => c.Label == "Long Tale");
        design.UseToolCommand.Execute(DesignTool.Select);
        Assert.True(design.EditTextAt(new PointD(90, 140)));
        Assert.Equal("Rules", design.TextEditor!.Field.Name);
        design.TextEditor.Text = "The tale goes on (and on) until **someone** gains +3 {ATK}.";
        design.TextEditor.Finish();
        await Until(() => p.TextChecks.Idle.IsCompleted && !p.Problems.HasProblems);

        // 9. Close and reopen: everything was saved.
        var saved = p.Document.Current;
        await Stop(vm, window);
        (vm, window) = Start(recent);
        await vm.OpenRecentCommand.ExecuteAsync(vm.Recent[0]);
        p = vm.Project!;
        Assert.Equal(saved.Templates, p.Document.Current.Templates);
        Assert.Equal(saved.Keywords, p.Document.Current.Keywords);
        Assert.Equal(saved.TextRules, p.Document.Current.TextRules);
        Dispatcher.UIThread.RunJobs();

        // 10. Export the set, and compare each card with its approved picture.
        await Until(() => p.Gallery.Items.All(i => i.Thumbnail is not null));
        var exported = _temp.Sub("Export");
        _dialogs.Folders.Enqueue(exported);
        string? result = null;
        _dialogs.Export = async export =>
        {
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "150";
            await export.ExportCommand.ExecuteAsync(null);
            result = export.Result;
        };
        await p.ShowExportCommand.ExecuteAsync(null);

        Assert.Equal(Wording.Format(Strings.Export_Done, Wording.Cards(6), exported), result);
        foreach (var file in Directory.GetFiles(exported).Order(StringComparer.Ordinal))
        {
            using var image = SKImage.FromEncodedData(file);
            var name = Path.GetFileNameWithoutExtension(file).ToLowerInvariant().Replace(' ', '-');
            GoldenImage.Check("phase-3-demo-" + name, image);
        }

        Assert.Equal(6, Directory.GetFiles(exported).Length);
        await Stop(vm, window);
    }

    private static string? Rules(ProjectViewModel p, string card)
    {
        var current = p.Document.Current;
        var rules = current.Schema.FindByName("Rules")!.Id;
        var name = current.Schema.FindByName("Card Name")!.Id;
        return (current.Cards.Values.Single(c => c.Get(name) is TextValue { Text: var n } && n == card).Get(rules) as TextValue)?.Text;
    }

    private void Keyword(DesignViewModel design, string name, string reminder)
    {
        _dialogs.Prompts.Enqueue(name);
        design.Keywords.AddCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        design.Keywords.Reminder = reminder;
        design.Keywords.CommitReminder();
        Dispatcher.UIThread.RunJobs();
    }

    private static LayerId Draw(DesignViewModel design, DesignTool tool, double x1, double y1, double x2, double y2)
    {
        design.UseToolCommand.Execute(tool);
        var session = design.Session!;
        session.Press(new PointD(x1, y1), default, 1);
        session.DragTo(new PointD(x2, y2), default, 1);
        session.Release();
        Dispatcher.UIThread.RunJobs();
        return Assert.Single(session.Selection);
    }

    private static void Fill(DesignViewModel design, string colour)
    {
        design.Appearance.HasOutline = false;
        design.Appearance.FillColour = colour;
        design.Appearance.CommitFillColour();
    }

    private static LayerId TextFrame(
        DesignViewModel design, double x1, double y1, double x2, double y2, string words, string family, string face, string size,
        TextAlignment alignment = TextAlignment.Left, string? colour = null, bool top = false)
    {
        var layer = Draw(design, DesignTool.Text, x1, y1, x2, y2);
        var text = design.Text;
        text.Words = words;
        text.CommitWords();
        text.Family = text.Families.Single(f => f.Name == family);
        text.Face = text.Faces.Single(f => f.Label == face);
        text.Size = size;
        text.CommitSize();
        text.AlignCommand.Execute(alignment);
        text.AlignInFrameCommand.Execute(top ? VerticalAlignment.Top : VerticalAlignment.Middle);
        if (colour is not null)
        {
            text.Colour = colour;
            text.CommitColour();
        }

        Dispatcher.UIThread.RunJobs();
        return layer;
    }

    // A symbol drawn in code: a blade, or a round token, in one colour.
    private string Symbol(string name, SKColor colour, bool sword)
    {
        var path = _temp.Sub($"Symbols/{name}.png");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bitmap = new SKBitmap(64, 64);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            using var paint = new SKPaint { Color = colour, IsAntialias = true };
            if (sword)
            {
                using var blade = new SKPath();
                blade.MoveTo(32, 2);
                blade.LineTo(40, 40);
                blade.LineTo(24, 40);
                blade.Close();
                canvas.DrawPath(blade, paint);
                canvas.DrawRect(16, 40, 32, 6, paint);
                canvas.DrawRect(29, 46, 6, 16, paint);
            }
            else
            {
                canvas.DrawCircle(32, 32, 28, paint);
                using var light = new SKPaint { Color = SKColors.White.WithAlpha(150), IsAntialias = true };
                canvas.DrawCircle(24, 22, 9, light);
            }
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
        return path;
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(20);
        }

        Dispatcher.UIThread.RunJobs();
        Assert.True(condition(), "Gave up waiting.");
    }

    private (MainWindowViewModel Vm, MainWindow Window) Start(string recentFile)
    {
        var vm = new MainWindowViewModel(_dialogs, new RecentProjects(recentFile));
        var window = new MainWindow { DataContext = vm };
        window.Show();
        return (vm, window);
    }

    private static async Task Stop(MainWindowViewModel vm, MainWindow window)
    {
        await vm.DisposeAsync();
        window.Close();
    }
}
