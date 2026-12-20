using Hammock.Imaging;
using Hammock.Rendering;

namespace Hammock.App.Drawing;

/// <summary>
/// Pictures (the project's own, or card art), decoded on background threads at the size the screen needs and kept for redrawing.
/// Asking for a picture that isn't ready starts reading it and answers null (the card shows a placeholder for a
/// moment); <see cref="Changed"/> says when it is ready, so the card can be drawn again. Belongs to the UI thread.
/// </summary>
/// <remarks>
/// Pictures dropped from the cache aren't disposed here: the render thread may still be drawing a card with one.
/// The garbage collector frees them once nothing holds them.
/// </remarks>
internal sealed class PictureCache
{
    /// <summary>The longest side decoded for the screen: plenty for a card zoomed in, small enough to stay quick.</summary>
    public const int LargestSide = 4096;

    private const int SmallestSide = 64;

    private readonly Func<string, int, SourceImage> _read;
    private readonly SynchronizationContext _ui;
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <param name="pathOf">Where a picture's file is, or null when its name is no good.</param>
    /// <param name="ui">The UI thread, where finished pictures are handed back.</param>
    public PictureCache(Func<string, string?> pathOf, SynchronizationContext ui)
        : this((name, side) => PictureFiles.Read(pathOf(name) ?? throw new UnreadablePictureException(name, "not a usable name"), side), ui)
    {
        ArgumentNullException.ThrowIfNull(pathOf);
    }

    /// <param name="read">Reads a picture by its name at a size, on a background thread; throws <see cref="UnreadablePictureException"/> when it can't.</param>
    /// <param name="ui">The UI thread, where finished pictures are handed back.</param>
    public PictureCache(Func<string, int, SourceImage> read, SynchronizationContext ui)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(ui);
        (_read, _ui) = (read, ui);
    }

    /// <summary>A picture finished reading (or turned out to be missing): cards that show it should be drawn again.</summary>
    public event EventHandler? Changed;

    /// <summary>
    /// The picture with at least <paramref name="side"/> pixels on its longer side (or all it has), or null while it
    /// is being read or when it can't be. A smaller copy already read is returned while a bigger one is read.
    /// </summary>
    public SourceImage? Get(string asset, int side)
    {
        ArgumentNullException.ThrowIfNull(asset);
        var wanted = Bucket(side);
        if (!_entries.TryGetValue(asset, out var entry))
        {
            entry = new Entry();
            _entries[asset] = entry;
        }

        if (!entry.Missing && entry.Side < wanted && entry.Reading < wanted)
        {
            Read(asset, entry, wanted);
        }

        return entry.Image;
    }

    /// <summary>Whether the picture is known to be missing or unreadable.</summary>
    public bool IsMissing(string asset) => _entries.TryGetValue(asset, out var entry) && entry.Missing;

    /// <summary>Drops a picture whose file changed, so the next request reads it afresh.</summary>
    public void Forget(string asset)
    {
        if (_entries.Remove(asset))
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Drops every picture (the folder changed wholesale, such as when a snapshot is restored).</summary>
    public void Clear()
    {
        if (_entries.Count > 0)
        {
            _entries.Clear();
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Sizes go up in powers of two, so a small change of zoom or size doesn't read the file again.</summary>
    internal static int Bucket(int side)
    {
        var bucket = SmallestSide;
        while (bucket < side && bucket < LargestSide)
        {
            bucket *= 2;
        }

        return bucket;
    }

    private void Read(string asset, Entry entry, int side)
    {
        entry.Reading = side;
        _ = Task.Run(() =>
        {
            SourceImage? image = null;
            try
            {
                image = _read(asset, side);
            }
            catch (UnreadablePictureException)
            {
                // Missing or damaged: shown as a placeholder and marked.
            }

            _ui.Post(_ => Finish(asset, entry, side, image), null);
        });
    }

    private void Finish(string asset, Entry entry, int side, SourceImage? image)
    {
        // Forgotten while it was being read: the file changed, and a newer read will follow.
        if (!_entries.TryGetValue(asset, out var current) || current != entry || entry.Reading != side)
        {
            return;
        }

        entry.Reading = 0;
        if (image is null)
        {
            entry.Missing = true;
        }
        else
        {
            (entry.Image, entry.Side) = (image, side);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Entry
    {
        public SourceImage? Image { get; set; }

        /// <summary>The size asked for when <see cref="Image"/> was read (the picture itself may be smaller).</summary>
        public int Side { get; set; }

        /// <summary>The size being read now, or 0.</summary>
        public int Reading { get; set; }

        public bool Missing { get; set; }
    }
}
