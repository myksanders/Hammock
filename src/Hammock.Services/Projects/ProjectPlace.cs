using Hammock.Services.Looks;

namespace Hammock.Services.Projects;

/// <summary>Finds the folder a new project goes in, which must be new or empty.</summary>
public static class ProjectPlace
{
    /// <summary>
    /// The folder for a project called <paramref name="name"/>: <paramref name="chosen"/> itself when the person picked an empty
    /// folder for it, otherwise a folder inside it named after the project, with a number when that is taken.
    /// </summary>
    public static string For(string chosen, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(chosen);
        ArgumentNullException.ThrowIfNull(name);
        return Directory.Exists(chosen) && IsFree(chosen) ? Path.GetFullPath(chosen) : Inside(chosen, name);
    }

    /// <summary>A folder inside <paramref name="parent"/> named after the project, with a number when that is taken.</summary>
    public static string Inside(string parent, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(parent);
        for (var n = 1; ; n++)
        {
            // The same rules as for a recipe's file: nothing a file system refuses.
            var folder = Path.GetFullPath(Path.Combine(parent, Path.ChangeExtension(RecipeLibrary.FileName(name, n), null)));
            if (IsFree(folder))
            {
                return folder;
            }
        }
    }

    private static bool IsFree(string folder)
    {
        try
        {
            return !File.Exists(folder) && (!Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
