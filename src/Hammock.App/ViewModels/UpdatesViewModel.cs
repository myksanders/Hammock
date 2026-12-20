using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Services.Updates;

namespace Hammock.App.ViewModels;

/// <summary>
/// The update bar under the top bar (ADR 0024). It appears when a newer Hammock is found, and while one downloads
/// and installs. A check Hammock makes by itself at start stays quiet unless it finds something; a check asked for
/// from the Help menu always answers.
/// </summary>
internal sealed partial class UpdatesViewModel : ObservableObject
{
    private readonly AppUpdates _updates;
    private readonly Func<Task<RestartPlan?>> _prepareRestart;
    private bool _asked;      // the person asked (Help menu or a button), so every answer shows
    private bool _restarting; // saving and restarting into the update
    private bool _saveFailed; // the last restart was called off because the project didn't save
    private bool _readyHidden; // "Later" on a downloaded update: it installs at the next start

    /// <param name="prepareRestart">
    /// Saves and closes everything before the restart; gives what the new version should open, or null when it
    /// couldn't save (the restart is then called off).
    /// </param>
    public UpdatesViewModel(AppUpdates updates, Func<Task<RestartPlan?>> prepareRestart)
    {
        _updates = updates;
        _prepareRestart = prepareRestart;
        _updates.Changed += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>Whether the bar shows.</summary>
    [ObservableProperty]
    private bool _isVisible;

    [ObservableProperty]
    private string _text = "";

    /// <summary>Whether "Update and Restart" is offered.</summary>
    [ObservableProperty]
    private bool _canInstall;

    /// <summary>Whether "Restart Now" is offered (the update is downloaded but the restart didn't happen).</summary>
    [ObservableProperty]
    private bool _canRestart;

    [ObservableProperty]
    private bool _isDownloading;

    [ObservableProperty]
    private int _progress;

    /// <summary>Whether the bar can be put aside (its close button; "Later" when an update is offered).</summary>
    [ObservableProperty]
    private bool _canDismiss;

    /// <summary>Whether the close button shows: whenever the bar can be put aside and "Later" isn't there.</summary>
    [ObservableProperty]
    private bool _showsClose;

    /// <summary>The check Hammock makes by itself when it starts.</summary>
    public Task CheckOnStartAsync() => _updates.CanUpdate ? _updates.CheckAsync() : Task.CompletedTask;

    /// <summary>Help → Check for Updates: always says what it found, including that this copy can't update.</summary>
    [RelayCommand]
    private async Task CheckAsync()
    {
        _asked = true;
        _readyHidden = false;
        Refresh();
        await _updates.CheckAsync();
    }

    /// <summary>The one click: download, save, restart into the new version.</summary>
    [RelayCommand]
    private async Task InstallAsync()
    {
        _asked = true;
        if (await _updates.DownloadAsync())
        {
            await RestartAsync();
        }
    }

    [RelayCommand]
    private async Task RestartAsync()
    {
        if (_updates.State != UpdateState.Ready)
        {
            return;
        }

        _restarting = true;
        Refresh();
        if (await _prepareRestart() is { } plan)
        {
            _updates.RestartIntoUpdate(plan.Arguments);
            return;
        }

        _restarting = false;
        _saveFailed = true;
        Refresh();
    }

    [RelayCommand]
    private void Dismiss()
    {
        _asked = false;
        _saveFailed = false;
        _readyHidden = _updates.State == UpdateState.Ready;
        _updates.Dismiss();
        Refresh();
    }

    private void Refresh()
    {
        var newVersion = _updates.Update?.Version ?? "";
        var state = _updates.State;

        Text = state switch
        {
            UpdateState.Unavailable => Strings.Update_Unavailable,
            UpdateState.Checking => Strings.Update_Checking,
            UpdateState.UpToDate => Wording.Format(Strings.Update_UpToDate, _updates.CurrentVersion),
            UpdateState.Available => Wording.Format(Strings.Update_Available, newVersion, _updates.CurrentVersion),
            UpdateState.Downloading => Wording.Format(Strings.Update_Downloading, newVersion),
            UpdateState.Ready when _restarting => Wording.Format(Strings.Update_Restarting, newVersion),
            UpdateState.Ready when _saveFailed => Strings.Update_SaveFailed,
            UpdateState.Ready => Wording.Format(Strings.Update_Ready, newVersion),
            UpdateState.CheckFailed => Wording.Format(Strings.Update_CheckFailed, _updates.Problem).TrimEnd(),
            UpdateState.DownloadFailed => Wording.Format(Strings.Update_DownloadFailed, _updates.Problem).TrimEnd(),
            _ => "",
        };

        // A check Hammock made by itself only speaks up when there is something to do.
        var quietOnes = state is UpdateState.Unavailable or UpdateState.Checking or UpdateState.UpToDate or UpdateState.CheckFailed;
        IsVisible = !(_readyHidden && state == UpdateState.Ready) && state != UpdateState.Idle && (_asked || !quietOnes);
        CanInstall = state is UpdateState.Available or UpdateState.DownloadFailed;
        CanRestart = state == UpdateState.Ready && !_restarting;
        IsDownloading = state == UpdateState.Downloading;
        Progress = _updates.Progress;
        CanDismiss = state is not (UpdateState.Checking or UpdateState.Downloading) && !_restarting;
        ShowsClose = CanDismiss && !CanInstall;
    }
}

/// <summary>What the new version opens after an update restart: the project that was open, if any.</summary>
internal sealed record RestartPlan(IReadOnlyList<string> Arguments);
