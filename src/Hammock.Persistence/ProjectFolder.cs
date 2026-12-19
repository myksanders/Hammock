using Hammock.Model;

namespace Hammock.Persistence;

/// <summary>
/// An open project folder: opens it (finishing any interrupted save, upgrading older formats) and saves
/// changes to it, writing only the files that changed, atomically.
/// </summary>
/// <remarks>Not thread-safe: one save at a time (the autosaver serializes them).</remarks>
public sealed class ProjectFolder
{
    private Project _saved;
    private bool _rewriteAll;

    private ProjectFolder(string path, Project saved, int openedVersion)
    {
        Path = path;
        _saved = saved;
        OpenedVersion = openedVersion;
        _rewriteAll = openedVersion != ProjectFormat.CurrentVersion;
    }

    /// <summary>The folder's full path.</summary>
    public string Path { get; }

    /// <summary>The version of the project as it is on disk.</summary>
    public Project Saved => _saved;

    /// <summary>The format version the folder was in when opened.</summary>
    public int OpenedVersion { get; }

    /// <summary>True when the folder was in an older format; it is upgraded, after a backup, at the next save.</summary>
    public bool NeedsUpgrade => _rewriteAll;

    /// <summary>Creates a project in a new or empty folder.</summary>
    public static ProjectFolder Create(string path, Project project)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(project);
        path = System.IO.Path.GetFullPath(path);
        if (Directory.Exists(path) && Directory.EnumerateFileSystemEntries(path).Any())
        {
            throw new IOException($"The folder {path} is not empty.");
        }

        Directory.CreateDirectory(path);
        var files = ProjectWriter.AllFiles(project);
        files[ProjectFormat.GitIgnoreFile] = "# Hammock's working files: never part of a snapshot.\n.hammock/\n"u8.ToArray();
        AtomicCommit.Commit(path, files, []);
        return new ProjectFolder(path, project, ProjectFormat.CurrentVersion);
    }

    /// <summary>Opens a project folder. Throws <see cref="ProjectLoadException"/> if it can't, changing nothing.</summary>
    public static ProjectFolder Open(string path) => Open(path, ProjectFormat.Migrations, ProjectFormat.CurrentVersion);

    internal static ProjectFolder Open(string path, IReadOnlyList<Migration> migrations, int currentVersion)
    {
        ArgumentNullException.ThrowIfNull(path);
        path = System.IO.Path.GetFullPath(path);
        if (Directory.Exists(path))
        {
            try
            {
                AtomicCommit.Recover(path);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                throw new ProjectLoadException(LoadProblem.Unreadable, AtomicCommit.JournalFile, $"An interrupted save couldn't be finished: {e.Message}", e);
            }
        }

        var files = ProjectReader.ReadFiles(path);
        var (project, version) = ProjectReader.Decode(files, migrations, currentVersion);
        return new ProjectFolder(path, project, version);
    }

    /// <summary>
    /// Saves <paramref name="project"/>, writing only what differs from <see cref="Saved"/>. The first save
    /// after opening an older format backs up the old files and rewrites them all in the current format.
    /// </summary>
    /// <returns>How many files were written or deleted (0 when nothing changed).</returns>
    /// <exception cref="IOException">The disk refused, or the folder was moved or deleted; nothing is half-saved.</exception>
    public int Save(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (ReferenceEquals(project, _saved) && !_rewriteAll)
        {
            return 0;
        }

        // Never recreate a project that was moved or deleted while open: that would leave a partial project.
        if (!File.Exists(System.IO.Path.Combine(Path, ProjectFormat.ProjectFile)))
        {
            throw new DirectoryNotFoundException($"The project folder {Path} has been moved or deleted.");
        }

        SortedDictionary<string, byte[]> writes;
        List<string> deletes;
        if (_rewriteAll)
        {
            BackUp();
            writes = ProjectWriter.AllFiles(project);
            deletes = [.. _saved.Cards.Keys.Where(id => !project.Cards.ContainsKey(id)).Select(ProjectFormat.CardFile)];
        }
        else
        {
            (writes, deletes) = ProjectWriter.Differences(_saved, project);
        }

        if (writes.Count + deletes.Count > 0)
        {
            AtomicCommit.Commit(Path, writes, deletes);
        }

        _saved = project;
        _rewriteAll = false;
        return writes.Count + deletes.Count;
    }

    // Before upgrading, copy the old files to .hammock/backups/format-<n>-<time>/ so nothing is ever lost.
    private void BackUp()
    {
        var stamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var backup = System.IO.Path.Combine(Path, ProjectFormat.WorkFolder, "backups", $"format-{OpenedVersion}-{stamp}");
        foreach (var file in new[] { ProjectFormat.ProjectFile, ProjectFormat.SchemaFile }
            .Select(f => System.IO.Path.Combine(Path, f))
            .Concat(Directory.Exists(System.IO.Path.Combine(Path, ProjectFormat.CardsFolder))
                ? Directory.EnumerateFiles(System.IO.Path.Combine(Path, ProjectFormat.CardsFolder), "*.json")
                : []))
        {
            if (File.Exists(file))
            {
                var target = System.IO.Path.Combine(backup, System.IO.Path.GetRelativePath(Path, file));
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(target)!);
                File.Copy(file, target, overwrite: false);
            }
        }
    }
}
