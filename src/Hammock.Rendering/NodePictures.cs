using Hammock.Evaluation;

namespace Hammock.Rendering;

/// <summary>
/// The pictures between a look's nodes, kept from one drawing of a layer to the next (ADR 0050): turning a bevel's
/// light draws the light again, not the distances and blur before it. A raster is taken while it draws, so two threads
/// never share one; the least recently used go once they pass <paramref name="maxBytes"/>.
/// </summary>
internal sealed class NodePictures(long maxBytes) : IDisposable
{
    private readonly Lock _lock = new();
    private readonly LinkedList<(LookPictures.Key Key, EffectRaster Raster)> _recent = new();
    private bool _disposed;

    /// <summary>
    /// The raster kept for the drawing <paramref name="key"/> asks for, whatever its effect, or a new one. Give it back
    /// with <see cref="Return"/>.
    /// </summary>
    public (EffectRaster Raster, bool IsNew) Take(LookPictures.Key key, IRenderSources sources)
    {
        lock (_lock)
        {
            for (var node = _recent.First; node is not null; node = node.Next)
            {
                if (SameButEffect(node.Value.Key, key))
                {
                    _recent.Remove(node);
                    return (node.Value.Raster, false);
                }
            }
        }

        return (new EffectRaster(key.Layer, key.Area, key.Scale, sources), true);
    }

    public void Return(LookPictures.Key key, EffectRaster raster)
    {
        lock (_lock)
        {
            if (_disposed)
            {
                raster.Dispose();
                return;
            }

            _recent.AddFirst((key, raster));
            var bytes = 0L;
            for (var node = _recent.First; node is not null;)
            {
                var next = node.Next;
                bytes += node.Value.Raster.Bytes;
                if (bytes > maxBytes)
                {
                    _recent.Remove(node);
                    node.Value.Raster.Dispose();
                }

                node = next;
            }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            _disposed = true;
            foreach (var (_, raster) in _recent)
            {
                raster.Dispose();
            }

            _recent.Clear();
        }
    }

    private static bool SameButEffect(LookPictures.Key a, LookPictures.Key b) =>
        a.Area == b.Area && a.Scale == b.Scale && Equals(a.Proof, b.Proof) && a.Layer == b.Layer && a.Used == b.Used;
}
