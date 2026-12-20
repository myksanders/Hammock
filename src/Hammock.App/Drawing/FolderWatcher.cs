using Hammock.Persistence;

namespace Hammock.App.Drawing;

/// <summary>
/// Notices when pictures in a folder change on disk (saved again from Photoshop, replaced, deleted) and tells the UI
/// thread which, a moment after the writing stops: an editor saving a file touches it several times. Watches the
/// project's assets folder, and the card art folder.
/// </summary>
internal sealed class FolderWatcher : IDisposable
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);

    private readonly FileSystemWatcher _watcher;
    private readonly string _folder;
    private readonly SynchronizationContext _ui;
    private readonly Action<IReadOnlyCollection<string>?> _changed;
    private readonly Timer _timer;
    private readonly Lock _lock = new();
    private HashSet<string>? _pending = [];
    private bool _disposed;

    /// <summary>Watches the project's assets folder, which need not exist yet.</summary>
    public static FolderWatcher ForAssets(string projectFolder, SynchronizationContext ui, Action<IReadOnlyCollection<string>?> changed) =>
        new(projectFolder, Path.Combine(projectFolder, ProjectFormat.AssetsFolder), ui, changed);

    /// <summary>Watches a folder outside the project, such as the card art folder; null when it doesn't exist.</summary>
    public static FolderWatcher? For(string folder, SynchronizationContext ui, Action<IReadOnlyCollection<string>?> changed)
    {
        try
        {
            return Directory.Exists(folder) ? new FolderWatcher(folder, folder, ui, changed) : null;
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            return null; // a network drive that can't be watched: changes are noticed when the project opens again
        }
    }

    /// <param name="root">The folder watched, which must exist: <paramref name="folder"/> or one holding it.</param>
    /// <param name="folder">The folder whose pictures are reported; it may come and go inside <paramref name="root"/>.</param>
    /// <param name="ui">The UI thread, where <paramref name="changed"/> is called.</param>
    /// <param name="changed">Called with the names of the pictures that changed, relative to <paramref name="folder"/> with forward slashes, or null when it can't tell which.</param>
    private FolderWatcher(string root, string folder, SynchronizationContext ui, Action<IReadOnlyCollection<string>?> changed)
    {
        (_ui, _changed) = (ui, changed);
        _folder = Path.GetFullPath(folder);
        _timer = new Timer(_ => Flush());

        _watcher = new FileSystemWatcher(root)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
        };
        _watcher.Changed += (_, e) => Note(e.FullPath);
        _watcher.Created += (_, e) => Note(e.FullPath);
        _watcher.Deleted += (_, e) => Note(e.FullPath);
        _watcher.Renamed += (_, e) =>
        {
            Note(e.OldFullPath);
            Note(e.FullPath);
        };
        _watcher.Error += (_, _) => NoteAll();
        _watcher.EnableRaisingEvents = true;
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        _watcher.Dispose();
        _timer.Dispose();
    }

    private void Note(string path)
    {
        var full = Path.GetFullPath(path);
        if (string.Equals(full, _folder, StringComparison.OrdinalIgnoreCase))
        {
            NoteAll(); // the folder itself was renamed, removed or restored
            return;
        }

        if (!full.StartsWith(_folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var asset = Path.GetRelativePath(_folder, full).Replace(Path.DirectorySeparatorChar, '/');
        if (asset.EndsWith(".partial", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        lock (_lock)
        {
            _pending?.Add(asset);
            Restart();
        }
    }

    private void NoteAll()
    {
        lock (_lock)
        {
            _pending = null;
            Restart();
        }
    }

    private void Restart()
    {
        if (!_disposed)
        {
            _timer.Change(Settle, Timeout.InfiniteTimeSpan);
        }
    }

    private void Flush()
    {
        IReadOnlyCollection<string>? changed;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            changed = _pending;
            _pending = [];
        }

        _ui.Post(_ => _changed(changed), null);
    }
}
