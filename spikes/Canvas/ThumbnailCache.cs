using System.Collections.Concurrent;
using System.Diagnostics;
using Hammock.Spikes.TextLayout.Cards;
using Hammock.Spikes.TextLayout.Render;
using Hammock.Spikes.TextLayout.Text;
using SkiaSharp;

namespace Hammock.Spikes.Canvas;

/// <summary>A rendered card at one resolution, for one version of the card's content.</summary>
public sealed record TierImage(SKImage Image, int Version, long Bytes);

/// <summary>
/// Live card thumbnails at several resolutions ("tiers": 64, 128 … 2048 px wide), rendered on background
/// threads from each card's display list. The canvas asks for the tier it needs and draws the best one
/// it has meanwhile, so panning and zooming never wait for rendering. With a graphics card, cards wider
/// than <see cref="VectorAbovePx"/> are drawn straight from their vectors instead (<see cref="TryDrawVectors"/>).
/// </summary>
public sealed class ThumbnailCache : IDisposable
{
    public const int TierCount = 6;
    public const int SmallestTierPx = 64;

    /// <summary>
    /// With a graphics card, cards wider than this on screen are drawn from vectors: the GPU redraws text
    /// and shapes cheaply, and huge images would cost memory and uploads. Without one, vectors are slow
    /// (~15 ms per large card at 4K), so the largest tier (2048 px) is used instead.
    /// </summary>
    public const int VectorAbovePx = 1024;

    /// <summary>The largest tier needed when drawing vectors: what to show while a layout is prepared.</summary>
    public static readonly int VectorStandInTier = TierFor(VectorAbovePx);

    /// <summary>The smallest tiers are kept for every card, always: no card is ever blank once prepared.</summary>
    public const int KeptTiers = 2;

    /// <summary>A request for a card's layout only (for vector drawing), not an image.</summary>
    private const int LayoutOnly = -1;

    /// <summary>Requests that must not be dropped when the card is off screen (the kept tiers).</summary>
    private const long Pinned = -1;

    private sealed record LayoutEntry(int Version, DisplayList List);

    private sealed class Slot
    {
        public readonly TierImage?[] Tiers = new TierImage?[TierCount];
        public readonly long[] LastDrawn = new long[TierCount];
        public volatile Card Card = null!;
        public int Version;
        public long EditedAt;
        public long LastSeenFrame;
        public LayoutEntry? Layout; // swapped as a whole, so readers never see half of one
    }

    private readonly Slot[] _slots;
    private readonly ConcurrentDictionary<(int Card, int Tier), long> _wanted = new();
    private readonly SemaphoreSlim _work = new(0);
    private readonly ConcurrentQueue<(long Frame, TierImage Image)> _retired = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<Thread> _workers = [];
    private readonly SymbolLibrary _symbols;
    private readonly Func<ITextLayoutRoute> _newRoute;
    private readonly RuleContext _context;
    private readonly Func<Card, SKImage?> _art;
    private readonly long _budgetBytes;
    private readonly ConcurrentBag<double> _layoutMs = [];
    private readonly ConcurrentBag<double> _rasterMs = [];
    private readonly ConcurrentBag<double> _editLatencyMs = [];
    private long _bytes;
    private long _frame;
    private Exception? _workerError;
    private bool _disposed;
    private int _editsScrolledAway;

    public ThumbnailCache(IReadOnlyList<Card> cards, SymbolLibrary symbols, Func<ITextLayoutRoute> newRoute, RuleContext context,
        Func<Card, SKImage?> art, int workers, long budgetBytes)
    {
        _slots = cards.Select(c => new Slot { Card = c }).ToArray();
        _symbols = symbols;
        _newRoute = newRoute;
        _context = context;
        _art = art;
        _budgetBytes = budgetBytes;
        for (var i = 0; i < workers; i++)
        {
            var t = new Thread(WorkLoop) { IsBackground = true, Name = $"Thumbnail worker {i + 1}", Priority = ThreadPriority.BelowNormal };
            _workers.Add(t);
            t.Start();
        }
    }

