namespace Hammock.Persistence.Tests;

/// <summary>
/// Writes the golden files of the current format. TestData/format-v1 to format-v12 were written the same way by
/// the Hammocks that wrote those formats; this Hammock can't write them any more, and doesn't need to.
/// </summary>
public sealed class GoldenWriter
{
    /// <summary>
    /// Writes TestData/format-v13 from <see cref="Golden.Project"/>. Run by hand, only when introducing the
    /// format; afterwards the files are the reference and must not change.
    /// </summary>
    [Fact(Explicit = true)]
    public void Write_the_golden_format_v13_files()
    {
        var target = Path.Combine(Repo.Root, "tests", "Hammock.Persistence.Tests", "TestData", "format-v13");
        Assert.False(Directory.Exists(target), "The golden files already exist; they must not be regenerated.");

        ProjectFolder.Create(target, Golden.Project());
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
