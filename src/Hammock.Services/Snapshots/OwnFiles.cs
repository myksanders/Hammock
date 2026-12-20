using Hammock.Persistence;

namespace Hammock.Services.Snapshots;

/// <summary>
/// The project's own files on disk (graphics and fonts, <see cref="ProjectFormat.OwnFileFolders"/>): read for a
/// snapshot, and written back when one is restored.
/// </summary>
public static class OwnFiles
{
    /// <summary>Every own file under <paramref name="projectFolder"/>, by path with forward slashes.</summary>
    public static IReadOnlyDictionary<string, byte[]> Read(string projectFolder)
    {
        ArgumentNullException.ThrowIfNull(projectFolder);
        var files = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var folder in ProjectFormat.OwnFileFolders)
        {
            var root = Path.Combine(projectFolder, folder);
            if (!Directory.Exists(root))
            {
                continue;
            }

            foreach (var file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
            {
                var path = Path.GetRelativePath(projectFolder, file).Replace('\\', '/');
                if (ProjectFormat.IsOwnFile(path))
                {
                    files[path] = File.ReadAllBytes(file);
                }
            }
        }

        return files;
    }

    /// <summary>
    /// Writes <paramref name="files"/> back under <paramref name="projectFolder"/> where they are missing or differ.
    /// Files that aren't among them are left alone: nothing the lead put in the folder is deleted. Each file is
    /// written beside its place first and then moved in, so a file is never half written. Returns the paths written.
    /// </summary>
    public static IReadOnlyList<string> Restore(string projectFolder, IReadOnlyDictionary<string, byte[]> files)
    {
        ArgumentNullException.ThrowIfNull(projectFolder);
        ArgumentNullException.ThrowIfNull(files);
        var written = new List<string>();
        foreach (var (path, bytes) in files.OrderBy(f => f.Key, StringComparer.Ordinal))
        {
            if (!ProjectFormat.IsOwnFile(path) || path.Split('/').Any(part => part is "" or "." or ".."))
            {
                continue;
            }

            var target = Path.Combine(projectFolder, path.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(target) && File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes))
            {
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            var partial = target + ".partial";
            File.WriteAllBytes(partial, bytes);
            File.Move(partial, target, overwrite: true);
            written.Add(path);
        }

        return written;
    }
}