    public int Count => _slots.Length;

    public int WorkerCount => _workers.Count;

    public long Bytes => Interlocked.Read(ref _bytes);

    public Exception? WorkerError => _workerError;

    public IReadOnlyCollection<double> LayoutMs => _layoutMs;

    public IReadOnlyCollection<double> RasterMs => _rasterMs;

    public IReadOnlyCollection<double> EditLatencyMs => _editLatencyMs;

    /// <summary>Edited cards that left the screen before their change was shown.</summary>
    public int EditsScrolledAway => Volatile.Read(ref _editsScrolledAway);

    /// <summary>The tier whose width is at least the card's width on screen, in device pixels.</summary>
    public static int TierFor(double screenPixelWidth)
    {
        var tier = 0;
        while (tier < TierCount - 1 && SmallestTierPx << tier < screenPixelWidth)
        {
            tier++;
        }

        return tier;
    }

    /// <summary>Called by the render thread once per frame, before drawing.</summary>
    public void BeginFrame()
    {
        var frame = Interlocked.Increment(ref _frame);

        // Images replaced or evicted a few frames ago can no longer be in use by the renderer.
        while (_retired.TryPeek(out var r) && r.Frame < frame - 3 && _retired.TryDequeue(out r))
        {
            r.Image.Image.Dispose();
        }
    }

    /// <summary>
    /// Render thread: the image to draw for a card that needs <paramref name="tier"/>, or null if nothing
    /// is ready yet. Asks the workers for the right tier when the returned one is a stand-in.
    /// </summary>
    public (SKImage? Image, bool StandIn) Get(int card, int tier)
    {
        var slot = _slots[card];
        var frame = Interlocked.Read(ref _frame);
        var editedAt = Seen(slot, frame);
        var exact = Volatile.Read(ref slot.Tiers[tier]);
        if (exact is not null)
        {
            slot.LastDrawn[tier] = frame;
            if (exact.Version == Volatile.Read(ref slot.Version))
            {
                ShownUpToDate(slot, editedAt);
                return (exact.Image, false);
            }

            Want(card, tier, frame);
            return (exact.Image, true); // out of date: keep showing it until the new one is ready
        }

        Want(card, tier, frame);
        for (var t = tier - 1; t >= 0; t--)
        {
            if (Volatile.Read(ref slot.Tiers[t]) is { } lower)
            {
                slot.LastDrawn[t] = frame;
                return (lower.Image, true);
            }
        }

        for (var t = tier + 1; t < TierCount; t++)
        {
            if (Volatile.Read(ref slot.Tiers[t]) is { } higher)
            {
                slot.LastDrawn[t] = frame;
                return (higher.Image, true);
            }
        }

        return (null, true);
    }

    /// <summary>
    /// Render thread: draws a card from its vectors (for cards bigger on screen than the largest tier).
    /// Returns false if the card's current layout isn't ready yet; the caller then draws an image.
    /// </summary>
    public bool TryDrawVectors(SKCanvas canvas, int card, SKRect dest, float pointsToScreen)
    {
        var slot = _slots[card];
        var frame = Interlocked.Read(ref _frame);
        var editedAt = Seen(slot, frame);
        var layout = Volatile.Read(ref slot.Layout);
        if (layout is null || layout.Version != Volatile.Read(ref slot.Version))
        {
            Want(card, LayoutOnly, frame);
            return false;
        }

        canvas.Save();
        canvas.Translate(dest.Left, dest.Top);
        canvas.Scale(pointsToScreen);
        SkiaRenderer.Draw(canvas, layout.List, _symbols);
        canvas.Restore();
        ShownUpToDate(slot, editedAt);
        return true;
    }

