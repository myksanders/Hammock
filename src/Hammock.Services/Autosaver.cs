using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Persistence;

namespace Hammock.Services;

/// <summary>Where the project stands relative to its files.</summary>
public enum SaveState
{
    /// <summary>Everything is on disk.</summary>
    Saved,

    /// <summary>There are changes that will be saved shortly.</summary>
    Pending,

    /// <summary>A save is being written.</summary>
    Saving,

    /// <summary>The last save failed; changes are kept in memory and saving is retried at the next change.</summary>
    Failed,
}

/// <summary>
/// Saves the project automatically (decision A, ADR 0013): a moment after the last change, and at least every
/// <see cref="MaxDelay"/> while editing goes on. Saves run in the background, one at a time, from an
/// immutable version of the project, so editing never waits for the disk.
/// </summary>
/// <remarks>
/// Create it on the document's thread. <see cref="StateChanged"/> and <see cref="SaveFailed"/> are raised on a
/// background thread; the app passes them on to its UI thread.
/// </remarks>
public sealed class Autosaver : IAsyncDisposable
{
    private readonly Document _document;
    private readonly ProjectFolder _folder;
    private readonly TimeProvider _time;
    private readonly ITimer _timer;
    private readonly Lock _lock = new();
    private Task _running = Task.CompletedTask;
    private long? _firstUnsavedAt;
    private SaveState _state = SaveState.Saved;
    private bool _disposed;

    public Autosaver(Document document, ProjectFolder folder, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(folder);
        _document = document;
        _folder = folder;
        _time = time ?? TimeProvider.System;
        _timer = _time.CreateTimer(_ => StartSave(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _document.Changed += OnChanged;
    }

    /// <summary>How long after the last change a save starts.</summary>
    public static TimeSpan Delay { get; } = TimeSpan.FromSeconds(1);

    /// <summary>The longest changes wait while editing continues without a pause.</summary>
    public static TimeSpan MaxDelay { get; } = TimeSpan.FromSeconds(10);

    public event EventHandler<SaveState>? StateChanged;

    public event EventHandler<Exception>? SaveFailed;

    public SaveState State
    {
        get
        {
            lock (_lock)
            {
                return _state;
            }
        }
    }

    /// <summary>The version of the project that is on disk.</summary>
    public Project Saved
    {
        get
        {
            lock (_lock)
            {
                return _folder.Saved;
            }
        }
    }

    /// <summary>Saves now if anything is unsaved, and waits for every save to finish. Use before closing.</summary>
    public async Task FlushAsync()
    {
        _timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        await StartSave().ConfigureAwait(false);
    }

    /// <summary>Waits for the save in progress, if any, without starting one.</summary>
    public Task WhenIdleAsync()
    {
        lock (_lock)
        {
            return _running;
        }
    }

    /// <summary>Stops listening, saves what is unsaved, and waits for it.</summary>
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _document.Changed -= OnChanged;
        await FlushAsync().ConfigureAwait(false);
        await _timer.DisposeAsync().ConfigureAwait(false);
    }

    private void OnChanged(object? sender, ChangeSet changes)
    {
        var now = _time.GetTimestamp();
        TimeSpan due;
        lock (_lock)
        {
            _firstUnsavedAt ??= now;
            var waited = _time.GetElapsedTime(_firstUnsavedAt.Value, now);
            due = waited + Delay >= MaxDelay ? MaxDelay - waited : Delay;
            if (due < TimeSpan.Zero)
            {
                due = TimeSpan.Zero;
            }
        }

        SetState(SaveState.Pending, onlyFrom: [SaveState.Saved, SaveState.Failed]);
        _timer.Change(due, Timeout.InfiniteTimeSpan);
    }

    // Queues a save after the one in progress. Returns a task that completes when the queued save is done.
    private Task StartSave()
    {
        lock (_lock)
        {
            var previous = _running;
            _running = Task.Run(async () =>
            {
                await previous.ConfigureAwait(false);
                SaveOnce();
            });
            return _running;
        }
    }

    private void SaveOnce()
    {
        Project project;
        lock (_lock)
        {
            project = _document.Current; // safe from any thread: always one complete, valid version
            _firstUnsavedAt = null;
            if (ReferenceEquals(project, _folder.Saved) && !_folder.NeedsUpgrade)
            {
                if (_state != SaveState.Failed)
                {
                    SetStateLocked(SaveState.Saved);
                }

                return;
            }

            SetStateLocked(SaveState.Saving);
        }

        try
        {
            _folder.Save(project);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            lock (_lock)
            {
                SetStateLocked(SaveState.Failed);
            }

            SaveFailed?.Invoke(this, e);
            return;
        }

        lock (_lock)
        {
            // Changes made while this save ran are still pending; their timer will save them.
            SetStateLocked(ReferenceEquals(_document.Current, project) ? SaveState.Saved : SaveState.Pending);
        }
    }

    private void SetState(SaveState state, SaveState[] onlyFrom)
    {
        lock (_lock)
        {
            if (onlyFrom.Contains(_state))
            {
                SetStateLocked(state);
            }
        }
    }

    // Raised under the lock so listeners see states in order; listeners must not block.
    private void SetStateLocked(SaveState state)
    {
        if (_state != state)
        {
            _state = state;
            StateChanged?.Invoke(this, state);
        }
    }
}
