using Hammock.Persistence;

namespace Hammock.App.Drawing;

/// <summary>
/// Notices when pictures in the project's assets folder change on disk (saved again from Photoshop, replaced,
/// deleted) and tells the UI thread which, a moment after the writing stops: an editor saving a file touches it
/// several times.
/// </summary>
internal sealed class AssetsWatcher : IDisposable
{
    private static readonly TimeSpan Settle = TimeSpan.FromMilliseconds(300);

    private readonly FileSystemWatcher _watcher;
    private readonly string _assets;
    private readonly SynchronizationContext _ui;
    private readonly Action<IReadOnlyCollection<string>?> _changed;
    private readonly Timer _timer;
    private readonly Lock _lock = new();
    private HashSet<string>? _pending = [];
    private bool _disposed;

    /// <param name="projectFolder">The project folder; its assets folder need not exist yet.</param>
    /// <param name="ui">The UI thread, where <paramref name="changed"/> is called.</param>
    /// <param name="changed">Called with the names of the pictures that changed, or null when it can't tell which.</param>
    public AssetsWatcher(string projectFolder, SynchronizationContext ui, Action<IReadOnlyCollection<string>?> changed)
    {
        (_ui, _changed) = (ui, changed);
        _assets = Path.GetFullPath(Path.Combine(projectFolder, ProjectFormat.AssetsFolder));
        _timer = new Timer(_ => Flush());

        // The project folder is watched, not the assets folder, which may come and go.
        _watcher = new FileSystemWatcher(projectFolder)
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
        if (string.Equals(full, _assets, StringComparison.OrdinalIgnoreCase))
        {
            NoteAll(); // the folder itself was renamed, removed or restored
            return;
        }

        if (!full.StartsWith(_assets + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var asset = Path.GetRelativePath(_assets, full).Replace(Path.DirectorySeparatorChar, '/');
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
