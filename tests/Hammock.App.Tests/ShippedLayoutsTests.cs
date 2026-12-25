using Avalonia.Headless.XUnit;
using Hammock.App.Drawing;
using Hammock.App.ViewModels;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Persistence;
using Hammock.Services.Layouts;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;
using Hammock.Text;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>
/// The starting layouts that come with Hammock (ADR 0056): that the files in the app are the ones designed in
/// <c>layouts/project</c>, and that each draws as approved, on cards of its own size and of another.
/// </summary>
public sealed class ShippedLayoutsTests : IDisposable
{
    private static readonly string Layouts = Path.Combine(Repo.Root, "layouts");
    private readonly TempFolder _temp = new();

    public static TheoryData<string> Files => [.. ShippedLayouts.Files];

    public void Dispose() => _temp.Dispose();

    /// <summary>
    /// After the layouts are changed in Hammock, running the tests with HAMMOCK_PACK_LAYOUTS=1 packs them again
    /// (layouts/README.md).
    /// </summary>
    [AvaloniaTheory]
    [MemberData(nameof(Files))]
    public void The_layout_in_the_app_is_the_one_designed_in_the_layouts_project(string file)
    {
        var designed = Pack(file);
        var packed = Path.Combine(Layouts, "packed", file + LayoutLibrary.Extension);
        if (Environment.GetEnvironmentVariable("HAMMOCK_PACK_LAYOUTS") == "1")
        {
            File.WriteAllBytes(packed, designed.Write());
            return;
        }

        // What is inside, not the archive's bytes: another system may squeeze it differently.
        var shipped = StartingLayout.Read(File.ReadAllBytes(packed));
        Assert.Equal(designed.Name, shipped.Name);
        Assert.Equal(designed.Front, shipped.Front);
        Assert.Equal(designed.Fields, shipped.Fields);
        Assert.Equal(designed.Project.Swatches, shipped.Project.Swatches);
        Assert.Equal(designed.Sample!.Values.OrderBy(v => v.Key), shipped.Sample!.Values.OrderBy(v => v.Key));
        Assert.Equal(designed.Files.Keys.Order(StringComparer.Ordinal), shipped.Files.Keys.Order(StringComparer.Ordinal));
        Assert.All(designed.Files, f => Assert.Equal(f.Value, shipped.Files[f.Key]));
    }

