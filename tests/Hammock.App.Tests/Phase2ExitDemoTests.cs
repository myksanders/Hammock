using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Hammock.App.Resources;
using Hammock.App.ViewModels;
using Hammock.App.Views;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Art;
using Hammock.Services.Design;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>
/// The Phase 2 exit demo (docs/plans/phase-2.md, step 10), on the invented sheet of the Phase 1 demo: a card frame
/// drawn with the app's tools, bound to the card data, art linked by pattern and by hand, variants made with rules,
/// and the whole set exported and compared with approved pictures. Driven through the app's own screens and
/// commands, as the lead would use them. The art is drawn here in code.
/// </summary>
public sealed class Phase2ExitDemoTests : IDisposable
{
    private static readonly string Sheet = Path.Combine(AppContext.BaseDirectory, "TestData", "invented-sheet.csv");
    private static readonly string FontFolder = Path.Combine(AppContext.BaseDirectory, "Fonts");
    private readonly TempFolder _temp = new();
    private readonly FakeDialogs _dialogs = new();

    public void Dispose() => _temp.Dispose();

    private string ArtFolder => _temp.Sub("Wolves art");

    [AvaloniaFact]
    public async Task Draw_a_frame_bind_it_link_art_add_variants_and_export_the_set()
    {
        var recent = _temp.Sub("settings/recent.json");
        var (vm, window) = Start(recent);

        // 1. A project with the invented sheet's eight cards.
        _dialogs.Folders.Enqueue(_temp.Sub("Wolves"));
        _dialogs.Prompts.Enqueue("Wolves");
        await vm.NewProjectCommand.ExecuteAsync(null);
        _dialogs.Files.Enqueue(Sheet);
        _dialogs.Import = import =>
        {
            import.Rows.Single(r => r.Preview.StartsWith("TEST ROW", StringComparison.Ordinal)).Include = false;
            import.Columns.Single(c => c.Header == "Art").NewType = FieldType.Text; // art file names, not numbers
            return true;
        };
        await vm.ImportCsvCommand.ExecuteAsync(null);
        var p = vm.Project!;
        Assert.Equal(8, p.Grid.Rows.Count);

        // 2. Deck colours as swatches named like the deck, so a deck's name picks its colour.
        p.Session.Swatches.Add("Red", new CmykColour(0, 85, 80, 10));
        p.Session.Swatches.Add("Green", new CmykColour(70, 0, 90, 20));
        p.Session.Swatches.Add("Blue", new CmykColour(90, 45, 0, 10));

        // 3. Draw the frame: a border to the bleed, a panel, an art frame, a cost disc, a keyword gem and three text frames.
        vm.Mode = 1;
        var design = p.Design;
        _dialogs.Prompts.Enqueue("Wolves frame");
        await design.NewTemplateCommand.ExecuteAsync(null);
        _dialogs.FontFiles.Enqueue([.. Directory.GetFiles(FontFolder, "*.ttf").Order(StringComparer.Ordinal)]);
        await design.Text.AddFontCommand.ExecuteAsync(null);
        Dispatcher.UIThread.RunJobs();

        var border = Draw(design, DesignTool.Rectangle, -9, -9, 188, 259);
        Fill(design, "#000000");
        var panel = Draw(design, DesignTool.Rectangle, 9, 9, 170, 241);
        Fill(design, "#F4ECDC");
        design.Appearance.CornerRadius = "6";
        design.Appearance.CommitCornerRadius();
        Draw(design, DesignTool.ArtFrame, 15, 40, 164, 140);
        var disc = Draw(design, DesignTool.Ellipse, 143, 13, 165, 35);
        Fill(design, "#1A1A1A");
        var gem = Draw(design, DesignTool.Ellipse, 151, 224, 163, 236);
        Fill(design, "#E8B500");
        TextFrame(design, 15, 13, 140, 35, "{Card Name}", "Chakra Petch", "Bold", "13", TextAlignment.Left);
        var cost = TextFrame(design, 143, 13, 165, 35, "{Cost}", "Chakra Petch", "Bold", "12", TextAlignment.Centre, "#FFFFFF");
        TextFrame(design, 15, 146, 164, 222, "{Rules}", "IBM Plex Mono", "Regular", "8", TextAlignment.Left, top: true);
        Assert.Equal(8, design.Session!.Template.Layers.Count);

        // 4. Bind it: the border takes the deck's colour; the gem shows only on cards with keywords.
        design.SelectLayers([border]);
        Bind(design, BoundProperty.Fill, "DeckName");
        design.SelectLayers([gem]);
        ShowOnlyWhenNotEmpty(design, gem, "Keywords");

        // 5. Variants: spells get a cool panel; specials have no cost.
        _dialogs.RulesEditor = rules =>
        {
            AddRule(rules, "Spell", panel, ChangeKind.Fill, "#DCE6F0");
            AddRule(rules, "Special", disc, ChangeKind.Hide, null, also: cost);
            Assert.Equal(Wording.Format(Strings.Rules_MatchSummary, 2, 8), rules.MatchSummary);
            return Task.CompletedTask;
        };
        await design.ShowRulesCommand.ExecuteAsync(null);

        // 6. Art: found by the pattern in the art folder, one card linked by hand to art kept elsewhere, one missing.
        var palette = new Dictionary<string, SKColor>
        {
            ["101"] = new(0xC8, 0x3C, 0x28), ["102"] = new(0xF0, 0x8C, 0x1E), ["103"] = new(0x3C, 0x78, 0x32),
            ["104"] = new(0x64, 0xB4, 0x50), ["105"] = new(0x6E, 0x6E, 0x64), ["107"] = new(0x50, 0x78, 0xC8),
        };
        foreach (var (name, colour) in palette)
        {
            WriteArt(Path.Combine(ArtFolder, name + ".png"), colour);
        }

        var promo = WriteArt(_temp.Sub("Promos/Mirror promo.png"), new SKColor(0x9C, 0x5A, 0xC8));
        _dialogs.Folders.Enqueue(ArtFolder);
        _dialogs.ArtLinks = async links =>
        {
            await links.ChooseFolderCommand.ExecuteAsync(null);
            links.Pattern = "{Art}.png";
            links.CommitPattern();
            await links.LoadAsync();
            links.Selected = links.Rows.Single(r => r.Label == "Mirror");
            _dialogs.Files.Enqueue(promo);
            await links.LinkByHandCommand.ExecuteAsync(null);
            await Until(() => links.Rows.Count(r => r.Status == ArtStatus.Missing) == 1);
            Assert.Equal("Storm", links.Rows.Single(r => r.Status == ArtStatus.Missing).Label);
        };
        await p.ShowArtLinksCommand.ExecuteAsync(null);

        // 7. Close and reopen: everything was saved.
        var template = p.Document.Current.Templates.Values.Single();
        await Stop(vm, window);
        (vm, window) = Start(recent);
        await vm.OpenRecentCommand.ExecuteAsync(vm.Recent[0]);
        p = vm.Project!;
        Assert.Equal(template, p.Document.Current.Templates.Values.Single());
        Dispatcher.UIThread.RunJobs();

        // 8. The gallery draws every card; export the set and compare each card with its approved picture.
        await Until(() => p.Gallery.Items.All(i => i.Thumbnail is not null));
        var exported = _temp.Sub("Export");
        _dialogs.Folders.Enqueue(exported);
        string? result = null;
        _dialogs.Export = async export =>
        {
            await export.ChooseFolderCommand.ExecuteAsync(null);
            export.Dpi = "100";
            await export.ExportCommand.ExecuteAsync(null);
            result = export.Result;
        };
        await p.ShowExportCommand.ExecuteAsync(null);

        Assert.Equal(
            Wording.Format(Strings.Export_Done, Wording.Cards(8), exported) + "\n" + Wording.Format(Strings.Export_MissingPictures, "Storm"),
            result);
        foreach (var file in Directory.GetFiles(exported).Order(StringComparer.Ordinal))
        {
            using var image = SKImage.FromEncodedData(file);
            GoldenImage.Check("exit-demo-" + Path.GetFileNameWithoutExtension(file).ToLowerInvariant(), image);
        }

        Assert.Equal(8, Directory.GetFiles(exported).Length);
        await Stop(vm, window);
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
        TextAlignment alignment, string? colour = null, bool top = false)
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

