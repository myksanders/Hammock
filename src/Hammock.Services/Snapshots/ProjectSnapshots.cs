using Hammock.Model;
using Hammock.Persistence;
using Hammock.Services.Projects;
using LibGit2Sharp;

namespace Hammock.Services.Snapshots;

/// <summary>
/// A project's snapshots: deliberate checkpoints the person can go back to (decision A). Underneath, the project
/// folder is a git repository, one commit per snapshot (ADR 0015); nothing here asks the person to know that.
/// A snapshot is built from a <see cref="Project"/> in memory, not from the files on disk, so it records
/// exactly the version the person saw even while an autosave is writing. Beside it go the project's own files
/// (graphics and fonts, <see cref="ProjectFormat.OwnFileFolders"/>), read from the folder as they are. History is never rewritten:
/// restoring makes a new edit, and snapshots are only ever added.
/// Safe to call from any thread; calls run one at a time.
/// </summary>
public sealed class ProjectSnapshots
{
    private const string Branch = "refs/heads/main";

    // Git requires an email. Hammock never asks for or guesses a real one; ".invalid" can't belong to anyone.
    private const string PlaceholderEmail = "snapshots@hammock.invalid";
    private readonly string _folder;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();

    public ProjectSnapshots(string folder, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(folder);
        _folder = Path.GetFullPath(folder);
        _time = time ?? TimeProvider.System;
    }

    /// <summary>True once the first snapshot has been taken.</summary>
    public bool Any => Locked(() =>
    {
        if (!Repository.IsValid(_folder))
        {
            return false;
        }

        using var repo = new Repository(_folder);
        return repo.Head.Tip is not null;
    });

