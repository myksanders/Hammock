using Hammock.Persistence;

namespace Hammock.Services.Projects;

/// <summary>
/// The project's <c>assets/</c> folder: pictures copied in when they are placed (frame pieces, icons, textures), so
/// the project carries them and its snapshots keep them (decision H). Templates name a picture by its path in the
/// folder ("frame.png"). A file, once copied, is never overwritten: placing a changed picture of the same name
/// copies it beside the old one, so templates that use the old one keep it.
/// </summary>
public sealed class ProjectAssets
{
    private readonly string _folder;

    public ProjectAssets(string projectFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectFolder);
        _folder = System.IO.Path.Combine(projectFolder, ProjectFormat.AssetsFolder);
    }

    /// <summary>The assets folder (which may not exist yet).</summary>
    public string Folder => _folder;

    /// <summary>Whether <paramref name="path"/> names a kind of picture the project can hold.</summary>
    public static bool IsAssetFile(string path) =>
        ProjectFormat.AssetFileExtensions.Contains(System.IO.Path.GetExtension(path).ToLowerInvariant());

    /// <summary>
    /// Where the picture a template names lives on disk, or null when the name could point outside the folder
    /// (an absolute path or one with "..": a damaged or tampered project).
    /// </summary>
    public string? PathOf(string asset)
    {
        ArgumentNullException.ThrowIfNull(asset);
        var parts = asset.Split('/');
        if (asset.Length == 0 || System.IO.Path.IsPathRooted(asset) || asset.Contains('\\', StringComparison.Ordinal)
            || parts.Any(p => p is "" or "." or ".."))
        {
            return null;
        }

        return System.IO.Path.Combine([_folder, .. parts]);
    }

    /// <summary>Whether the picture a template names is there.</summary>
    public bool Has(string asset) => PathOf(asset) is { } path && File.Exists(path);

    /// <summary>Every picture in the folder, by the names templates use, in order.</summary>
    public IReadOnlyList<string> All() => !Directory.Exists(_folder)
        ? []
        : [.. Directory.EnumerateFiles(_folder, "*", SearchOption.AllDirectories)
            .Where(IsAssetFile)
            .Select(f => System.IO.Path.GetRelativePath(_folder, f).Replace(System.IO.Path.DirectorySeparatorChar, '/'))
            .OrderBy(f => f, StringComparer.CurrentCultureIgnoreCase)];

    /// <summary>
    /// Copies <paramref name="source"/> into the folder under its own name and returns the name templates use for
    /// it; null when it isn't a kind of picture the project holds. The same file placed twice is copied once. A
    /// different file of the same name gets a numbered name beside it. Throws <see cref="IOException"/> when the
    /// file can't be read or written.
    /// </summary>
    public string? Add(string source)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        return IsAssetFile(source) ? Add(System.IO.Path.GetFileName(source), File.ReadAllBytes(source)) : null;
    }

    /// <summary>Adds a picture's content under <paramref name="fileName"/>, as <see cref="Add(string)"/> does.</summary>
    public string? Add(string fileName, byte[] bytes)
    {
        ArgumentException.ThrowIfNullOrEmpty(fileName);
        ArgumentNullException.ThrowIfNull(bytes);
        if (!IsAssetFile(fileName))
        {
            return null;
        }

        Directory.CreateDirectory(_folder);
        var name = System.IO.Path.GetFileNameWithoutExtension(fileName);
        var extension = System.IO.Path.GetExtension(fileName).ToLowerInvariant();
        for (var n = 1; ; n++)
        {
            var asset = n == 1 ? name + extension : $"{name} ({n}){extension}";
            var target = System.IO.Path.Combine(_folder, asset);
            if (!File.Exists(target))
            {
                // Written beside it first, so a half-copied file never looks like a picture.
                var partial = target + ".partial";
                File.WriteAllBytes(partial, bytes);
                File.Move(partial, target);
                return asset;
            }

            if (new FileInfo(target).Length == bytes.Length && File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes))
            {
                return asset;
            }
        }
    }
}
