namespace Hammock.Persistence.Tests;

/// <summary>
/// Writes the golden files of the current format. TestData/format-v1 was written the same way by the Hammock
/// that wrote format 1; this Hammock can't write it any more, and doesn't need to.
/// </summary>
public sealed class GoldenWriter
{
    /// <summary>
    /// Writes TestData/format-v2 from <see cref="Golden.Project"/>. Run by hand, only when introducing the
    /// format; afterwards the files are the reference and must not change.
    /// </summary>
    [Fact(Explicit = true)]
    public void Write_the_golden_format_v2_files()
    {
        var target = Path.Combine(Repo.Root, "tests", "Hammock.Persistence.Tests", "TestData", "format-v2");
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
