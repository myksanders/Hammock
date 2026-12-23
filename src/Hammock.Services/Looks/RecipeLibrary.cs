using Hammock.Model.Templates;
using Hammock.Persistence;

namespace Hammock.Services.Looks;

/// <summary>A recipe file that couldn't be read: damaged, not a recipe, or from a newer Hammock (<see cref="IsNewer"/>).</summary>
public sealed class RecipeUnreadableException : Exception
{
    public RecipeUnreadableException(string message, bool isNewer, Exception? inner = null)
        : base(message, inner) => IsNewer = isNewer;

    public RecipeUnreadableException()
    {
    }

    public RecipeUnreadableException(string message)
        : base(message)
    {
    }

    public RecipeUnreadableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Whether the file was made by a newer Hammock, so updating would open it.</summary>
    public bool IsNewer { get; }
}

/// <summary>A recipe in the library, and the file it's kept in (null when the library has no folder).</summary>
public sealed record SavedRecipe(LookRecipe Recipe, string? File);

/// <summary>
/// The person's own look recipes (ADR 0045): one <see cref="RecipeFile"/> each in a folder in the settings folder, so
/// every project can use them. Without a folder (tests) it keeps them in memory. Files dropped into the folder by hand
/// are listed too; one that doesn't read is left alone and counted in <see cref="Unreadable"/>, never deleted.
/// </summary>
public sealed class RecipeLibrary
{
    private readonly string? _folder;
    private readonly List<SavedRecipe> _memory = [];

    public RecipeLibrary(string? folder)
    {
        if (folder is not null && !Path.IsPathFullyQualified(folder))
        {
            throw new ArgumentException("The recipe folder needs a full path.", nameof(folder));
        }

        _folder = folder;
    }

    /// <summary>The extension recipe files have, dot included.</summary>
    public const string Extension = RecipeFile.Extension;

    /// <summary>Raised when a recipe is saved or removed.</summary>
    public event EventHandler? Changed;

    /// <summary>How many files in the folder didn't read as recipes at the last <see cref="List"/>.</summary>
    public int Unreadable { get; private set; }

    /// <summary>Every recipe, by name.</summary>
    public IReadOnlyList<SavedRecipe> List()
    {
        if (_folder is null)
        {
            return [.. _memory.OrderBy(r => r.Recipe.Name, StringComparer.CurrentCultureIgnoreCase)];
        }

        Unreadable = 0;
        var found = new List<SavedRecipe>();
        if (!Directory.Exists(_folder))
        {
            return found;
        }

        foreach (var file in Directory.EnumerateFiles(_folder, "*" + RecipeFile.Extension))
        {
            try
            {
                found.Add(new SavedRecipe(Load(file), file));
            }
            catch (RecipeUnreadableException)
            {
                Unreadable++;
            }
        }

        return [.. found.OrderBy(r => r.Recipe.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The recipe called <paramref name="name"/>, case aside; null with none.</summary>
    public SavedRecipe? Find(string name) =>
        List().FirstOrDefault(r => string.Equals(r.Recipe.Name.Trim(), name.Trim(), StringComparison.OrdinalIgnoreCase));

    /// <summary>Keeps <paramref name="recipe"/>, in place of any recipe of the same name.</summary>
    public SavedRecipe Save(LookRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        var bytes = RecipeFile.Write(recipe);
        var old = Find(recipe.Name);
        SavedRecipe saved;
        if (_folder is null)
        {
            if (old is not null)
            {
                _memory.Remove(old);
            }

            saved = new SavedRecipe(recipe, null);
            _memory.Add(saved);
        }
        else
        {
            Directory.CreateDirectory(_folder);
            var file = old?.File ?? FreeFile(recipe.Name);
            WriteAtomically(file, bytes);
            saved = new SavedRecipe(recipe, file);
        }

        Changed?.Invoke(this, EventArgs.Empty);
        return saved;
    }

    public void Remove(SavedRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        if (recipe.File is { } file)
        {
            File.Delete(file);
        }
        else
        {
            _memory.Remove(recipe);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Reads a recipe file from anywhere: one shared by someone else, say.</summary>
    /// <exception cref="RecipeUnreadableException">The file isn't a recipe this Hammock can read, or can't be read.</exception>
    public static LookRecipe Load(string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        try
        {
            if (new FileInfo(file).Length > RecipeFile.MaxBytes)
            {
                throw new RecipeUnreadableException($"{Path.GetFileName(file)}: the file is too large to be a recipe.", isNewer: false);
            }

            return RecipeFile.Read(File.ReadAllBytes(file), Path.GetFileName(file));
        }
        catch (ProjectLoadException e)
        {
            throw new RecipeUnreadableException(e.Message, e.Problem == LoadProblem.NewerFormat, e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new RecipeUnreadableException($"{Path.GetFileName(file)}: {e.Message}", isNewer: false, e);
        }
    }

    /// <summary>Writes <paramref name="recipe"/> to <paramref name="file"/>, to share it.</summary>
    public static void Export(LookRecipe recipe, string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        WriteAtomically(file, RecipeFile.Write(recipe));
    }

    /// <summary>A file name for a recipe: its name with characters no system allows taken out, numbered if taken.</summary>
    public static string FileName(string name, int number = 1)
    {
        ArgumentNullException.ThrowIfNull(name);
        var bad = Path.GetInvalidFileNameChars().Concat(['<', '>', ':', '"', '/', '\\', '|', '?', '*']).ToHashSet();
        var clean = new string([.. name.Trim().Select(c => bad.Contains(c) || char.IsControl(c) ? '-' : c)]).Trim('.', ' ');
        if (clean.Length == 0)
        {
            clean = "Recipe";
        }

        if (clean.Length > 80)
        {
            clean = clean[..80];
        }

        return (number > 1 ? $"{clean} {number}" : clean) + RecipeFile.Extension;
    }

    private string FreeFile(string name)
    {
        for (var n = 1; ; n++)
        {
            var file = Path.Combine(_folder!, FileName(name, n));
            if (!File.Exists(file))
            {
                return file;
            }
        }
    }

    // Written beside the file and moved into place, so a crash never leaves half a recipe.
    private static void WriteAtomically(string file, byte[] bytes)
    {
        var temp = file + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, file, overwrite: true);
    }
}
