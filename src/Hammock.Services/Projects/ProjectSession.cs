using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Persistence;
using Hammock.Services.Art;
using Hammock.Services.Editing;
using Hammock.Services.Snapshots;

namespace Hammock.Services.Projects;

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
        new(ProjectFolder.Create(path, Project.Create(name.Trim(), firstSetName.Trim())), time);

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
