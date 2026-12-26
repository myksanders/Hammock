using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Persistence;
using Hammock.Services.Art;
using Hammock.Services.Editing;
using Hammock.Services.Layouts;
using Hammock.Services.Snapshots;

namespace Hammock.Services.Projects;

/// <summary>A template made from a starting layout, and whether fonts were added to the project with it.</summary>
public sealed record AddedLayout(TemplateId Template, bool FontsAdded);

/// <summary>
/// One open project: its folder, its document and undo history, its commands and its autosaver. Create and
/// use it on the UI thread; dispose it (which waits for the last save) when the project closes.
/// </summary>
public sealed class ProjectSession : IAsyncDisposable
{
    private ProjectSession(ProjectFolder folder, TimeProvider? time)
    {
        Folder = folder;
        Document = new Document(folder.Saved);
        Commands = new ProjectCommands(Document);
        Templates = new TemplateCommands(Document);
        Swatches = new SwatchCommands(Document);
        ParagraphStyles = new ParagraphStyleCommands(Document);
        Symbols = new SymbolCommands(Document);
        Keywords = new KeywordCommands(Document);
        TextRules = new TextRuleCommands(Document);
        Autosaver = new Autosaver(Document, folder, time);
        Snapshots = new ProjectSnapshots(folder.Path, time);
        Fonts = new ProjectFonts(folder.Path);
        Assets = new ProjectAssets(folder.Path);
        Art = new ArtCommands(Document);
        ArtSeen = new ArtSeen(folder.Path);
        PrintSetups = new PrintSetupCommands(Document);
        Profiles = new ProjectProfiles(folder.Path);
    }

    internal ProjectFolder Folder { get; }

    /// <summary>The project's folder on disk.</summary>
    public string Path => Folder.Path;

    public Document Document { get; }

    public ProjectCommands Commands { get; }

    /// <summary>The template designer's commands.</summary>
    public TemplateCommands Templates { get; }

    public SwatchCommands Swatches { get; }

    public ParagraphStyleCommands ParagraphStyles { get; }

    /// <summary>The symbol library: what <c>{Name}</c> in card text shows (ADR 0030).</summary>
    public SymbolCommands Symbols { get; }

    /// <summary>The keyword glossary: words card text styles by itself, with their reminder text (ADR 0031).</summary>
    public KeywordCommands Keywords { get; }

    public TextRuleCommands TextRules { get; }

    public Autosaver Autosaver { get; }

    public ProjectSnapshots Snapshots { get; }

    /// <summary>The project's own font files.</summary>
    public ProjectFonts Fonts { get; }

    /// <summary>The project's pictures, copied in when placed.</summary>
    public ProjectAssets Assets { get; }

    /// <summary>Card art links: the art folder, the file name pattern, and cards linked or placed by hand.</summary>
    public ArtCommands Art { get; }

    /// <summary>How each card art file looked when last seen, to tell which changed.</summary>
    public ArtSeen ArtSeen { get; }

    /// <summary>The project's own print setups (ADR 0041); the starting ones are fixed.</summary>
    public PrintSetupCommands PrintSetups { get; }

    /// <summary>The project's print profiles, copied in when added.</summary>
    public ProjectProfiles Profiles { get; }

    /// <summary>Opens a project folder. Throws <see cref="ProjectOpenException"/> with the reason if it can't.</summary>
    public static ProjectSession Open(string path, TimeProvider? time = null)
    {
        try
        {
            return new(ProjectFolder.Open(path), time);
        }
        catch (ProjectLoadException e)
        {
            throw ProjectOpenException.From(e);
        }
    }

    /// <summary>Creates a new project, with one empty set, in a new or empty folder.</summary>
    public static ProjectSession Create(string path, string name, string firstSetName, TimeProvider? time = null) =>
        Create(path, Project.Create(name.Trim(), firstSetName.Trim()), time);

    /// <summary>Creates a project that has something in it already, in a new or empty folder.</summary>
    public static ProjectSession Create(string path, Project project, TimeProvider? time = null) => new(ProjectFolder.Create(path, project), time);