    /// <summary>
    /// Takes a snapshot of <paramref name="project"/>, unless it is exactly the latest snapshot. Throws
    /// <see cref="SnapshotException"/> if the snapshot store can't be written.
    /// </summary>
    public SnapshotResult Take(Project project, string message)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return Locked(() =>
        {
            using var repo = OpenOrCreate();
            var files = ProjectWriter.AllFiles(project);
            files[ProjectFormat.GitIgnoreFile] = ProjectFormat.GitIgnoreContent();
            foreach (var (path, bytes) in OwnFiles.Read(_folder))
            {
                files[path] = bytes;
            }

            var tree = TreeOf(repo, files);
            var tip = repo.Head.Tip;
            if (tip?.Tree.Id == tree.Id)
            {
                return SnapshotResult.NothingChanged;
            }

            var who = new Signature(AuthorName(), PlaceholderEmail, _time.GetLocalNow());
            var commit = repo.ObjectDatabase.CreateCommit(who, who, message.Trim(), tree, tip is null ? [] : [tip], prettifyMessage: true);
            if (repo.Refs[Branch] is { } branch)
            {
                repo.Refs.UpdateTarget(branch, commit.Id, "snapshot");
            }
            else
            {
                // The first snapshot: create the branch, and make it the current one whatever git's default is.
                var created = repo.Refs.Add(Branch, commit.Id, "first snapshot");
                repo.Refs.UpdateTarget(repo.Refs.Head, created, "first snapshot");
            }

            // Keep git's index in step, so a person who does look with git tools sees a clean folder.
            repo.Index.Replace(commit.Tree);
            repo.Index.Write();
            return SnapshotResult.Taken;
        });
    }

    /// <summary>The snapshots, newest first; empty before the first.</summary>
    public IReadOnlyList<Snapshot> List(int max = 500) => Locked<IReadOnlyList<Snapshot>>(() =>
    {
        if (!Repository.IsValid(_folder))
        {
            return [];
        }

        using var repo = new Repository(_folder);
        if (repo.Head.Tip is null)
        {
            return [];
        }

        var filter = new CommitFilter { IncludeReachableFrom = repo.Head, SortBy = CommitSortStrategies.Topological | CommitSortStrategies.Time };
        return [.. repo.Commits.QueryBy(filter).Take(max).Select(c => new Snapshot(
            c.Sha, c.Message.TrimEnd(), c.Author.When, c.Author.Name, ChangesOf(repo, c)))];
    });

    /// <summary>The project as it was in the latest snapshot, or null before the first.</summary>
    public Project? ReadLatest() => Locked(() =>
    {
        if (!Repository.IsValid(_folder))
        {
            return null;
        }

        using var repo = new Repository(_folder);
        return repo.Head.Tip is { } tip ? Decode(tip) : null;
    });

    /// <summary>
    /// The project as it was in a snapshot, upgraded to the current format if it is older. Throws
    /// <see cref="ProjectOpenException"/> if it can't be decoded (e.g. it was taken by a newer Hammock),
    /// and <see cref="KeyNotFoundException"/> if there is no such snapshot.
    /// </summary>
    public Project Read(string snapshotId)
    {
        ArgumentNullException.ThrowIfNull(snapshotId);
        return Locked(() =>
        {
            using var repo = new Repository(_folder);
            var commit = repo.Lookup<Commit>(snapshotId) ?? throw new KeyNotFoundException($"There is no snapshot {snapshotId}.");
            return Decode(commit);
        });
    }

    /// <summary>
    /// The project's own files (graphics and fonts) as they were in a snapshot, by path. Throws
    /// <see cref="KeyNotFoundException"/> if there is no such snapshot.
    /// </summary>
    public IReadOnlyDictionary<string, byte[]> ReadOwnFiles(string snapshotId)
    {
        ArgumentNullException.ThrowIfNull(snapshotId);
        return Locked<IReadOnlyDictionary<string, byte[]>>(() =>
        {
            using var repo = new Repository(_folder);
            var commit = repo.Lookup<Commit>(snapshotId) ?? throw new KeyNotFoundException($"There is no snapshot {snapshotId}.");
            var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            Collect(commit.Tree, "", contents);
            return contents.Where(f => ProjectFormat.IsOwnFile(f.Key)).ToDictionary(StringComparer.Ordinal);
        });
    }

    // One operation at a time; git's own errors become SnapshotException, so callers never depend on git.
    private T Locked<T>(Func<T> operation)
    {
        lock (_lock)
        {
            try
            {
                return operation();
            }
            catch (LibGit2SharpException e)
            {
                throw new SnapshotException(e.Message, e);
            }
        }
    }

    private static Project Decode(Commit commit)
    {
        var contents = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        Collect(commit.Tree, "", contents);
        try
        {
            return ProjectReader.Decode(ProjectReader.ReadFiles(contents), ProjectFormat.Migrations).Project;
        }
        catch (ProjectLoadException e)
        {
            throw ProjectOpenException.From(e);
        }
    }

    private static void Collect(Tree tree, string prefix, Dictionary<string, byte[]> contents)
    {
        foreach (var entry in tree)
        {
            switch (entry.Target)
            {
                case Tree sub:
                    Collect(sub, prefix + entry.Name + "/", contents);
                    break;
                case Blob blob:
                    using (var stream = blob.GetContentStream())
                    using (var copy = new MemoryStream())
                    {
                        stream.CopyTo(copy);
                        contents[prefix + entry.Name] = copy.ToArray();
                    }

                    break;
            }
        }
    }

    private static SnapshotChanges ChangesOf(Repository repo, Commit commit)
    {
        var parent = commit.Parents.FirstOrDefault();
        var (added, changed, removed) = (0, 0, 0);
        var (fields, templates, project, files) = (false, false, false, false);
        foreach (var change in repo.Diff.Compare<TreeChanges>(parent?.Tree, commit.Tree))
        {
            var path = change.Path.Replace('\\', '/');
            if (path.StartsWith(ProjectFormat.CardsFolder + "/", StringComparison.Ordinal))
            {
                switch (change.Status)
                {
                    case ChangeKind.Added:
                        added++;
                        break;
                    case ChangeKind.Deleted:
                        removed++;
                        break;
                    default:
                        changed++;
                        break;
                }
            }
            else if (path.StartsWith(ProjectFormat.TemplatesFolder + "/", StringComparison.Ordinal))
            {
                templates = true;
            }
            else if (path == ProjectFormat.SchemaFile)
            {
                fields = true;
            }
            else if (path == ProjectFormat.ProjectFile)
            {
                project = true;
            }
            else if (ProjectFormat.IsOwnFile(path))
            {
                files = true;
            }
        }

        return new SnapshotChanges(parent is null, added, changed, removed, fields, templates, project, files);
    }

    private static Tree TreeOf(Repository repo, IReadOnlyDictionary<string, byte[]> files)
    {
        var definition = new TreeDefinition();
        foreach (var (path, bytes) in files)
        {
            using var stream = new MemoryStream(bytes, writable: false);
            definition.Add(path, repo.ObjectDatabase.CreateBlob(stream), Mode.NonExecutableFile);
        }

        return repo.ObjectDatabase.CreateTree(definition);
    }

    private Repository OpenOrCreate()
    {
        if (!Repository.IsValid(_folder))
        {
            Repository.Init(_folder);
        }

        return new Repository(_folder);
    }

    private static string AuthorName() => string.IsNullOrWhiteSpace(Environment.UserName) ? "Hammock" : Environment.UserName;
}