    // Tracks whether an edited card stays on screen until its change is shown.
    private long Seen(Slot slot, long frame)
    {
        var editedAt = Volatile.Read(ref slot.EditedAt);
        if (editedAt != 0 && slot.LastSeenFrame < frame - 1)
        {
            // Left the screen since the edit: nobody waited to see this change.
            Volatile.Write(ref slot.EditedAt, 0);
            editedAt = 0;
            _editsScrolledAway++;
        }

        slot.LastSeenFrame = frame;
        return editedAt;
    }

    // First frame showing an edit: how long the user waited to see their change.
    private void ShownUpToDate(Slot slot, long editedAt)
    {
        if (editedAt != 0)
        {
            Volatile.Write(ref slot.EditedAt, 0);
            _editLatencyMs.Add(Stopwatch.GetElapsedTime(editedAt).TotalMilliseconds);
        }
    }

    /// <summary>True once every card has an image at exactly <paramref name="tier"/> (any version).</summary>
    public bool AllHave(int tier) => _slots.All(s => Volatile.Read(ref s.Tiers[tier]) is not null);

    /// <summary>Requests the kept tiers for every card. These requests survive the card being off screen.</summary>
    public void PrefetchKept()
    {
        for (var i = 0; i < _slots.Length; i++)
        {
            for (var t = 0; t < KeptTiers; t++)
            {
                Want(i, t, Pinned);
            }
        }
    }

    /// <summary>True once every card has an up-to-date image at <paramref name="tier"/> or better.</summary>
    public bool AllReady(int tier) => _slots.All(s => Enumerable.Range(tier, TierCount - tier).Any(t => Volatile.Read(ref s.Tiers[t]) is { } i && i.Version == s.Version));

    /// <summary>Request every card at a tier (used to prepare the overview before measuring).</summary>
    public void Prefetch(int tier)
    {
        var frame = Interlocked.Read(ref _frame);
        for (var i = 0; i < _slots.Length; i++)
        {
            Want(i, tier, frame);
        }
    }

    /// <summary>Cards drawn in the last couple of frames: what the user can see and so might edit.</summary>
    public IReadOnlyList<int> Visible()
    {
        var frame = Interlocked.Read(ref _frame);
        return Enumerable.Range(0, _slots.Length).Where(i => _slots[i].LastDrawn.Any(f => f >= frame - 2)).ToList();
    }

    /// <summary>UI thread: the card's content changed; its thumbnails re-render in the background.</summary>
    public void Edit(int card, Func<Card, Card> change)
    {
        var slot = _slots[card];
        slot.Card = change(slot.Card);
        slot.LastSeenFrame = Interlocked.Read(ref _frame);
        Volatile.Write(ref slot.EditedAt, Stopwatch.GetTimestamp());
        Interlocked.Increment(ref slot.Version);
    }

    private void Want(int card, int tier, long frame)
    {
        var added = false;
        _wanted.AddOrUpdate((card, tier), _ => { added = true; return frame; }, (_, old) => old == Pinned ? Pinned : frame);
        if (added)
        {
            _work.Release();
        }
    }

