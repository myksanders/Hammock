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
    private readonly Dictionary<LookKey, LinkedListNode<Entry>> _byKey = [];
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
        var key = KeyOf(effect, layer, area, pixelsPerPoint, sources);

        // Drawn outside the lock, so other threads aren't held up; two may draw the same picture once.
        return Find(key) ?? Keep(key, EffectRaster.Render(effect, layer, area, pixelsPerPoint, sources));
    }

    internal static LookKey KeyOf(Effect effect, IReadOnlyList<DrawOp> layer, RectD area, double pixelsPerPoint, IRenderSources sources) =>
        LookKey.Of(effect, layer, area, pixelsPerPoint, sources);

    /// <summary>The picture kept under <paramref name="key"/>, lent; null when there is none.</summary>
    internal Lease? Find(LookKey key)
    {
        lock (_lock)
        {
            if (!_byKey.TryGetValue(key, out var found))
            {
                return null;
            }

            _recent.Remove(found);
            _recent.AddFirst(found);
            return Lend(found.Value);
        }
    }

    /// <summary>
    /// The sharpest kept picture of what <paramref name="key"/> asks for drawn at another scale, covering its area: what a
    /// canvas shows, stretched, until the right one is drawn. Null when there is none.
    /// </summary>
    internal Lease? FindAtAnotherScale(LookKey key)
    {
        lock (_lock)
        {
            Entry? best = null;
            foreach (var entry in _recent)
            {
                var k = entry.Key;
                var edge = 2 / Math.Min(k.Scale, key.Scale); // pixels at the edges, where areas are rounded out differently
                if ((best is null || k.Scale > best.Key.Scale)
                    && k.Area.X <= key.Area.X + edge && k.Area.Y <= key.Area.Y + edge && k.Area.Right >= key.Area.Right - edge && k.Area.Bottom >= key.Area.Bottom - edge
                    && Equals(k.Proof, key.Proof) && k.Effect == key.Effect && k.Layer == key.Layer && k.Used == key.Used)
                {
                    best = entry;
                }
            }

            return best is null ? null : Lend(best);
        }
    }

    /// <summary>Keeps <paramref name="image"/> as the picture for <paramref name="key"/>, and lends it.</summary>
    internal Lease Keep(LookKey key, SKImage image)
    {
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
            Area = entry.Key.Area;
            Scale = entry.Key.Scale;
        }

        public SKImage Image { get; }

        /// <summary>The area the picture covers, in the layer's points, and its pixels per point.</summary>
        internal RectD Area { get; }

        internal double Scale { get; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _entry, null) is { } entry)
            {
                _owner.Return(entry);
            }
        }
    }

    internal sealed class Entry(LookKey key, SKImage image)
    {
        public LookKey Key { get; } = key;

        public SKImage Image { get; } = image;

        /// <summary>Leases not yet disposed.</summary>
        public int Users { get; set; }

        /// <summary>No longer kept: freed when the last lease goes.</summary>
        public bool Dropped { get; set; }
    }

    private static long Bytes(SKImage image) => 4L * image.Width * image.Height;

}

/// <summary>
/// What a drawn look depends on: the effect worked out for the card, the layer's drawing, the area and resolution it is
/// drawn at, the proof, and what the drawing takes from the sources. Two looks with equal keys draw the same picture,
/// on screen (<see cref="LookPictures"/>) or in print, where a key is drawn and written into the file once.
/// </summary>
public sealed record LookKey
{
    private LookKey(Effect effect, Model.ValueList<DrawOp> layer, RectD area, double scale, IColourProof? proof, Model.ValueList<object?> used) =>
        (Effect, Layer, Area, Scale, Proof, Used) = (effect, layer, area, scale, proof, used);

    public Effect Effect { get; init; }

    public Model.ValueList<DrawOp> Layer { get; init; }

    public RectD Area { get; init; }

    public double Scale { get; init; }

    public IColourProof? Proof { get; init; }

    public Model.ValueList<object?> Used { get; init; }

    /// <summary>The key of <paramref name="layer"/> drawn through <paramref name="effect"/> into <paramref name="area"/> at <paramref name="pixelsPerPoint"/>.</summary>
    public static LookKey Of(Effect effect, IReadOnlyList<DrawOp> layer, RectD area, double pixelsPerPoint, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        return new LookKey(effect, [.. layer], area, pixelsPerPoint, sources.Proof, [.. TakenFrom(layer, sources), .. TakenBy(effect, sources)]);
    }

    // The pictures the look itself uses, which may be read, or read larger, after it was first drawn.
    private static IEnumerable<object?> TakenBy(Effect effect, IRenderSources sources)
    {
        foreach (var used in EffectTree.All(effect))
        {
            switch (used)
            {
                case AssetEffect a:
                    yield return sources.Asset(a.Asset);
                    break;
                case ArtEffect a:
                    yield return sources.Art(a.Card);
                    break;
            }
        }
    }

    // What the layer's drawing takes from the sources: the same drawing with a picture now read, or text laid out in a
    // font now found, is a different picture.
    private static IEnumerable<object?> TakenFrom(IEnumerable<DrawOp> ops, IRenderSources sources)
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
                    foreach (var used in TakenFrom(g.Children, sources))
                    {
                        yield return used;
                    }

                    break;
                case EffectOp e:
                    foreach (var used in TakenFrom(e.Children, sources).Concat(TakenBy(e.Effect, sources)))
                    {
                        yield return used;
                    }

                    break;
            }

            foreach (var used in op.Finish?.All.SelectMany(f => TakenBy(f, sources)) ?? [])
            {
                yield return used;
            }
        }
    }
}
