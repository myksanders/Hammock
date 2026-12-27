namespace Hammock.Persistence.Tests;

/// <summary>The recipe file format (ADR 0045), held to its golden file as project formats are.</summary>
public sealed class RecipeFileTests
{
    private static readonly string GoldenFile = Path.Combine(AppContext.BaseDirectory, "TestData", "recipe-v1" + RecipeFile.Extension);
    private static readonly string GoldenFileV2 = Path.Combine(AppContext.BaseDirectory, "TestData", "recipe-v2" + RecipeFile.Extension);

    private static readonly string GoldenFileV3 = Path.Combine(AppContext.BaseDirectory, "TestData", "recipe-v3" + RecipeFile.Extension);

    [Fact]
    public void The_golden_recipe_file_reads_as_the_reference_recipe()
    {
        var read = RecipeFile.Read(File.ReadAllBytes(GoldenFile), "recipe-v1");
        var golden = Golden.Recipe();

        Assert.Equal(golden.Name, read.Name);
        Assert.Equal(golden.Note, read.Note);
        Assert.Equal(golden.Swatches, read.Swatches);
        Assert.Equal(golden.Fields, read.Fields);
        Assert.Equal(golden.Graph, read.Graph);
    }

    [Fact]
    public void The_reference_recipe_writes_exactly_the_golden_file() =>
        Assert.Equal(File.ReadAllText(GoldenFile), System.Text.Encoding.UTF8.GetString(RecipeFile.Write(Golden.Recipe())));

    [Fact]
    public void The_golden_format_2_recipe_reads_with_the_settings_its_group_gives_itself()
    {
        var read = RecipeFile.Read(File.ReadAllBytes(GoldenFileV2), "recipe-v2");
        var golden = Golden.RecipeV2();

        Assert.Equal(golden.Graph, read.Graph);
        Assert.Equal(golden.Settings, read.Settings);
        Assert.Equal(golden.Swatches, read.Swatches);
    }

    [Fact]
    public void A_recipe_with_group_settings_writes_exactly_the_format_2_golden_file_and_one_without_stays_format_1()
    {
        Assert.Equal(File.ReadAllText(GoldenFileV2), System.Text.Encoding.UTF8.GetString(RecipeFile.Write(Golden.RecipeV2())));
        Assert.Contains("\"hammockRecipe\": 2", File.ReadAllText(GoldenFileV2), StringComparison.Ordinal);
        Assert.Contains("\"hammockRecipe\": 1", File.ReadAllText(GoldenFile), StringComparison.Ordinal);
    }

    [Fact]
    public void A_recipe_with_a_row_of_colours_and_a_picture_reads_from_and_writes_the_format_3_golden_file()
    {
        var read = RecipeFile.Read(File.ReadAllBytes(GoldenFileV3), "recipe-v3");
        var golden = Golden.RecipeV3();

        Assert.Equal(golden.Graph, read.Graph);
        Assert.Equal(golden.Swatches, read.Swatches);
        Assert.Equal(File.ReadAllText(GoldenFileV3), System.Text.Encoding.UTF8.GetString(RecipeFile.Write(golden)));
        Assert.Contains("\"hammockRecipe\": 3", File.ReadAllText(GoldenFileV3), StringComparison.Ordinal);
    }

    [Fact]
    public void A_recipe_whose_picture_leads_out_of_the_project_is_refused()
    {
        var text = File.ReadAllText(GoldenFileV3).Replace("paper.png", "../../secret.png", StringComparison.Ordinal);

        var refused = Assert.Throws<ProjectLoadException>(() => RecipeFile.Read(System.Text.Encoding.UTF8.GetBytes(text), "bad"));
        Assert.Equal(LoadProblem.BreaksRules, refused.Problem);
    }

    [Fact]
    public void A_recipe_whose_group_sets_an_input_it_does_not_have_is_refused()
    {
        // The group's settings come first in "group", before its ports: rename the setting, not the port.
        var text = File.ReadAllText(GoldenFileV2);
        var at = text.IndexOf("\"Softness\"", StringComparison.Ordinal);
        text = string.Concat(text.AsSpan(0, at), "\"Hardness\"", text.AsSpan(at + "\"Softness\"".Length));

        var refused = Assert.Throws<ProjectLoadException>(() => RecipeFile.Read(System.Text.Encoding.UTF8.GetBytes(text), "bad"));
        Assert.Equal(LoadProblem.BreaksRules, refused.Problem);
        Assert.Contains(refused.Details, d => d.Contains("Hardness", StringComparison.Ordinal));
    }
}
