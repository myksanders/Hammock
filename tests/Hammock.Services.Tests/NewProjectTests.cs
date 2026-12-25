using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Layouts;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests;

/// <summary>What the New project window rests on (ADR 0057): where a project goes, colours to begin with, and the example.</summary>
public sealed class NewProjectTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    // --- The folder ---

    [Fact]
    public void A_project_gets_a_folder_with_its_name_and_a_number_when_that_is_taken()
    {
        var parent = _temp.Sub("Hammock");
        Assert.Equal(Path.Combine(parent, "Sky fall"), ProjectPlace.Inside(parent, " Sky fall "));

        Directory.CreateDirectory(Path.Combine(parent, "Sky fall"));
        Assert.Equal(Path.Combine(parent, "Sky fall"), ProjectPlace.Inside(parent, "Sky fall"));

        File.WriteAllText(Path.Combine(parent, "Sky fall", "notes.txt"), "mine");
        Assert.Equal(Path.Combine(parent, "Sky fall 2"), ProjectPlace.Inside(parent, "Sky fall"));
    }

    [Fact]
    public void A_name_no_folder_can_have_still_finds_one_inside_the_parent()
    {
        var parent = _temp.Sub("Hammock");
        foreach (var name in new[] { "../../elsewhere", "a/b", "..", "v1.0: what?", "" })
        {
            Assert.Equal(parent, Path.GetDirectoryName(ProjectPlace.Inside(parent, name)));
        }
    }

    [Fact]
    public void An_empty_folder_chosen_for_the_project_is_used_as_it_is_and_one_with_things_in_it_gets_a_folder_inside()
    {
        var chosen = _temp.Sub("chosen");
        Directory.CreateDirectory(chosen);
        Assert.Equal(chosen, ProjectPlace.For(chosen, "Skyfall"));

        File.WriteAllText(Path.Combine(chosen, "photo.txt"), "mine");
        Assert.Equal(Path.Combine(chosen, "Skyfall"), ProjectPlace.For(chosen, "Skyfall"));
    }

    // --- Colours ---

    [Fact]
    public void Choices_that_name_something_coloured_get_that_colour_and_the_others_what_is_left()
    {
        var made = ChoiceColours.Missing([FieldDef.Create("Element", FieldType.Choice, "Clockwork", "Deep Water", "FIRE")], []);

        Assert.Equal(["Clockwork", "Deep Water", "FIRE"], made.Select(s => s.Name));
        Assert.Equal(RgbColour.FromHex("#1E6274"), made[1].Colour);
        Assert.Equal(RgbColour.FromHex("#B5402B"), made[2].Colour);
        Assert.Equal(3, made.Select(s => s.Colour).Distinct().Count());
    }

    [Fact]
    public void A_choice_with_a_swatch_keeps_it_and_too_many_choices_get_none()
    {
        var mine = Swatch.Create("fire", RgbColour.FromHex("#1E6274"));
        var made = ChoiceColours.Missing([FieldDef.Create("Element", FieldType.Choice, "Fire", "Water")], [mine]);
        Assert.Equal(["Water"], made.Select(s => s.Name));
        Assert.NotEqual(mine.Colour, made[0].Colour);

        string[] many = [.. Enumerable.Range(1, ChoiceColours.Most + 1).Select(n => $"Tribe {n}")];
        Assert.Empty(ChoiceColours.Missing([FieldDef.Create("Tribe", FieldType.Choice, many)], []));
        Assert.Equal(ChoiceColours.Most, ChoiceColours.Missing([FieldDef.Create("Tribe", FieldType.Choice, many[..^1])], []).Count);
    }

    // --- Matching a new game ---

    [Fact]
    public void In_a_new_game_the_chosen_name_wins_and_the_frame_takes_its_colour_from_the_type()
    {
        var layout = Example().Project is var p && p.Templates.Values.Single(t => t.Name == "Classic") is var classic
            ? StartingLayout.Make(p, classic.Id, "Classic", [], _ => null) : throw new InvalidOperationException();
        var number = FieldDef.Create("Title", FieldType.Text);
        var creature = FieldDef.Create("Creature", FieldType.Text);
        var stage = FieldDef.Create("Stage", FieldType.Choice, "Young", "Old");
        var kind = FieldDef.Create("Kind", FieldType.Choice, "Unit", "Spell");
        var schema = new Schema([number, creature, stage, kind]);

        var matches = FieldMatching.SuggestForNew(layout, schema, creature.Id).ToDictionary(m => m.Field.Name);
        Assert.Equal(creature.Id, matches["Name"].To);
        Assert.Equal(kind.Id, matches["Type"].To);
        Assert.Equal(kind.Id, matches["Realm"].To);
        Assert.Equal(MatchKind.LeftOut, matches["Cost"].Kind);

        // An open project isn't recoloured without being asked.
        Assert.Equal(MatchKind.LeftOut, FieldMatching.Suggest(layout, schema).Single(m => m.Field.Name == "Realm").Kind);
    }

    // --- The example ---

    [Fact]
    public async Task The_example_becomes_a_project_with_its_fonts_and_every_cards_art()
    {
        var folder = _temp.Sub("example");
        await using (var session = Example().Create(folder, " Ten cards "))
        {
            Assert.Equal("Ten cards", session.Document.Current.Name);
            Assert.Equal("Core", session.Document.Current.Sets.Single().Name);
        }

        await using var opened = ProjectSession.Open(folder);
        var project = opened.Document.Current;
        Assert.Equal(10, project.Cards.Count);
        Assert.Equal(5, project.Cards.Values.Select(c => project.Sets[0].TemplateFor(c)).Distinct().Count());
        Assert.Equal(Path.Combine(folder, ExampleGame.ArtFolder), project.Art.Folder);
        Assert.All(project.Cards.Values, c => Assert.True(File.Exists(Path.Combine(project.Art.Folder!, ((TextValue)c.Get(project.Schema.FindByName("Name")!.Id)!).Text + ".jpg"))));
        Assert.NotEmpty(opened.Fonts.Files());
    }

    private static ExampleGame Example()
    {
        var layouts = Path.Combine(Repo.Root, "layouts");
        var files = Read(Path.Combine(layouts, "project"), "").Concat(Read(Path.Combine(layouts, "art"), ExampleGame.ArtFolder + "/"));
        return new ExampleGame(files.ToDictionary(StringComparer.Ordinal), "Core");
    }

    private static IEnumerable<KeyValuePair<string, byte[]>> Read(string folder, string prefix) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => KeyValuePair.Create(prefix + Path.GetRelativePath(folder, f).Replace('\\', '/'), File.ReadAllBytes(f)));
}
