namespace Hammock.Persistence.Tests;

/// <summary>The recipe file format (ADR 0045), held to its golden file as project formats are.</summary>
public sealed class RecipeFileTests
{
    private static readonly string GoldenFile = Path.Combine(AppContext.BaseDirectory, "TestData", "recipe-v1" + RecipeFile.Extension);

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
}