    [AvaloniaFact]
    public void Every_layout_in_the_app_carries_its_fonts_and_their_licences()
    {
        Assert.Equal(["Classic", "Full art", "Unit", "Saga", "Sideways"], ShippedLayouts.Read().Select(b => StartingLayout.Read(b).Name));
        var licences = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "licenses", "layout-fonts")).Select(Path.GetFileNameWithoutExtension).ToHashSet();
        foreach (var layout in ShippedLayouts.Read().Select(StartingLayout.Read))
        {
            using var fonts = new FontLibrary([], layout.Files.Where(f => f.Key.StartsWith("fonts/", StringComparison.Ordinal)));
            Assert.Empty(fonts.UnreadableFiles);
            Assert.All(LayoutUses.FontFamilies(layout.Front), family =>
            {
                Assert.NotEmpty(fonts.FilesOf(family));
                Assert.Contains(string.Concat(family.Where(char.IsLetter)).ToLowerInvariant(), licences);
            });
        }
    }

    [AvaloniaTheory]
    [MemberData(nameof(Files))]
    public async Task Each_layout_looks_as_approved(string file) => await CheckAsync(file, PhysicalSize.Cards.Poker, "layout-" + file);

    [AvaloniaTheory]
    [MemberData(nameof(Files))]
    public async Task On_tarot_cards_each_layout_is_fitted_as_approved(string file) => await CheckAsync(file, PhysicalSize.Cards.Tarot, $"layout-{file}-tarot");

    /// <summary>A game with other names for things, and fields the layouts don't know: every layout still makes a card.</summary>
    [AvaloniaTheory]
    [MemberData(nameof(Files))]
    public void Each_layout_fits_a_game_with_other_fields_and_one_with_hardly_any(string file)
    {
        var layout = StartingLayout.Read(File.ReadAllBytes(Path.Combine(Layouts, "packed", file + LayoutLibrary.Extension)));
        FieldDef[] fields =
        [
            FieldDef.Create("Card Name", FieldType.Text), FieldDef.Create("Mana", FieldType.Text), FieldDef.Create("Element", FieldType.Choice, "Fire", "Water"),
            FieldDef.Create("Ability", FieldType.MultilineText), FieldDef.Create("ATK", FieldType.Number), FieldDef.Create("HP", FieldType.Number),
        ];

        var other = Fit(layout, new Schema([.. fields]));
        var names = LayoutUses.Fields(other).Select(f => fields.Single(d => d.Id == f).Name).ToHashSet();
        Assert.Contains("Card Name", names);
        Assert.Contains("Mana", names);
        Assert.Contains("Element", names);

        var bare = Fit(layout, new Schema([fields[0]]));
        Assert.Equal([fields[0].Id], LayoutUses.Fields(bare));
        Assert.DoesNotContain(bare.AllLayers(), l => l.Name.StartsWith("Cost", StringComparison.Ordinal) || l.Name.StartsWith("Pennant", StringComparison.Ordinal));
        Assert.Contains(bare.AllLayers(), l => l is ArtFrameLayer);
    }

    private static Template Fit(StartingLayout layout, Schema schema)
    {
        var project = Project.Create("Game", "Core") with { Schema = schema };
        return LayoutFit.Fit(project, project.Sets[0], layout, FieldMatching.Suggest(layout, schema), layout.Name).Front;
    }

    // Makes a new project, adds the layout as the New template window does, with its sample card, and compares the exported card.
    private async Task CheckAsync(string file, PhysicalSize size, string golden)
    {
        var layout = StartingLayout.Read(File.ReadAllBytes(Path.Combine(Layouts, "packed", file + LayoutLibrary.Extension)));
        var session = ProjectSession.Create(_temp.Sub("game"), "Game", "Core");
        await using var project = new ProjectViewModel(session, new FakeDialogs(), Assert.Fail);
        var set = session.Document.Current.Sets[0].Id;
        session.Commands.ChangeCardSize(set, size);
        var matches = FieldMatching.Suggest(layout, session.Document.Current.Schema);
        var sample = LayoutFit.Fit(session.Document.Current, session.Document.Current.Sets[0], layout, matches, layout.Name);
        var added = session.AddLayout(set, layout, matches, layout.Name);
        project.Typesetter.Reload();

        // The sample card read through the project's new fields, which have the layout's names.
        var card = Card.Create(set);
        foreach (var (field, value) in sample.Sample(layout, set)!.Values)
        {
            card = card.With(session.Document.Current.Schema.FindByName(sample.Fields.Single(f => f.Id == field).Name)!.Id, value);
        }

        var art = _temp.Sub(Path.GetFileName(layout.SampleArt!));
        await File.WriteAllBytesAsync(art, layout.Files[layout.SampleArt!], TestContext.Current.CancellationToken);
        session.Document.Edit("Test", t => t.AddCard(card with { Art = new CardArt(new ArtFile(art, InArtFolder: false)) }));
        Assert.Equal(added.Template, session.Document.Current.Sets[0].Template);

        var result = await SetExporter.ExportAsync(project, [session.Document.Current.Cards[card.Id]], ["card.png"], new ExportOptions(_temp.Sub("out"), 150, WithBleed: true), cancel: TestContext.Current.CancellationToken);

        Assert.Equal((1, 0, 0), (result.Written, result.FontsMissing.Count, result.MissingPictures.Count));
        using var data = SKData.Create(Path.Combine(_temp.Sub("out"), "card.png"));
        using var image = SKImage.FromEncodedData(data);
        GoldenImage.Check(golden, image);
    }

    // The layout as layouts/project has it now, with the first of the sample cards drawn with it.
    private static StartingLayout Pack(string file)
    {
        var folder = Path.Combine(Layouts, "project");
        var (project, _) = ProjectReader.Decode(ProjectReader.ReadFiles(folder), ProjectFormat.Migrations);
        var front = project.Templates.Values.Single(t => t.Name.Replace(' ', '-').Equals(file, StringComparison.OrdinalIgnoreCase));
        var sample = project.Cards.Values.First(c => project.FindSet(c.Set)!.TemplateFor(c) == front.Id);
        var name = ((TextValue)sample.Get(project.Schema.FindByName("Name")!.Id)!).Text;
        using var fonts = new FontLibrary(new ProjectFonts(folder).Files());
        return StartingLayout.Make(
            project, front.Id, front.Name,
            LayoutUses.FontFamilies(front).SelectMany(fonts.FilesOf).Select(f => KeyValuePair.Create(Path.GetFileName(f), File.ReadAllBytes(f))),
            asset => File.ReadAllBytes(Path.Combine(folder, "assets", asset)),
            sample, KeyValuePair.Create(name + ".jpg", File.ReadAllBytes(Path.Combine(Layouts, "art", name + ".jpg"))));
    }
}
