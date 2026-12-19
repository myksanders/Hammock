using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Hammock.Services.Projects;

/// <summary>A project opened recently.</summary>
public sealed record RecentProject(string Path, string Name, DateTimeOffset LastOpened);

/// <summary>
/// The projects opened most recently, newest first, kept in a small JSON file in the user's settings folder.
/// A missing or damaged file simply means an empty list: it is never worth an error.
/// </summary>
public sealed class RecentProjects
{
    public const int MaxCount = 10;
    private readonly string _file;

    public RecentProjects(string file)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (!Path.IsPathFullyQualified(file))
        {
            // A relative path would put the list wherever the app happened to be started.
            throw new ArgumentException("The recent projects file needs a full path.", nameof(file));
        }

        _file = file;
        Items = Load(file);
    }

    public ImmutableList<RecentProject> Items { get; private set; }

    /// <summary>Puts a project at the top of the list and saves the list.</summary>
    public void Add(string path, string name, DateTimeOffset when)
    {
        var full = System.IO.Path.GetFullPath(path);
        Items = Items.RemoveAll(p => SamePath(p.Path, full)).Insert(0, new RecentProject(full, name, when)).Take(MaxCount).ToImmutableList();
        Save();
    }

    public void Remove(string path)
    {
        Items = Items.RemoveAll(p => SamePath(p.Path, path));
        Save();
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(System.IO.Path.GetFullPath(a), System.IO.Path.GetFullPath(b),
            OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    private static ImmutableList<RecentProject> Load(string file)
    {
        try
        {
            return File.Exists(file)
                ? [.. JsonSerializer.Deserialize(File.ReadAllBytes(file), RecentContext.Default.ListRecentProject) ?? []]
                : [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return [];
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_file))!);
            var temp = _file + ".tmp";
            File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes([.. Items], RecentContext.Default.ListRecentProject));
            File.Move(temp, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The list is a convenience; failing to store it must never get in the way.
        }
    }
}

[JsonSerializable(typeof(List<RecentProject>))]
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class RecentContext : JsonSerializerContext;
