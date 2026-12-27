using System.Collections.ObjectModel;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Editing;
using Hammock.App.Resources;
using Hammock.Model.Editing;
using Hammock.Services;
using Hammock.Services.Csv;
using Hammock.Services.Layouts;
using Hammock.Services.Looks;
using Hammock.Services.Preferences;
using Hammock.Services.Projects;
using Hammock.Services.Snapshots;
using Hammock.Services.Updates;

namespace Hammock.App.ViewModels;

/// <summary>
/// The main window: the start page when no project is open, the project when one is. Owns the open
/// <see cref="ProjectSession"/>, the Edit menu's undo/redo, the save status and messages.
/// </summary>
internal sealed partial class MainWindowViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IDialogs _dialogs;
    private readonly RecentProjects _recent;
    private readonly string _projects;
    private readonly TimeProvider _time;
    private readonly string? _crashLog;

    /// <param name="preferences">The person's preferences; kept only in memory when not given.</param>
    /// <param name="updater">What updates Hammock; none (this copy can't update itself) when not given.</param>
    /// <param name="recipes">The person's look recipes; kept only in memory when not given.</param>
    /// <param name="layouts">The starting layouts; none that come with Hammock, and the person's only in memory, when not given.</param>
    /// <param name="projects">The folder new projects are made in unless another is chosen; Hammock in the person's documents when not given.</param>
    /// <param name="crashLog">The file crashes are written to, for Help → Show Crash Log.</param>
    public MainWindowViewModel(IDialogs dialogs, RecentProjects recent, TimeProvider? time = null, PreferencesStore? preferences = null,
        IAppUpdater? updater = null, RecipeLibrary? recipes = null, string? crashLog = null, LayoutLibrary? layouts = null, string? projects = null)
    {
        _crashLog = crashLog;
        Recipes = recipes ?? new RecipeLibrary(null);
        Layouts = layouts ?? new LayoutLibrary(null);
        _projects = projects ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), Strings.AppTitle);
        _dialogs = dialogs;
        _recent = recent;
        _time = time ?? TimeProvider.System;
        Preferences = preferences ?? new PreferencesStore(null);
        Preferences.Changed += (_, _) =>
        {
            OnPropertyChanged(nameof(ArtboardFilled));
            OnPropertyChanged(nameof(DragNumbersAcross));
            OnPropertyChanged(nameof(ArtboardBrush));
            OnPropertyChanged(nameof(ShowRulers));
            OnPropertyChanged(nameof(ShowGuides));
            OnPropertyChanged(nameof(LockGuides));
            OnPropertyChanged(nameof(ShowNodeEditor));
        };
        Updates = new UpdatesViewModel(new AppUpdates(updater ?? NoUpdater.Instance, _time), PrepareRestartAsync);
        _fade.Tick += (_, _) => FadeMessage();
        RefreshRecent();
    }

    public PreferencesStore Preferences { get; }

    /// <summary>The person's own look recipes, the same for every project (ADR 0045).</summary>
    public RecipeLibrary Recipes { get; }

    /// <summary>The starting layouts: Hammock's and the person's own, the same for every project (ADR 0056).</summary>
    public LayoutLibrary Layouts { get; }

    /// <summary>The update bar and Help → Check for Updates.</summary>
    public UpdatesViewModel Updates { get; }

    /// <summary>Checks for a newer Hammock if the person wants that at start (the window calls this once it shows).</summary>
    public Task CheckForUpdatesOnStartAsync() =>
        Preferences.Current.CheckForUpdates ? Updates.CheckOnStartAsync() : Task.CompletedTask;

    /// <summary>Whether the design canvas fills the card's sheet (otherwise it only outlines it).</summary>
    /// <summary>Number boxes are dragged left and right rather than up and down (a preference).</summary>
    public bool DragNumbersAcross => Preferences.Current.NumberDrag == NumberDrag.LeftRight;

    public bool ArtboardFilled => Preferences.Current.Artboard == ArtboardStyle.Filled;

    /// <summary>The artboard's colour; null for the theme's accent, which only the view knows.</summary>
    public IBrush? ArtboardBrush => Preferences.Current.ArtboardColour is { } hex ? new SolidColorBrush(Color.Parse(hex)) : null;

    /// <summary>View → Rulers (Ctrl+R): rulers along the design canvas, for dragging out guides. Kept as a preference.</summary>
    public bool ShowRulers
    {
        get => Preferences.Current.ShowRulers;
        set => Preferences.Set(Preferences.Current with { ShowRulers = value });
    }

    /// <summary>View → Guides (Ctrl+;): whether templates' ruler guides show and snap.</summary>
    public bool ShowGuides
    {
        get => Preferences.Current.ShowGuides;
        set => Preferences.Set(Preferences.Current with { ShowGuides = value });
    }

    /// <summary>View → Lock Guides (Ctrl+Alt+;): guides stay put, and clicks go to the layers under them.</summary>
    public bool LockGuides
    {
        get => Preferences.Current.LockGuides;
        set => Preferences.Set(Preferences.Current with { LockGuides = value });
    }

    /// <summary>View → Node Editor (Ctrl+Alt+N): the node panel under the design canvas, for layers' looks. Kept as a preference.</summary>
    public bool ShowNodeEditor
    {
        get => Preferences.Current.ShowNodeEditor;
        set => Preferences.Set(Preferences.Current with { ShowNodeEditor = value });
    }

    [RelayCommand]
    private void ToggleNodeEditor() => ShowNodeEditor = !ShowNodeEditor;

    [RelayCommand]
    private void ToggleRulers() => ShowRulers = !ShowRulers;

    [RelayCommand]
    private void ToggleGuides() => ShowGuides = !ShowGuides;

    [RelayCommand]
    private void ToggleLockGuides() => LockGuides = !LockGuides;

    public ObservableCollection<RecentProject> Recent { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProject), nameof(Title))]
    private ProjectViewModel? _project;

    /// <summary>A message for the person: an error, or why something didn't happen. Null when there is none.</summary>
    [ObservableProperty]
    private string? _message;

    /// <summary>The message says what was done, not what went wrong, and looks it.</summary>
    [ObservableProperty]
    private bool _messageIsNews;

    /// <summary>How long a message that fades stays.</summary>
    public static readonly TimeSpan FadeAfter = TimeSpan.FromSeconds(6);

    private readonly Avalonia.Threading.DispatcherTimer _fade = new() { Interval = FadeAfter };
    private bool _messageFades;

    [ObservableProperty]
    private string _saveStatus = "";

    [ObservableProperty]
    private bool _saveFailed;

    public bool HasProject => Project is not null;

    /// <summary>Which mode tab is open: 0 for Cards, 1 for Design.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCardsMode), nameof(IsDesignMode))]
    private int _mode;

    public bool IsCardsMode => Mode == 0;

    public bool IsDesignMode => Mode == 1;

    public string Title => Project is null ? Strings.AppTitle : Wording.Format(Strings.WindowTitle, Project.Name);

    // The path the pen is drawing in Design, which undo and redo then work on, a point at a time.
    private DesignViewModel? DrawingPath => IsDesignMode && Project?.Design is { IsDrawingPath: true } design ? design : null;

    public string UndoText => DrawingPath is not null ? Wording.Format(Strings.Menu_UndoWhat, Strings.Edit_PenPoint) : Project?.Document.UndoLabel is { } l ? Wording.Format(Strings.Menu_UndoWhat, EditLabelText.For(l)) : Strings.Menu_Undo;

    public string RedoText => DrawingPath is { } drawing ? drawing.CanRedoPen ? Wording.Format(Strings.Menu_RedoWhat, Strings.Edit_PenPoint) : Strings.Menu_Redo : Project?.Document.RedoLabel is { } l ? Wording.Format(Strings.Menu_RedoWhat, EditLabelText.For(l)) : Strings.Menu_Redo;

    [RelayCommand]
    private async Task NewProjectAsync()
    {
        await using var game = new NewGameViewModel(_dialogs, Layouts, () => new ExampleGame(ShippedProjects.Example(), Strings.DefaultSetName), _projects);
        while (await _dialogs.NewGameAsync(game))
        {
            ProjectSession session;
            try
            {
                session = await game.CreateAsync(_time);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Back to the window, with everything as it was: another folder may do.
                game.Message = Wording.Format(Strings.Error_CreateFailed, e.Message);
                continue;
            }

            await ShowAsync(session);
            Mode = game.Route == NewGameRoute.Empty ? 0 : 1;
            ShowsNextSteps = game.Route != NewGameRoute.Empty;
            return;
        }
    }

    // --- What to try in a project just made ---

    /// <summary>The bar with three things to try next is showing: after New Project, until it is closed.</summary>
    [ObservableProperty]
    private bool _showsNextSteps;

    /// <summary>Selects the layer that colours the card's frame, so its colour is there to change.</summary>
    [RelayCommand]
    private void TryColours()
    {
        Mode = 1;
        if (Project?.Design is { Session.Template: { } template } design)
        {
            var frame = template.Bindings.FirstOrDefault(b => b.Property == Model.Templates.BoundProperty.Fill)?.Layer
                ?? template.AllLayers().FirstOrDefault(l => l is Model.Templates.RectangleLayer)?.Id;
            if (frame is { } id)
            {
                design.SelectLayers([id]);
            }
        }
    }

    [RelayCommand]
    private void DismissNextSteps() => ShowsNextSteps = false;

    [RelayCommand]
    private async Task OpenProjectAsync()
    {
        if (await _dialogs.PickProjectFolderAsync(Strings.Dialog_OpenProjectFolder) is { } folder)
        {
            await OpenAsync(folder);
        }
    }

    [RelayCommand]
    private Task OpenRecentAsync(RecentProject recent) => OpenAsync(recent.Path);

    public async Task OpenAsync(string folder) => await RunAsync(() => ProjectSession.Open(folder, _time));

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task CloseProjectAsync()
    {
        if (Project is { } open)
        {
            Project = null;
            await open.DisposeAsync();
        }

        SaveStatus = "";
        ShowsNextSteps = false;
        RefreshMenus();
    }

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private void Undo()
    {
        if (DrawingPath?.Session?.UndoPen() != true)
        {
            Project?.Document.Undo();
        }
    }

    [RelayCommand(CanExecute = nameof(CanRedo))]
    private void Redo()
    {
        if (DrawingPath?.Session?.RedoPen() != true)
        {
            Project?.Document.Redo();
        }
    }

    private bool CanUndo() => DrawingPath is not null || Project?.Document.CanUndo == true;

    private bool CanRedo() => DrawingPath is { } drawing ? drawing.CanRedoPen : Project?.Document.CanRedo == true;

    partial void OnModeChanged(int value) => RefreshMenus();

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task EditFieldsAsync()
    {
        if (Project is { } p)
        {
            await _dialogs.ShowFieldsEditorAsync(new FieldsEditorViewModel(p.Session.Commands, _dialogs, ShowError));
        }
    }

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task TakeSnapshotAsync()
    {
        if (Project is not { } p)
        {
            return;
        }

        try
        {
            var changes = await p.Session.ChangesSinceSnapshotAsync();
            if (changes is { IsEmpty: true })
            {
                ShowError(Strings.Snapshot_NothingNew);
                return;
            }

            var message = await _dialogs.PromptAsync(Strings.Snapshot_Title, Strings.Snapshot_Label, SnapshotText.Suggest(changes, p.Document.Current),
                m => string.IsNullOrWhiteSpace(m) ? Strings.Name_Empty : null);
            if (message is null)
            {
                return;
            }

            await p.Session.TakeSnapshotAsync(message);
            SaveStatus = Strings.Snapshot_Taken;
        }
        catch (Exception e) when (e is SnapshotException or ProjectOpenException)
        {
            ShowFailure(Wording.Format(Strings.Error_SnapshotFailed, e.Message));
        }
    }

    /// <summary>Find and Replace in the cards' text (Ctrl+H).</summary>
    [RelayCommand(CanExecute = nameof(HasProject))]
    private Task FindReplaceAsync() =>
        Project is { } p ? _dialogs.ShowFindReplaceAsync(new FindReplaceViewModel(p)) : Task.CompletedTask;

    [RelayCommand]
    private Task ShowPreferencesAsync() => _dialogs.ShowPreferencesAsync(new PreferencesViewModel(Preferences));

    /// <summary>Help: opens the guide at a place in it, or where it was last (null).</summary>
    [RelayCommand]
    private void ShowGuide(string? place) => _dialogs.ShowGuide(place);

    /// <summary>Help → Recipe Cards: a new copy of the deck with a card for every ready-made effect, in the folder new projects go in, open in Design.</summary>
    [RelayCommand]
    private async Task ShowRecipeCardsAsync()
    {
        ProjectSession session;
        try
        {
            session = new ExampleGame(ShippedProjects.RecipeCards()).Create(ProjectPlace.Inside(_projects, Strings.RecipeCards_Name), Strings.RecipeCards_Name, _time);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowFailure(Wording.Format(Strings.Error_CreateFailed, e.Message));
            return;
        }

        await ShowAsync(session);
        Mode = 1;
        Show(Wording.Format(Strings.RecipeCards_Opened, session.Path), fades: false, news: true);
    }

    /// <summary>Help → Show Crash Log: shows the folder it is in, for sending the file along with a report.</summary>
    [RelayCommand]
    private async Task ShowCrashLogAsync()
    {
        if (_crashLog is null || !File.Exists(_crashLog))
        {
            ShowError(Strings.CrashLog_None);
        }
        else if (Path.GetDirectoryName(_crashLog) is { } folder && !await _dialogs.ShowFolderAsync(folder))
        {
            ShowError(Wording.Format(Strings.Error_ShowFolder, folder));
        }
    }

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task ShowHistoryAsync()
    {
        if (Project is { } p)
        {
            var history = new HistoryViewModel(p.Session, _dialogs, ShowError);
            if (await history.LoadAsync())
            {
                await _dialogs.ShowHistoryAsync(history);
            }
        }
    }

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task ImportCsvAsync()
    {
        if (Project is not { } p || await _dialogs.PickCsvToOpenAsync(Strings.Dialog_ImportCsv) is not { } file)
        {
            return;
        }

        try
        {
            var import = ImportViewModel.Load(file, p.Document, p.SelectedSet?.Id ?? p.Document.Current.Sets[0].Id);
            if (await _dialogs.ShowImportAsync(import) && import.Plan is { CanApply: true } plan)
            {
                p.Document.Edit(Services.Editing.EditLabels.ImportCsv, plan.Apply);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CsvSheetException or InvalidEditException)
        {
            ShowFailure(Wording.Format(Strings.Error_ImportFailed, e.Message));
        }
    }

    [RelayCommand(CanExecute = nameof(HasProject))]
    private async Task ExportCsvAsync()
    {
        if (Project is not { } p || await _dialogs.PickCsvToSaveAsync(Strings.Dialog_ExportCsv, p.Name + ".csv") is not { } file)
        {
            return;
        }

        try
        {
            await File.WriteAllBytesAsync(file, CsvExport.Write(p.Document.Current, null, Wording.Culture, Wording.YesNo));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowFailure(Wording.Format(Strings.Error_ExportFailed, e.Message));
        }
    }

    [RelayCommand]
    private void DismissMessage()
    {
        _fade.Stop();
        Message = null;
    }

    /// <summary>
    /// Says why something didn't happen. It fades after <see cref="FadeAfter"/>, or sooner when the person moves on
    /// (switches tools): it explains the moment, and the moment passes (the lead's choice, 2026-12-22).
    /// </summary>
    public void ShowError(string message) => Show(message, fades: true);

    /// <summary>Says that something failed that the person must know about, such as a save: it stays until closed.</summary>
    public void ShowFailure(string message) => Show(message, fades: false);

    /// <summary>Takes away a message that fades, now; one that stays is left alone.</summary>
    public void FadeMessage()
    {
        if (_messageFades && Message is not null)
        {
            DismissMessage();
        }
    }

    private void Show(string message, bool fades, bool news = false)
    {
        _fade.Stop();
        (Message, MessageIsNews) = (message, news);
        _messageFades = fades;
        if (fades)
        {
            _fade.Start();
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Project is { } p)
        {
            await p.DisposeAsync();
        }
    }

    // Before restarting into an update: saves the open project and closes it, so nothing is lost, and has the new
    // version open it again. Called off (null) when the project won't save; the error is already showing.
    private async Task<RestartPlan?> PrepareRestartAsync()
    {
        if (Project is not { } p)
        {
            return new RestartPlan([]);
        }

        await p.Session.Autosaver.FlushAsync();
        if (p.Session.Autosaver.State == SaveState.Failed)
        {
            return null;
        }

        var folder = p.Session.Path;
        await CloseProjectAsync();
        return new RestartPlan([folder]);
    }

    // Opens or creates a project, closing the current one first; any failure becomes a message.
    private async Task RunAsync(Func<ProjectSession> open)
    {
        ProjectSession session;
        try
        {
            session = open();
        }
        catch (ProjectOpenException e)
        {
            ShowFailure(Wording.Format(Strings.Error_OpenFailed, Wording.Of(e.Problem), e.File ?? "", string.Join(" ", e.Details)));
            return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ShowFailure(Wording.Format(Strings.Error_CreateFailed, e.Message));
            return;
        }

        await ShowAsync(session);
    }

    // Shows a project in place of the one that is open.
    private async Task ShowAsync(ProjectSession session)
    {
        await CloseProjectAsync();
        DismissMessage();
        var project = new ProjectViewModel(session, _dialogs, ShowError, FadeMessage, Preferences, Recipes, Layouts);
        project.Document.HistoryChanged += (_, _) => RefreshMenus();
        project.Design.DrawingPathChanged += (_, _) => RefreshMenus();
        project.DesignRequested += (_, _) => Mode = 1;
        project.Document.Changed += (_, _) => OnPropertyChanged(nameof(Title));
        session.Autosaver.StateChanged += (_, state) => Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowSaveState(state));
        session.Autosaver.SaveFailed += (_, e) => Avalonia.Threading.Dispatcher.UIThread.Post(() => ShowFailure(Wording.Format(Strings.Error_SaveFailed, e.Message)));
        Project = project;
        ShowSaveState(SaveState.Saved);
        _recent.Add(session.Path, session.Document.Current.Name, _time.GetUtcNow());
        RefreshRecent();
        RefreshMenus();
    }

    private void ShowSaveState(SaveState state)
    {
        SaveFailed = state == SaveState.Failed;
        SaveStatus = state switch
        {
            SaveState.Saved => Strings.Save_Saved,
            SaveState.Pending or SaveState.Saving => Strings.Save_Saving,
            _ => Strings.Save_Failed,
        };
    }

    private void RefreshRecent()
    {
        Recent.Clear();
        foreach (var item in _recent.Items)
        {
            Recent.Add(item);
        }
    }

    private void RefreshMenus()
    {
        OnPropertyChanged(nameof(UndoText));
        OnPropertyChanged(nameof(RedoText));
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        CloseProjectCommand.NotifyCanExecuteChanged();
        EditFieldsCommand.NotifyCanExecuteChanged();
        ImportCsvCommand.NotifyCanExecuteChanged();
        TakeSnapshotCommand.NotifyCanExecuteChanged();
        ShowHistoryCommand.NotifyCanExecuteChanged();
        ExportCsvCommand.NotifyCanExecuteChanged();
        FindReplaceCommand.NotifyCanExecuteChanged();
    }
}