    /// <summary>
    /// Makes a template from a starting layout (ADR 0056) for a set. The fonts and pictures it uses are copied into the project
    /// first; the template, with the fields and swatches it needs, is one undoable edit. Undoing it leaves the files, as
    /// undoing any placed picture does. Throws <see cref="IOException"/> when the files can't be written.
    /// </summary>
    public AddedLayout AddLayout(SetId set, StartingLayout layout, IReadOnlyList<FieldMatch> matches, string name)
    {
        ArgumentNullException.ThrowIfNull(layout);
        var cards = Document.Current.FindSet(set) ?? throw new KeyNotFoundException($"Set {set} doesn't exist.");
        var fonts = false;
        var pictures = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (path, bytes) in layout.Files)
        {
            if (path.StartsWith(ProjectFormat.FontsFolder + "/", StringComparison.Ordinal))
            {
                fonts |= Fonts.Add(System.IO.Path.GetFileName(path), bytes) == AddFontResult.Added;
            }
            else if (path.StartsWith(ProjectFormat.AssetsFolder + "/", StringComparison.Ordinal) && Assets.Add(System.IO.Path.GetFileName(path), bytes) is { } asset)
            {
                pictures[path[(ProjectFormat.AssetsFolder.Length + 1)..]] = asset;
            }
        }

        var fitted = LayoutFit.Fit(Document.Current, cards, layout, matches, Templates.FreeName(name.Trim()), pictures);
        Document.Edit(EditLabels.NewTemplate, t => fitted.AddTo(t, set));
        return new AddedLayout(fitted.Front.Id, fonts);
    }

    /// <summary>
    /// A starting layout of one of the project's templates, carrying <paramref name="fontFiles"/> (the project's files its text
    /// is set in) and the pictures it shows. None of the project's cards go into it.
    /// </summary>
    public StartingLayout MakeLayout(TemplateId template, string name, IEnumerable<string> fontFiles) =>
        StartingLayout.Make(
            Document.Current, template, name,
            fontFiles.Select(f => KeyValuePair.Create(System.IO.Path.GetFileName(f), File.ReadAllBytes(f))),
            asset => Assets.PathOf(asset) is { } path && File.Exists(path) ? File.ReadAllBytes(path) : null);

    /// <summary>
    /// What changed since the latest snapshot, worked out off the UI thread; null when there is no snapshot yet.
    /// </summary>
    public async Task<ChangeSummary?> ChangesSinceSnapshotAsync()
    {
        var current = Document.Current;
        return await Task.Run(() => Snapshots.ReadLatest() is { } latest ? ChangeSummary.Between(latest, current) : null);
    }

    /// <summary>Takes a snapshot of the project as it is now, off the UI thread.</summary>
    public async Task<SnapshotResult> TakeSnapshotAsync(string message)
    {
        var current = Document.Current;
        return await Task.Run(() => Snapshots.Take(current, message));
    }

    /// <summary>
    /// Restores a snapshot as one undoable edit. If the project has changed since the latest snapshot, that state
    /// is snapshotted first (with <paramref name="safetyMessage"/>), so restoring never loses work, even after
    /// the undo history is gone. The snapshot's graphics and fonts are written back too (after that safety
    /// snapshot, so the ones they replace are kept); undo brings back the model, not those files. Throws
    /// <see cref="ProjectOpenException"/> if the snapshot can't be read. Call on the UI thread.
    /// </summary>
    public async Task RestoreSnapshotAsync(string snapshotId, string safetyMessage)
    {
        var current = Document.Current;
        var (restored, wroteFiles) = await Task.Run(() =>
        {
            var snapshot = Snapshots.Read(snapshotId);
            var files = Snapshots.ReadOwnFiles(snapshotId);
            Snapshots.Take(current, safetyMessage);
            return (snapshot, OwnFiles.Restore(Path, files).Count > 0);
        });
        if (wroteFiles)
        {
            OwnFilesChanged?.Invoke(this, EventArgs.Empty);
        }
        if (!ReferenceEquals(Document.Current, current))
        {
            // Edited while the snapshot was being read: keep those edits too.
            Snapshots.Take(Document.Current, safetyMessage);
        }

        Commands.RestoreSnapshot(restored);
    }

    /// <summary>Restoring a snapshot wrote graphics or fonts back: what was loaded from them may be out of date.</summary>
    public event EventHandler? OwnFilesChanged;

    public ValueTask DisposeAsync() => Autosaver.DisposeAsync();
}
