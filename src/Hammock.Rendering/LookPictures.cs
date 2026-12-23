using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Drawn looks kept between redraws (ADR 0044, 0047): a layer's picture is kept by what it was drawn from (its effect,
/// its drawing, the text and pictures that drawing used, the area, the resolution and the proof), so moving one node's
/// slider redraws that layer alone and every other layer comes from here. Safe to share between threads; the least
/// recently used pictures go once the kept pictures pass <see cref="MaxBytes"/>.
/// </summary>
/// <remarks>
/// A picture is lent out (<see cref="Get"/>) and freed as soon as it has been dropped and nobody is drawing with it, never
/// left to the garbage collector: Skia doesn't hold on to a picture it is drawing, so one freed by a finalizer on
/// another thread mid-drawing would crash the app.
/// </remarks>
public sealed class LookPictures(long maxBytes = 256L * 1024 * 1024) : IDisposable
{
    private readonly Lock _lock = new();
    private readonly Dictionary<Key, LinkedListNode<Entry>> _byKey = [];
    private readonly LinkedList<Entry> _recent = new();
    private long _bytes;
    private bool _disposed;

    public long MaxBytes { get; } = maxBytes;

    /// <summary>How many pictures are kept.</summary>
    public int Count
    {
        get
        {
            lock (_lock)
            {
                return _byKey.Count;
            }
        }
    }

    /// <summary>How many times a picture was drawn rather than found: for tests and measuring.</summary>
    public int Drawn { get; private set; }

    /// <summary>
    /// The picture of <paramref name="layer"/> through <paramref name="effect"/>, drawn now if it isn't kept, lent until
    /// the lease is disposed: it stays whole while it is drawn, even if it is dropped from here meanwhile.
    /// </summary>
    public Lease Get(Effect effect, IReadOnlyList<DrawOp> layer, RectD area, double pixelsPerPoint, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        var key = new Key(effect, [.. layer], area, pixelsPerPoint, sources.Proof, [.. Used(layer, sources)]);
        lock (_lock)
        {
            if (_byKey.TryGetValue(key, out var found))
            {
                _recent.Remove(found);
                _recent.AddFirst(found);
                return Lend(found.Value);
            }
        }

        // Drawn outside the lock, so other threads aren't held up; two may draw the same picture once.
        var image = EffectRaster.Render(effect, layer, area, pixelsPerPoint, sources);
        lock (_lock)
        {
            Drawn++;
            var entry = new Entry(key, image);
            if (_disposed || _byKey.ContainsKey(key))
            {
                // Not kept: freed once this drawing is done with it.
                entry.Dropped = true;
                return Lend(entry);
            }

            _byKey[key] = _recent.AddFirst(entry);
            _bytes += Bytes(image);
            while (_bytes > MaxBytes && _recent.Last is { } last && last != _recent.First)
            {
                Drop(last);
            }

            return Lend(entry);
        }
    }

    /// <summary>Drops every kept picture; those being drawn are freed when their drawing is done.</summary>
    public void Clear()
    {
        lock (_lock)
        {
            while (_recent.Last is { } last)
            {
                Drop(last);
            }
        }
    }

    /// <summary>Frees every kept picture (the project closing); pictures drawn from now on aren't kept.</summary>
    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
        }

        Clear();
    }

    // Under the lock.
    private Lease Lend(Entry entry)
    {
        entry.Users++;
        return new Lease(this, entry);
    }

    // Under the lock.
    private void Drop(LinkedListNode<Entry> node)
    {
        var entry = node.Value;
        _recent.Remove(node);
        _byKey.Remove(entry.Key);
        _bytes -= Bytes(entry.Image);
        entry.Dropped = true;
        if (entry.Users == 0)
        {
            entry.Image.Dispose();
        }
    }

    private void Return(Entry entry)
    {
        lock (_lock)
        {
            entry.Users--;
            if (entry.Dropped && entry.Users == 0)
            {
                entry.Image.Dispose();
            }
        }
    }

    /// <summary>A kept picture lent for drawing; dispose it once drawn.</summary>
    public sealed class Lease : IDisposable
    {
        private readonly LookPictures _owner;
        private Entry? _entry;

        internal Lease(LookPictures owner, Entry entry)
        {
            _owner = owner;
            _entry = entry;
            Image = entry.Image;
        }

        public SKImage Image { get; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _entry, null) is { } entry)
            {
                _owner.Return(entry);
            }
        }
    }

    internal sealed class Entry(Key key, SKImage image)
    {
        public Key Key { get; } = key;

        public SKImage Image { get; } = image;

        /// <summary>Leases not yet disposed.</summary>
        public int Users { get; set; }

        /// <summary>No longer kept: freed when the last lease goes.</summary>
        public bool Dropped { get; set; }
    }

    private static long Bytes(SKImage image) => 4L * image.Width * image.Height;

    // What the layer's drawing takes from the sources: the same drawing with a picture now read, or text laid out in a
    // font now found, is a different picture.
    private static IEnumerable<object?> Used(IEnumerable<DrawOp> ops, IRenderSources sources)
    {
        foreach (var op in ops)
        {
            switch (op)
            {
                case TextOp t:
                    yield return sources.Text(t);
                    break;
                case ImageOp i:
                    yield return sources.Asset(i.Asset);
                    break;
                case ArtOp a:
                    yield return sources.Art(a.Card);
                    break;
                case GroupOp g:
                    foreach (var used in Used(g.Children, sources))
                    {
                        yield return used;
                    }

                    break;
                case EffectOp e:
                    foreach (var used in Used(e.Children, sources))
                    {
                        yield return used;
                    }

                    break;
            }
        }
    }

    internal sealed record Key(Effect Effect, Model.ValueList<DrawOp> Layer, RectD Area, double Scale, IColourProof? Proof, Model.ValueList<object?> Used);
}
