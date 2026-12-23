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
public sealed class LookPictures(long maxBytes = 256L * 1024 * 1024)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<LookKey, LinkedListNode<(LookKey Key, SKImage Image)>> _byKey = [];
    private readonly LinkedList<(LookKey Key, SKImage Image)> _recent = new();
    private long _bytes;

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
    /// The picture of <paramref name="layer"/> through <paramref name="effect"/>, drawn now if it isn't kept. Kept
    /// pictures are never disposed here, as another thread may be drawing one: they go with the garbage collector.
    /// </summary>
    public SKImage Get(Effect effect, IReadOnlyList<DrawOp> layer, RectD area, double pixelsPerPoint, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        var key = LookKey.Of(effect, layer, area, pixelsPerPoint, sources);
        lock (_lock)
        {
            if (_byKey.TryGetValue(key, out var found))
            {
                _recent.Remove(found);
                _recent.AddFirst(found);
                return found.Value.Image;
            }
        }

        // Drawn outside the lock, so other threads aren't held up; two may draw the same picture once.
        var image = EffectRaster.Render(effect, layer, area, pixelsPerPoint, sources);
        lock (_lock)
        {
            Drawn++;
            if (!_byKey.ContainsKey(key))
            {
                _byKey[key] = _recent.AddFirst((key, image));
                _bytes += Bytes(image);
                while (_bytes > MaxBytes && _recent.Last is { } last && last != _recent.First)
                {
                    _recent.RemoveLast();
                    _byKey.Remove(last.Value.Key);
                    _bytes -= Bytes(last.Value.Image);
                }
            }
        }

        return image;
    }

    public void Clear()
    {
        lock (_lock)
        {
            _byKey.Clear();
            _recent.Clear();
            _bytes = 0;
        }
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

    public Effect Effect { get; }

    public Model.ValueList<DrawOp> Layer { get; }

    public RectD Area { get; }

    public double Scale { get; }

    public IColourProof? Proof { get; }

    public Model.ValueList<object?> Used { get; }

    /// <summary>The key of <paramref name="layer"/> drawn through <paramref name="effect"/> into <paramref name="area"/> at <paramref name="pixelsPerPoint"/>.</summary>
    public static LookKey Of(Effect effect, IReadOnlyList<DrawOp> layer, RectD area, double pixelsPerPoint, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        return new LookKey(effect, [.. layer], area, pixelsPerPoint, sources.Proof, [.. TakenFrom(layer, sources)]);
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
                    foreach (var used in TakenFrom(e.Children, sources))
                    {
                        yield return used;
                    }

                    break;
            }
        }
    }
}