    private static void ShowOnlyWhenNotEmpty(DesignViewModel design, LayerId layer, string field)
    {
        var id = design.Owner.Document.Current.Schema.FindByName(field)!.Id;
        design.Owner.Session.Templates.ShowWhen(design.Session!.TemplateId, layer, Condition.Where(new Clause(id, Test.IsNotEmpty, [])));
        Dispatcher.UIThread.RunJobs();
    }

    private void Bind(DesignViewModel design, BoundProperty property, string field)
    {
        if (property == BoundProperty.Fill)
        {
            // Colour by field, in the fill's colour picker.
            _dialogs.Colour = picker =>
            {
                picker.ByField = true;
                picker.ChosenField = picker.FieldChoices.Single(f => f.Label == field);
                return true;
            };
            design.Appearance.PickFillCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        }
        else
        {
            design.Bindings.Bind(property, design.Owner.Document.Current.Schema.FindByName(field)!.Id);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static void AddRule(RulesEditorViewModel rules, string type, LayerId layer, ChangeKind kind, string? value, LayerId? also = null)
    {
        rules.AddRuleCommand.Execute(null);
        rules.AddConditionCommand.Execute(null);
        var clause = rules.Clauses[0];
        clause.ChosenField = clause.Fields.Single(f => f.Label == "Type");
        clause = rules.Clauses[0];
        clause.Test = clause.Tests.Single(t => t.Test == Test.Is);
        clause = rules.Clauses[0];
        clause.Value = type;

        rules.AddChangeCommand.Execute(null);
        var change = rules.Changes[0];
        change.Layer = change.Layers.Single(l => l.Id == layer);
        change = rules.Changes[0];
        change.Kind = change.Kinds.Single(k => k.Kind == kind);
        if (value is not null)
        {
            change = rules.Changes[0];
            change.Text = value;
            change.CommitText();
        }

        if (also is { } hidden)
        {
            rules.AddChangeCommand.Execute(null);
            change = rules.Changes[1];
            change.Layer = change.Layers.Single(l => l.Id == hidden);
            change = rules.Changes[1];
            change.Kind = change.Kinds.Single(k => k.Kind == ChangeKind.Hide);
        }

        Assert.Null(rules.Problem);
    }

    // Card art drawn in code: a sky of the card's colour, a sun and hills, so a misplaced crop shows.
    private static string WriteArt(string path, SKColor colour)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var bitmap = new SKBitmap(600, 400);
        using (var canvas = new SKCanvas(bitmap))
        {
            using var sky = new SKPaint { Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, 400), [SKColors.White, colour], SKShaderTileMode.Clamp) };
            canvas.DrawRect(0, 0, 600, 400, sky);
            using var sun = new SKPaint { Color = new SKColor(0xFF, 0xE0, 0x80), IsAntialias = true };
            canvas.DrawCircle(450, 120, 60, sun);
            using var hill = new SKPaint { Color = colour.WithAlpha(255), IsAntialias = true };
            using var shape = new SKPath();
            shape.MoveTo(0, 400);
            shape.CubicTo(150, 220, 300, 260, 600, 300);
            shape.LineTo(600, 400);
            shape.Close();
            canvas.DrawPath(shape, hill);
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
