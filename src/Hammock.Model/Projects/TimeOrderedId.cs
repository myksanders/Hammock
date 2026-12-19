namespace Hammock.Model.Projects;

/// <summary>
/// Makes UUID v7 values that always sort in the order they were made within this process, even when many
/// are made in the same millisecond (a CSV import creates a hundred cards at once). Across processes and
/// machines they still sort by creation time to the millisecond.
/// </summary>
internal static class TimeOrderedId
{
    private static readonly Lock Gate = new();
    private static Guid _last;

    public static Guid Next()
    {
        var next = Guid.CreateVersion7();
        lock (Gate)
        {
            if (next.CompareTo(_last) <= 0)
            {
                next = Increment(_last);
            }

            _last = next;
            return next;
        }
    }

    /// <summary>
    /// The next value after <paramref name="id"/>: its random tail plus one. The tail is the last 7 bytes,
    /// which Guid compares last and byte by byte; the version and variant bits are left alone.
    /// </summary>
    private static Guid Increment(Guid id)
    {
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes);
        for (var i = 15; i >= 9; i--)
        {
            if (++bytes[i] != 0)
            {
                break;
            }
        }

        return new Guid(bytes);
    }
}
