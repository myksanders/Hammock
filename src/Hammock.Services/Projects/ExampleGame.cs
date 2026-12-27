using Hammock.Model;
using Hammock.Persistence;

namespace Hammock.Services.Projects;

/// <summary>
/// A small finished game a new person can take apart, the example or the recipe cards: an ordinary project with its fonts, and the pictures of its cards. Making
/// one writes a copy, art included, so nothing it needs is anywhere else.
/// </summary>
public sealed class ExampleGame
{
    /// <summary>The folder of the pictures, among the example's files and in a project made from it.</summary>
    public const string ArtFolder = "art";

    private readonly IReadOnlyDictionary<string, byte[]> _files;

    /// <param name="setName">What its set is called, when not as in the files.</param>
    /// <param name="files">A project folder's files by path, and its cards' pictures under <see cref="ArtFolder"/>.</param>
    public ExampleGame(IReadOnlyDictionary<string, byte[]> files, string? setName = null)
    {
        ArgumentNullException.ThrowIfNull(files);
        _files = files;
        var (project, _) = ProjectReader.Decode(
            ProjectReader.ReadFiles(files.Where(f => ProjectFormat.IsProjectFile(f.Key)).ToDictionary(StringComparer.Ordinal)), ProjectFormat.Migrations);
        Project = setName is null ? project : project with { Sets = project.Sets.SetItem(0, project.Sets[0] with { Name = setName }) };
    }

    public Project Project { get; }

    /// <summary>The example's font files: a name and the content.</summary>
    public IEnumerable<KeyValuePair<string, byte[]>> Fonts => In(ProjectFormat.FontsFolder);

    /// <summary>The cards' pictures, by file name.</summary>
    public IEnumerable<KeyValuePair<string, byte[]>> Art => In(ArtFolder);

    /// <summary>Makes a project of it in a new or empty folder. Throws <see cref="IOException"/> when it can't be written.</summary>
    public ProjectSession Create(string path, string name, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(name);
        var art = Path.Combine(Path.GetFullPath(path), ArtFolder);
        var session = ProjectSession.Create(path, Project with { Name = name.Trim(), Art = Project.Art with { Folder = art } }, time);
        foreach (var (file, bytes) in Fonts)
        {
            session.Fonts.Add(file, bytes);
        }

        Directory.CreateDirectory(art);
        foreach (var (file, bytes) in Art)
        {
            File.WriteAllBytes(Path.Combine(art, file), bytes);
        }

        return session;
    }

    private IEnumerable<KeyValuePair<string, byte[]>> In(string folder) =>
        _files.Where(f => f.Key.StartsWith(folder + "/", StringComparison.Ordinal)).Select(f => KeyValuePair.Create(f.Key[(folder.Length + 1)..], f.Value));
}
