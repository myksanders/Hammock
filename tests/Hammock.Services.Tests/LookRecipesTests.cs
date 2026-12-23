using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Persistence;
using Hammock.Services.Looks;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests;

/// <summary>Look recipes leaving one project and fitting into another (ADR 0045).</summary>
public sealed class LookRecipesTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly Swatch _ink = Swatch.Create("Ink", RgbColour.FromHex("#202040"));
    private readonly FieldDef _cost = FieldDef.Create("Cost", FieldType.Number);

    public void Dispose() => _temp.Dispose();

    private Project Mine => Project.Create("Mine", "Core") with { Swatches = [_ink], Schema = new Schema([_cost]) };

    // Fill (Ink) and a card field (Cost), wired: fill → out of the group, as a look's graph would hold them.
    private (LookGraph Graph, NodeId Fill, NodeId Field) Graph()
    {
        var fill = new LookNode(NodeId.New(), "picture.fill", new PanelPoint(0, 0), [new NodeSetting("Colour", new ColourSetting(new SwatchColour(_ink.Id)))]);
        var field = new LookNode(NodeId.New(), "card.field", new PanelPoint(0, 100), [new NodeSetting("Field", new FieldSetting(_cost.Id))]);
        var input = new LookNode(NodeId.New(), "layer.in", new PanelPoint(-200, 0));
        var output = new LookNode(NodeId.New(), "look.out", new PanelPoint(200, 0));
        var graph = new LookGraph([input, fill, field, output], [new LookLink(input.Id, "Picture", fill.Id, "Picture"), new LookLink(fill.Id, "Picture", output.Id, "Look")]);
        return (graph, fill.Id, field.Id);
    }

    [Fact]
    public void A_recipe_of_several_nodes_is_their_group_carrying_the_swatches_and_fields_they_use()
    {
        var (graph, fill, field) = Graph();

        var recipe = LookRecipes.Make(Mine, graph, [fill, field], " Ink wash ");

        Assert.Equal("Ink wash", recipe.Name);
        Assert.Equal(_ink, Assert.Single(recipe.Swatches));
        Assert.Equal(new RecipeField(_cost.Id, "Cost", FieldType.Number), Assert.Single(recipe.Fields));
        Assert.Contains(recipe.Graph.Ports, p => p.Direction == PortDirection.Input && p.Type == PortType.Picture);
        Assert.Contains(recipe.Graph.Ports, p => p.Direction == PortDirection.Output && p.Type == PortType.Picture);
        Assert.Empty(recipe.Problems());
    }

    [Fact]
    public void A_single_group_is_kept_as_it_is_under_its_own_name_unless_renamed()
    {
        var (graph, fill, field) = Graph();
        var (grouped, group) = graph.Group([fill, field], "Wash", _ => PortType.Picture);

        Assert.Equal("Wash", LookRecipes.Make(Mine, grouped, [group], null).Name);
        Assert.Equal("Other", LookRecipes.Make(Mine, grouped, [group], "Other").Name);
        Assert.Throws<InvalidEditException>(() => LookRecipes.Make(Mine, grouped, [], "Nothing"));
        Assert.Throws<InvalidEditException>(() => LookRecipes.Make(Mine, grouped, [group], "  "));
    }

    [Fact]
    public void Fitting_a_recipe_uses_swatches_and_fields_of_the_same_name_there()
    {
        var (graph, fill, field) = Graph();
        var recipe = LookRecipes.Make(Mine, graph, [fill, field], "Wash");
        var theirInk = Swatch.Create("ink", RgbColour.White);
        var theirCost = FieldDef.Create("COST", FieldType.Number);
        var theirs = Project.Create("Theirs", "Core") with { Swatches = [theirInk], Schema = new Schema([theirCost]) };

        var node = LookRecipes.Fit(theirs, recipe, new PanelPoint(5, 6));

        var values = node.Inner!.AllNodes().SelectMany(n => n.Settings).Select(s => s.Value).ToList();
        Assert.Contains(new ColourSetting(new SwatchColour(theirInk.Id)), values);
        Assert.Contains(new FieldSetting(theirCost.Id), values);
        Assert.Equal("Wash", node.Label);
        Assert.Equal(new PanelPoint(5, 6), node.Position);
    }

    [Fact]
    public void Without_a_match_a_swatch_becomes_its_colour_and_a_field_setting_is_cleared()
    {
        var (graph, fill, field) = Graph();
        var recipe = LookRecipes.Make(Mine, graph, [fill, field], "Wash");

        var node = LookRecipes.Fit(Project.Create("Empty", "Core"), recipe, new PanelPoint(0, 0));

        var values = node.Inner!.AllNodes().SelectMany(n => n.Settings).Select(s => s.Value).ToList();
        Assert.Contains(new ColourSetting(_ink.Colour), values);
        Assert.DoesNotContain(values, v => v is FieldSetting);
        Assert.DoesNotContain(values, v => v is ColourSetting { Colour: SwatchColour });
    }

    [Fact]
    public void A_group_kept_as_a_recipe_keeps_the_settings_it_gives_itself_and_brings_them_back_fitted()
    {
        var recipe = BuiltInRecipes.All.Single(r => r.Key == BuiltInRecipes.DropShadow).Recipe;
        var group = recipe.AsGroup(default);
        group = group with { Settings = [.. group.Settings.Where(s => s.Name != "Colour"), new NodeSetting("Colour", new ColourSetting(new SwatchColour(_ink.Id))), new NodeSetting("Gone", new NumberSetting(1))] };
        var graph = new LookGraph([group], []);

        var kept = LookRecipes.Make(Mine, graph, [group.Id], "Ink shadow");

        Assert.Empty(kept.Problems());
        Assert.Equal(_ink, Assert.Single(kept.Swatches));
        Assert.Contains(new NodeSetting("Colour", new ColourSetting(new SwatchColour(_ink.Id))), kept.Settings);
        Assert.DoesNotContain(kept.Settings, s => s.Name == "Gone"); // Not an input of the group: nothing to keep.

        var theirInk = Swatch.Create("Ink", RgbColour.White);
        var fitted = LookRecipes.Fit(Project.Create("Theirs", "Core") with { Swatches = [theirInk] }, kept, default);
        Assert.Equal(new ColourSetting(new SwatchColour(theirInk.Id)), fitted.SettingOf("Colour"));
        Assert.Equal(new NumberSetting(75), fitted.SettingOf("Opacity"));
    }

    [Fact]
    public void A_recipe_file_reads_back_as_it_was_written()
    {
        var (graph, fill, field) = Graph();
        var recipe = LookRecipes.Make(Mine, graph, [fill, field], "Wash") with { Note = "A soft wash — try it on titles." };

        var read = RecipeFile.Read(RecipeFile.Write(recipe), "wash.hammock-recipe");

        Assert.Equal(recipe.Name, read.Name);
        Assert.Equal(recipe.Note, read.Note);
        Assert.Equal(recipe.Swatches, read.Swatches);
        Assert.Equal(recipe.Fields, read.Fields);
        Assert.Equal(recipe.Graph, read.Graph);
    }

    [Fact]
    public void The_library_keeps_lists_replaces_and_removes_recipes_in_its_folder()
    {
        var (graph, fill, field) = Graph();
        var library = new RecipeLibrary(_temp.Sub("recipes"));
        Assert.Empty(library.List());

        var saved = library.Save(LookRecipes.Make(Mine, graph, [fill], "Wash: soft/blue"));
        library.Save(LookRecipes.Make(Mine, graph, [field], "Another"));
        var replaced = library.Save(LookRecipes.Make(Mine, graph, [fill, field], "wash: SOFT/blue"));

        Assert.Equal(["Another", "wash: SOFT/blue"], library.List().Select(r => r.Recipe.Name));
        Assert.Equal(saved.File, replaced.File);
        Assert.Equal("Wash- soft-blue" + RecipeFile.Extension, Path.GetFileName(saved.File));

        library.Remove(library.Find("another")!);
        Assert.Equal(["wash: SOFT/blue"], library.List().Select(r => r.Recipe.Name));
    }

    [Fact]
    public void A_file_in_the_library_that_does_not_read_is_counted_and_left_alone()
    {
        var folder = _temp.Sub("recipes");
        Directory.CreateDirectory(folder);
        var broken = Path.Combine(folder, "broken" + RecipeFile.Extension);
        File.WriteAllText(broken, "{ not json");
        var library = new RecipeLibrary(folder);

        Assert.Empty(library.List());
        Assert.Equal(1, library.Unreadable);
        Assert.True(File.Exists(broken));
    }

    [Theory]
    [InlineData("{\"hammockRecipe\": 3, \"name\": \"From the future\", \"group\": {\"nodes\": [], \"links\": []}}", LoadProblem.NewerFormat)]
    [InlineData("{\"name\": \"No version\", \"group\": {\"nodes\": [], \"links\": []}}", LoadProblem.NotAProject)]
    [InlineData("[1, 2, 3]", LoadProblem.Corrupt)]
    [InlineData("{\"hammockRecipe\": 1, \"name\": \"No group\"}", LoadProblem.Corrupt)]
    [InlineData("{\"hammockRecipe\": 1, \"name\": \"Twice\", \"group\": {\"nodes\": [" +
        "{\"id\": \"0000000000000000000000000000000a\", \"kind\": \"picture.blur\", \"at\": [0, 0]}," +
        "{\"id\": \"0000000000000000000000000000000a\", \"kind\": \"picture.blur\", \"at\": [0, 0]}], \"links\": []}}", LoadProblem.BreaksRules)]
    [InlineData("{\"hammockRecipe\": 1, \"name\": \"Stray swatch\", \"group\": {\"nodes\": [" +
        "{\"id\": \"0000000000000000000000000000000a\", \"kind\": \"picture.fill\", \"at\": [0, 0], " +
        "\"settings\": [{\"name\": \"Colour\", \"colour\": {\"swatch\": \"0000000000000000000000000000000b\"}}]}], \"links\": []}}", LoadProblem.BreaksRules)]
    public void A_file_that_is_not_a_readable_recipe_is_refused_with_why(string json, LoadProblem problem)
    {
        var e = Assert.Throws<ProjectLoadException>(() => RecipeFile.Read(System.Text.Encoding.UTF8.GetBytes(json), "shared.hammock-recipe"));
        Assert.Equal(problem, e.Problem);
    }

    [Fact]
    public void A_file_too_large_to_be_a_recipe_is_refused_before_it_is_read()
    {
        var e = Assert.Throws<ProjectLoadException>(() => RecipeFile.Read(new byte[RecipeFile.MaxBytes + 1], "huge.hammock-recipe"));
        Assert.Equal(LoadProblem.Corrupt, e.Problem);
    }

    [Fact]
    public void A_node_kind_this_Hammock_does_not_know_survives_a_recipe_file()
    {
        var future = new LookNode(NodeId.New(), "picture.from-the-future", new PanelPoint(0, 0), [new NodeSetting("Glow", new NumberSetting(3))]);
        var recipe = new LookRecipe("Future", new LookGraph([future], []));

        Assert.Equal(recipe.Graph, RecipeFile.Read(RecipeFile.Write(recipe), "future.hammock-recipe").Graph);
    }
}
