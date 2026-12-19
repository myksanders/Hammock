namespace Hammock.Architecture.Tests;

internal static class Repo
{
    /// <summary>The repository root: the nearest folder above the test binaries that has global.json.</summary>
    public static string Root { get; } = Find();

    private static string Find()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "global.json")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Tests must run inside the Hammock repository.");
    }
}
