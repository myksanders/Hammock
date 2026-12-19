using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Persistence;
using Hammock.Services.Editing;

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
        Autosaver = new Autosaver(Document, folder, time);
    }

    internal ProjectFolder Folder { get; }

    /// <summary>The project's folder on disk.</summary>
    public string Path => Folder.Path;

    public Document Document { get; }

    public ProjectCommands Commands { get; }

    public Autosaver Autosaver { get; }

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

    public ValueTask DisposeAsync() => Autosaver.DisposeAsync();
}
