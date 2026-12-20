using Hammock.Model.Editing;

namespace Hammock.Services.Snapshots;

/// <summary>One snapshot in a project's history, newest first in <see cref="ProjectSnapshots.List"/>.</summary>
/// <param name="Id">The snapshot's identity (a git commit ID). Stable: it never changes or gets reused.</param>
/// <param name="Message">What the person wrote when taking it.</param>
/// <param name="Changes">What changed since the snapshot before it.</param>
public sealed record Snapshot(string Id, string Message, DateTimeOffset When, string Author, SnapshotChanges Changes);

/// <summary>
/// What a snapshot changed compared with the one before it, counted from the files that differ. Cheap to
/// work out for a whole history; <see cref="ChangeSet.Compare"/> gives the full detail when needed.
/// </summary>
/// <param name="IsFirst">The first snapshot: everything in it is new, so the counts are of what it holds.</param>
/// <param name="FieldsChanged">Fields were added, removed, renamed, reordered or given other choices.</param>
/// <param name="ProjectChanged">The project's name or its sets changed.</param>
/// <param name="FilesChanged">Graphics or fonts in the project's own folders were added, changed or removed.</param>
public sealed record SnapshotChanges(bool IsFirst, int CardsAdded, int CardsChanged, int CardsRemoved, bool FieldsChanged, bool TemplatesChanged, bool ProjectChanged, bool FilesChanged = false);

/// <summary>Taking a snapshot found nothing new since the last one.</summary>
public enum SnapshotResult
{
    Taken,
    NothingChanged,
}

/// <summary>The snapshot store couldn't be read or written: a locked or damaged folder, a full disk.</summary>
public sealed class SnapshotException : Exception
{
    public SnapshotException()
    {
    }

    public SnapshotException(string message)
        : base(message)
    {
    }

    public SnapshotException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
