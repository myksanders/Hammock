using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hammock.Persistence;

namespace Hammock.Services.Art;

/// <summary>
/// What each card art file looked like when Hammock last saw it (its size and when it was saved), so the links
/// panel can say which art changed since. Kept in <c>.hammock/art-seen.json</c>: it belongs to this computer, not to
/// the project, and never goes into a snapshot. A file seen for the first time counts as seen, not changed.
/// Safe to use from any thread.
/// </summary>
public sealed class ArtSeen
{
    public const string FileName = "art-seen.json";

    private readonly string _file;
    private readonly Lock _lock = new();
    private readonly Dictionary<string, FileState> _seen;
    private bool _dirty;

    public ArtSeen(string projectFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectFolder);
        _file = Path.Combine(projectFolder, ProjectFormat.WorkFolder, FileName);
        _seen = Load(_file);
    }

    /// <summary>
    /// Whether the file differs from when it was last seen. A file not seen before is remembered as it is now, so it
    /// isn't "changed"; a file that can't be read isn't either (it is missing, which is said otherwise).
    /// </summary>
    public bool HasChanged(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (StateOf(path) is not { } now)
        {
            return false;
        }

        lock (_lock)
        {
            if (_seen.TryGetValue(path, out var then))
            {
                return then != now;
            }

            _seen[path] = now;
            _dirty = true;
            return false;
        }
    }

    /// <summary>Takes the files as they are now as seen: they no longer count as changed.</summary>
    public void Accept(IEnumerable<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        foreach (var path in paths)
        {
            var now = StateOf(path);
            lock (_lock)
            {
                if (now is { } state)
                {
                    _dirty |= !_seen.TryGetValue(path, out var then) || then != state;
                    _seen[path] = state;
                }
                else
                {
                    _dirty |= _seen.Remove(path);
                }
            }
        }
    }

    /// <summary>Writes what was seen to disk, if anything new was. A failure to write is ignored: it is only a convenience.</summary>
    public void Save()
    {
        byte[] bytes;
        lock (_lock)
        {
            if (!_dirty)
            {
                return;
            }

            var files = new JsonObject();
            foreach (var (path, state) in _seen.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                files[path] = new JsonObject { ["size"] = state.Size, ["modified"] = state.Modified.ToString("O", CultureInfo.InvariantCulture) };
            }

            bytes = JsonSerializer.SerializeToUtf8Bytes(new JsonObject { ["format"] = 1, ["files"] = files });
            _dirty = false;
        }

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
            var partial = _file + ".partial";
            File.WriteAllBytes(partial, bytes);
            File.Move(partial, _file, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            lock (_lock)
            {
                _dirty = true;
            }
        }
    }

    private static FileState? StateOf(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.Exists ? new FileState(info.Length, info.LastWriteTimeUtc) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    // A damaged or unreadable file starts afresh: at worst a changed picture isn't flagged once.
    private static Dictionary<string, FileState> Load(string file)
    {
        var seen = new Dictionary<string, FileState>(StringComparer.Ordinal);
        try
        {
            if (File.Exists(file) && JsonNode.Parse(File.ReadAllBytes(file))?["files"] is JsonObject files)
            {
                foreach (var (path, node) in files)
                {
                    if (node?["size"] is JsonValue size && size.TryGetValue<long>(out var length)
                        && node["modified"] is JsonValue modified && modified.TryGetValue<string>(out var text)
                        && DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time))
                    {
                        seen[path] = new FileState(length, time);
                    }
                }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            seen.Clear();
        }

        return seen;
    }

    private readonly record struct FileState(long Size, DateTime Modified);
}
