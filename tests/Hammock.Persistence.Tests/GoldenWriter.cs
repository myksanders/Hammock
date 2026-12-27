namespace Hammock.Persistence.Tests;

/// <summary>
/// Writes the golden files of the current format. TestData/format-v1 to format-v19 were written the same way by
/// the Hammocks that wrote those formats; this Hammock can't write them any more, and doesn't need to.
/// </summary>
public sealed class GoldenWriter
{
    /// <summary>
    /// Writes TestData/format-v20 from <see cref="Golden.Project"/>. Run by hand, only when introducing the
    /// format; afterwards the files are the reference and must not change.
    /// </summary>
    [Fact(Explicit = true)]
    public void Write_the_golden_format_v20_files()
    {
        var target = Path.Combine(Repo.Root, "tests", "Hammock.Persistence.Tests", "TestData", "format-v20");
        Assert.False(Directory.Exists(target), "The golden files already exist; they must not be regenerated.");

        ProjectFolder.Create(target, Golden.Project());
    }

    /// <summary>Writes TestData/recipe-v1 from <see cref="Golden.Recipe"/>: by hand, once; afterwards it is the reference.</summary>
    [Fact(Explicit = true)]
    public void Write_the_golden_recipe_v1_file()
    {
        var target = Path.Combine(Repo.Root, "tests", "Hammock.Persistence.Tests", "TestData", "recipe-v1" + RecipeFile.Extension);
        Assert.False(File.Exists(target), "The golden recipe already exists; it must not be regenerated.");

        File.WriteAllBytes(target, RecipeFile.Write(Golden.Recipe()));
    }

    /// <summary>Writes TestData/recipe-v2 from <see cref="Golden.RecipeV2"/>: by hand, once; afterwards it is the reference.</summary>
    [Fact(Explicit = true)]
    public void Write_the_golden_recipe_v2_file()
    {
        var target = Path.Combine(Repo.Root, "tests", "Hammock.Persistence.Tests", "TestData", "recipe-v2" + RecipeFile.Extension);
        Assert.False(File.Exists(target), "The golden recipe already exists; it must not be regenerated.");

        File.WriteAllBytes(target, RecipeFile.Write(Golden.RecipeV2()));
    }

    /// <summary>Writes TestData/recipe-v3 from <see cref="Golden.RecipeV3"/>: by hand, once; afterwards it is the reference.</summary>
    [Fact(Explicit = true)]
    public void Write_the_golden_recipe_v3_file()
    {
        var target = Path.Combine(Repo.Root, "tests", "Hammock.Persistence.Tests", "TestData", "recipe-v3" + RecipeFile.Extension);
        Assert.False(File.Exists(target), "The golden recipe already exists; it must not be regenerated.");

        File.WriteAllBytes(target, RecipeFile.Write(Golden.RecipeV3()));
    }

    private static class Repo
    {
        public static string Root
        {
            get
            {
                var dir = new DirectoryInfo(AppContext.BaseDirectory);
                while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "global.json")))
                {
                    dir = dir.Parent;
                }

                return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
            }
        }
    }
}
