using Hammock.Persistence;

namespace Hammock.Services.Projects;

/// <summary>What became of a font file the lead asked to add to the project.</summary>
public enum AddFontResult
{
    /// <summary>Copied into the project's fonts folder.</summary>
    Added,

    /// <summary>The same file was already there; nothing changed.</summary>
    AlreadyThere,

    /// <summary>Not a kind of font file a project can hold.</summary>
    NotAFontFile,
}

/// <summary>
/// The project's <c>fonts/</c> folder: font files copied in, so cards set in them look the same on every computer
/// the project is opened on. Templates name fonts by family, never by file, so a file can be added or replaced
/// without touching them.
/// </summary>
public sealed class ProjectFonts
{
    private readonly string _folder;

    public ProjectFonts(string projectFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectFolder);
        _folder = System.IO.Path.Combine(projectFolder, ProjectFormat.FontsFolder);
    }

    /// <summary>The fonts folder (which may not exist yet).</summary>
    public string Folder => _folder;

    /// <summary>The font files in the folder, full paths, in name order; none when there is no folder.</summary>
    public IReadOnlyList<string> Files() =>
        Directory.Exists(_folder)
            ? [.. Directory.EnumerateFiles(_folder).Where(IsFontFile).Order(StringComparer.Ordinal)]
            : [];

    /// <summary>Whether <paramref name="path"/> names a kind of font file a project can hold.</summary>
    public static bool IsFontFile(string path) =>
        ProjectFormat.FontFileExtensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    /// <summary>
    /// Copies <paramref name="source"/> into the fonts folder under its own name. A different file of the same
    /// name is kept, and the new one gets a numbered name beside it. Throws <see cref="IOException"/> when the
    /// file can't be read or written.
    /// </summary>
    public AddFontResult Add(string source)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        return IsFontFile(source) ? Add(System.IO.Path.GetFileName(source), File.ReadAllBytes(source)) : AddFontResult.NotAFontFile;
    }

    /// <summary>Adds a font file's content under <paramref name="fileName"/>, as <see cref="Add(string)"/> does.</summary>
    public AddFontResult Add(string fileName, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(bytes);
        if (!IsFontFile(fileName))
        {
            return AddFontResult.NotAFontFile;
        }

        Directory.CreateDirectory(_folder);
        var name = System.IO.Path.GetFileNameWithoutExtension(fileName);
        var extension = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
        for (var n = 1; ; n++)
        {
            var target = System.IO.Path.Combine(_folder, n == 1 ? name + extension : $"{name} ({n}){extension}");
            if (!File.Exists(target))
            {
                // Written beside it first, so a half-copied file never looks like a font.
                var partial = target + ".partial";
                File.WriteAllBytes(partial, bytes);
                File.Move(partial, target);
                return AddFontResult.Added;
            }

            if (File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes))
            {
                return AddFontResult.AlreadyThere;
            }
        }
    }
}
