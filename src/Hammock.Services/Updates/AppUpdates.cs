namespace Hammock.Services.Updates;

/// <summary>Where updating Hammock has got to.</summary>
public enum UpdateState
{
    /// <summary>This copy can't update itself (it wasn't installed from a release).</summary>
    Unavailable,

    /// <summary>Nothing to tell: not checked yet, or the news was put aside.</summary>
    Idle,

    Checking,

    /// <summary>The running version is the newest.</summary>
    UpToDate,

    /// <summary>A newer version can be downloaded: <see cref="AppUpdates.Update"/>.</summary>
    Available,

    /// <summary>The newer version is downloading: <see cref="AppUpdates.Progress"/>.</summary>
    Downloading,

    /// <summary>The newer version is downloaded and is installed by restarting.</summary>
    Ready,

    /// <summary>The release feed couldn't be read: <see cref="AppUpdates.Problem"/>.</summary>
    CheckFailed,

    /// <summary>The download didn't finish: <see cref="AppUpdates.Problem"/>. The update is still available.</summary>
    DownloadFailed,
}

/// <summary>
/// Checking for, downloading and installing a newer Hammock, as steps the window can show (ADR 0024). Belongs to
/// the UI thread, like a project session: its state changes there, and so does the download's progress.
/// </summary>
public sealed class AppUpdates
{
    /// <summary>How long a check may take before it counts as failed (a slow network shouldn't leave it hanging).</summary>
    public static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(60);

    private readonly IAppUpdater _updater;
    private readonly TimeProvider _time;

    public AppUpdates(IAppUpdater updater, TimeProvider? time = null)
    {
        _updater = updater;
        _time = time ?? TimeProvider.System;
        State = updater.CanUpdate ? UpdateState.Idle : UpdateState.Unavailable;
    }

    public UpdateState State { get; private set; }

    /// <summary>Whether this copy can update itself at all.</summary>
    public bool CanUpdate => _updater.CanUpdate;

    /// <summary>The running version, when it is known.</summary>
    public string? CurrentVersion => _updater.CurrentVersion;

    /// <summary>The newer version found by the last check, until it is installed.</summary>
    public AppUpdate? Update { get; private set; }

    /// <summary>How much of the update has downloaded, from 0 to 100.</summary>
    public int Progress { get; private set; }

    /// <summary>Why the last check or download failed, as the system put it.</summary>
    public string? Problem { get; private set; }

    public event EventHandler? Changed;

    /// <summary>
    /// Asks whether there is a newer version. Never throws: a failure becomes <see cref="UpdateState.CheckFailed"/>.
    /// Does nothing while a download is under way or once one is ready.
    /// </summary>
    public async Task CheckAsync()
    {
        if (!CanUpdate)
        {
            SetState(UpdateState.Unavailable);
            return;
        }

        if (State is UpdateState.Checking or UpdateState.Downloading or UpdateState.Ready)
        {
            return;
        }

        SetState(UpdateState.Checking);
        try
        {
            using var timeout = new CancellationTokenSource(CheckTimeout, _time);
            var update = await _updater.CheckAsync(timeout.Token).WaitAsync(CheckTimeout, _time, timeout.Token);
            Update = update;
            Problem = null;
            SetState(update is null ? UpdateState.UpToDate : UpdateState.Available);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            // The network, GitHub or the feed: whatever went wrong, a check must never get in the way of work.
            Problem = e is TimeoutException or OperationCanceledException ? null : e.Message;
            SetState(UpdateState.CheckFailed);
        }
    }

    /// <summary>
    /// Downloads the available update; true when it is ready to install. A failure becomes
    /// <see cref="UpdateState.DownloadFailed"/> and leaves the update available to try again.
    /// </summary>
    public async Task<bool> DownloadAsync(CancellationToken cancellation = default)
    {
        if (Update is not { } update || State is not (UpdateState.Available or UpdateState.DownloadFailed))
        {
            return State == UpdateState.Ready;
        }

        Progress = 0;
        SetState(UpdateState.Downloading);

        // Velopack reports from its own threads; Progress<T> brings each report back to this one.
        var progress = new Progress<int>(percent =>
        {
            if (State == UpdateState.Downloading && percent != Progress)
            {
                Progress = Math.Clamp(percent, 0, 100);
                Changed?.Invoke(this, EventArgs.Empty);
            }
        });

        try
        {
            await _updater.DownloadAsync(update, p => ((IProgress<int>)progress).Report(p), cancellation);
            Progress = 100;
            Problem = null;
            SetState(UpdateState.Ready);
            return true;
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Problem = e is OperationCanceledException ? null : e.Message;
            SetState(UpdateState.DownloadFailed);
            return false;
        }
    }

    /// <summary>
    /// Quits, installs the downloaded update and starts the new version with <paramref name="arguments"/>. Save
    /// everything first: this does not return.
    /// </summary>
    public void RestartIntoUpdate(IReadOnlyList<string> arguments)
    {
        if (State != UpdateState.Ready || Update is null)
        {
            throw new InvalidOperationException("There is no downloaded update to install.");
        }

        _updater.RestartInto(Update, arguments);
    }

    /// <summary>Puts the news aside ("Later"). A downloaded update stays ready; it installs at the next start.</summary>
    public void Dismiss()
    {
        if (State is UpdateState.UpToDate or UpdateState.Available or UpdateState.CheckFailed or UpdateState.DownloadFailed)
        {
            SetState(UpdateState.Idle);
        }
    }

    private void SetState(UpdateState state)
    {
        State = state;
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