    private void WorkLoop()
    {
        var route = _newRoute(); // one per thread: layout routes keep per-instance caches
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                // Wake on a new request, or every 50 ms regardless, then drain the queue. A wake-up is
                // only a hint: two workers can race for one request, so never rely on one per request.
                _work.Wait(50);
                while (!_stop.IsCancellationRequested && TryTakeMostRecent(out var key))
                {
                    Render(route, key.Card, key.Tier);
                }
            }
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            _workerError = e;
        }
    }

    // A card the user just edited comes first: seeing your own change is what feels slow.
    // Then most recently wanted (what is on screen now); among those, smaller tiers first, so
    // something sharp-enough appears quickly. Requests that have not been repeated for a while are
    // for cards that scrolled away: skip them.
    private bool TryTakeMostRecent(out (int Card, int Tier) key)
    {
        var frame = Interlocked.Read(ref _frame);
        key = default;
        long best = long.MinValue;
        var found = false;
        foreach (var (k, requested) in _wanted)
        {
            // Pinned requests rank like something seen a little while ago: after what's on screen now.
            var wantedAt = requested == Pinned ? frame - 10 : requested;
            if (requested != Pinned && wantedAt < frame - 20)
            {
                _wanted.TryRemove(k, out _);
                continue;
            }

            var score = wantedAt * 16 - k.Tier + (Volatile.Read(ref _slots[k.Card].EditedAt) != 0 ? 1L << 40 : 0);
            if (score > best)
            {
                best = score;
                key = k;
                found = true;
            }
        }

        return found && _wanted.TryRemove(key, out _);
    }

    private void Render(ITextLayoutRoute route, int card, int tier)
    {
        var slot = _slots[card];
        var version = Volatile.Read(ref slot.Version);
        if (tier != LayoutOnly && Volatile.Read(ref slot.Tiers[tier]) is { } existing && existing.Version == version)
        {
            return;
        }

        var layout = Volatile.Read(ref slot.Layout);
        if (layout?.Version != version)
        {
            var sw = Stopwatch.StartNew();
            var content = slot.Card; // read after the version: at worst newer content under an older version, redone later
            var list = CardTemplate.Render(content, route, _context, TextRulePipeline.Default, new CardRenderOptions { Art = _art }).List;
            _layoutMs.Add(sw.Elapsed.TotalMilliseconds);
            layout = new LayoutEntry(version, list);
            Volatile.Write(ref slot.Layout, layout);
        }

        if (tier == LayoutOnly)
        {
            return;
        }

        var raster = Stopwatch.StartNew();
        var width = SmallestTierPx << tier;
        var scale = width / CardTemplate.CardSize.Width;
        var info = new SKImageInfo(width, (int)Math.Ceiling(CardTemplate.CardSize.Height * scale), SKColorType.Bgra8888, SKAlphaType.Premul);
        SKImage image;
        using (var surface = SKSurface.Create(info))
        {
            surface.Canvas.Clear(SKColors.Transparent);
            surface.Canvas.Scale(scale);
            SkiaRenderer.Draw(surface.Canvas, layout.List, _symbols);
            image = surface.Snapshot();
        }

        _rasterMs.Add(raster.Elapsed.TotalMilliseconds);
        var entry = new TierImage(image, version, info.BytesSize64);
        var old = Interlocked.Exchange(ref slot.Tiers[tier], entry);
        Interlocked.Add(ref _bytes, entry.Bytes);
        if (old is not null)
        {
            Retire(old);
        }

        EvictIfOverBudget();
    }

    private void Retire(TierImage image)
    {
        Interlocked.Add(ref _bytes, -image.Bytes);
        _retired.Enqueue((Interlocked.Read(ref _frame), image));
    }

    // Least recently drawn first; never the kept tiers, so every card always has something to show.
    private void EvictIfOverBudget()
    {
        if (Bytes <= _budgetBytes)
        {
            return;
        }

        lock (_slots)
        {
            var frame = Interlocked.Read(ref _frame);
            var candidates = new List<(long LastDrawn, Slot Slot, int Tier)>();
            foreach (var s in _slots)
            {
                for (var t = KeptTiers; t < TierCount; t++)
                {
                    if (Volatile.Read(ref s.Tiers[t]) is not null && s.LastDrawn[t] < frame - 2)
                    {
                        candidates.Add((s.LastDrawn[t], s, t));
                    }
                }
            }

            foreach (var (_, s, t) in candidates.OrderBy(c => c.LastDrawn))
            {
                if (Bytes <= _budgetBytes * 3 / 4)
                {
                    break;
                }

                if (Interlocked.Exchange(ref s.Tiers[t], null) is { } evicted)
                {
                    Retire(evicted);
                }
            }
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stop.Cancel();
        foreach (var t in _workers)
        {
            t.Join();
        }

        foreach (var s in _slots)
        {
            foreach (var t in s.Tiers)
            {
                t?.Image.Dispose();
            }
        }

        while (_retired.TryDequeue(out var r))
        {
            r.Image.Image.Dispose();
        }

        _work.Dispose();
        _stop.Dispose();
    }
}
