using System.Text.Json;

namespace Hammock.Persistence;

/// <summary>
/// Replaces several files in a folder so that, whatever happens (a crash, a power cut), the folder ends up
/// either entirely as before or entirely as after, never a mix.
/// </summary>
/// <remarks>
/// <list type="number">
/// <item>Every new file is written next to its target as <c>name.hammock-new</c> and flushed to disk.</item>
/// <item>A journal listing the replacements and deletions is written (itself atomically) to
/// <c>.hammock/save-journal.json</c>. From this moment the save counts as done.</item>
/// <item>Each new file is moved over its target, deleted files are removed, and the journal is deleted.</item>
/// </list>
/// <see cref="Recover"/> runs before every open: with a journal it finishes step 3; without one it removes
/// leftover <c>.hammock-new</c> files, leaving the folder as it was before the interrupted save.
/// </remarks>
public static class AtomicCommit
{
    public const string NewSuffix = ".hammock-new";
    public static readonly string JournalFile = $"{ProjectFormat.WorkFolder}/save-journal.json";

    /// <summary>Writes <paramref name="writes"/> and removes <paramref name="deletes"/> (paths relative to <paramref name="folder"/>, forward slashes).</summary>
    public static void Commit(string folder, IReadOnlyDictionary<string, byte[]> writes, IReadOnlyCollection<string> deletes)
    {
        Prepare(folder, writes, deletes);
        Recover(folder);
    }

    /// <summary>Steps 1 and 2: after this returns, the save will complete even if the process dies now.</summary>
    internal static void Prepare(string folder, IReadOnlyDictionary<string, byte[]> writes, IReadOnlyCollection<string> deletes)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentNullException.ThrowIfNull(writes);
        ArgumentNullException.ThrowIfNull(deletes);
        foreach (var path in writes.Keys.Concat(deletes))
        {
            CheckRelative(path);
        }

        foreach (var (path, bytes) in writes)
        {
            WriteDurably(Full(folder, path + NewSuffix), bytes);
        }

        var journal = JsonSerializer.SerializeToUtf8Bytes(new Journal([.. writes.Keys], [.. deletes]), JournalContext.Default.Journal);
        var journalPath = Full(folder, JournalFile);
        WriteDurably(journalPath + NewSuffix, journal);
        File.Move(journalPath + NewSuffix, journalPath, overwrite: true);
    }

    /// <summary>Completes or discards an interrupted save. Safe to run at any time; does nothing on a clean folder.</summary>
    public static void Recover(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        var journalPath = Full(folder, JournalFile);
        if (File.Exists(journalPath))
        {
            var journal = JsonSerializer.Deserialize(File.ReadAllBytes(journalPath), JournalContext.Default.Journal)
                ?? throw new InvalidDataException("The save journal is empty.");
            foreach (var path in journal.Writes)
            {
                CheckRelative(path);
                var pending = Full(folder, path + NewSuffix);
                if (File.Exists(pending))
                {
                    File.Move(pending, Full(folder, path), overwrite: true);
                }
            }

            foreach (var path in journal.Deletes)
            {
                CheckRelative(path);
                File.Delete(Full(folder, path));
            }

            File.Delete(journalPath);
        }

        // Without a journal, any pending file belongs to a save that never reached step 2: discard it.
        foreach (var dir in ProjectFormat.ItemFolders.Select(f => Full(folder, f)).Append(folder).Append(Full(folder, ProjectFormat.WorkFolder)))
        {
            if (Directory.Exists(dir))
            {
                foreach (var leftover in Directory.EnumerateFiles(dir, "*" + NewSuffix))
                {
                    File.Delete(leftover);
                }
            }
        }
    }

    private static void WriteDurably(string path, byte[] bytes)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.None);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
    }

    private static string Full(string folder, string relative) => Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));

    // Paths come from Hammock itself, but a journal is a file on disk: never let one point outside the project.
    private static void CheckRelative(string path)
    {
        if (path.Length == 0 || Path.IsPathRooted(path) || path.Contains('\\', StringComparison.Ordinal)
            || path.Split('/').Any(part => part is "" or "." or ".."))
        {
            throw new InvalidDataException($"\"{path}\" is not a path inside the project.");
        }
    }

    internal sealed record Journal(List<string> Writes, List<string> Deletes);
}

[System.Text.Json.Serialization.JsonSerializable(typeof(AtomicCommit.Journal))]
[System.Text.Json.Serialization.JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = System.Text.Json.Serialization.JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class JournalContext : System.Text.Json.Serialization.JsonSerializerContext;
