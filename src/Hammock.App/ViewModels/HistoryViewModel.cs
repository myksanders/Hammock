using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Services.Art;
using Hammock.Services.Projects;
using Hammock.Services.Snapshots;

namespace Hammock.App.ViewModels;

/// <summary>One row of the history list.</summary>
internal sealed record SnapshotItem(Snapshot Snapshot)
{
    public string Message => Snapshot.Message;

    public string When => Snapshot.When.ToLocalTime().ToString("g", Wording.Culture);

    public string Changes => SnapshotText.Describe(Snapshot.Changes);
}

/// <summary>The snapshot history window: the list, newest first, and Restore.</summary>
internal sealed partial class HistoryViewModel(ProjectSession session, IDialogs dialogs, Action<string> showError) : ObservableObject
{
    public ObservableCollection<SnapshotItem> Items { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    [NotifyCanExecuteChangedFor(nameof(RestoreCommand))]
    private SnapshotItem? _selected;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEmpty))]
    private bool _loaded;

    public bool HasSelection => Selected is not null;

    public bool IsEmpty => Loaded && Items.Count == 0;

    /// <summary>Raised after a snapshot was restored, so the window can close.</summary>
    public event EventHandler? Restored;

    /// <summary>Reads the history off the UI thread. Returns false (with a message shown) if it can't be read.</summary>
    public async Task<bool> LoadAsync()
    {
        try
        {
            var list = await Task.Run(() => session.Snapshots.List());
            Items.Clear();
            foreach (var snapshot in list)
            {
                Items.Add(new SnapshotItem(snapshot));
            }

            Loaded = true;
            return true;
        }
        catch (SnapshotException e)
        {
            showError(Wording.Format(Strings.Error_HistoryFailed, e.Message));
            return false;
        }
    }

    /// <summary>
    /// Snapshots keep art links, never the art (decision H): after a restore, says which linked art can't be found
    /// where the snapshot says it is. The cards show it as missing too.
    /// </summary>
    private async Task ReportMissingArtAsync()
    {
        var project = session.Document.Current;
        var missing = await Task.Run(() => ArtReport.Check(project, ProjectViewModel.ArtNames)
            .Where(s => s.Status == ArtStatus.Missing)
            .Select(s => s.Location.Name ?? "")
            .ToList());
        if (missing.Count > 0)
        {
            const int Named = 5;
            var names = string.Join(Strings.List_Separator, missing.Distinct().Take(Named));
            if (missing.Distinct().Count() > Named)
            {
                names += Strings.List_Separator + "…";
            }

            showError(Wording.Format(Strings.Art_MissingAfterRestore, Wording.Cards(missing.Count), names));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task RestoreAsync()
    {
        if (Selected is not { } item)
        {
            return;
        }

        var answer = await dialogs.ChooseAsync(Strings.History_ConfirmTitle, Wording.Format(Strings.History_ConfirmMessage, item.Message),
            [new(Strings.History_ConfirmButton, IsDefault: true), new(Strings.Button_Cancel)]);
        if (answer != 0)
        {
            return;
        }

        try
        {
            await session.RestoreSnapshotAsync(item.Snapshot.Id, Wording.Format(Strings.Snapshot_BeforeRestore, item.Message));
            Restored?.Invoke(this, EventArgs.Empty);
            await ReportMissingArtAsync();
        }
        catch (Exception e) when (e is SnapshotException or ProjectOpenException or KeyNotFoundException or Model.Editing.InvalidEditException)
        {
            showError(Wording.Format(Strings.Error_RestoreFailed, e.Message));
        }
    }
}
