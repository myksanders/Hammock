using System.Collections.Concurrent;
using Avalonia.Media.Imaging;
using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Rendering;

namespace Hammock.App.Drawing;

/// <summary>
/// Every card of the set drawn small, for the set gallery (step 9, ADR 0009's background rendering). On the UI thread
/// each card is evaluated and its text laid out; a background worker draws it with Skia, one card at a time. Cards
/// that already have a thumbnail (the ones just edited) are drawn first, then the rest in the order asked: the set's
/// order, so the cards at the top of the gallery appear first. A card is drawn again only when what it shows changed: its display
/// list, the pictures and fonts it is drawn with, or the thumbnail size. A drawing that is out of date by the time it
/// finishes is dropped, so a quick run of edits draws each card once, at the end.
/// </summary>
internal sealed class SetThumbnails : IDisposable
{
    private readonly ProjectViewModel _project;
    private readonly SynchronizationContext _ui;
    private readonly Dictionary<CardId, Entry> _entries = [];

    // The key each card should be drawn for, read by the worker to skip drawings already out of date.
    private readonly ConcurrentDictionary<CardId, Key> _wanted = new();
    // Waiting work: redraws of cards already shown come before first drawings, each in the order asked.
    private readonly PriorityQueue<Job, (int Urgency, long Order)> _jobs = new();
    private readonly SemaphoreSlim _queued = new(0);
    private long _order;
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _worker;
    private int _version;
    private int _width = 220;

    public SetThumbnails(ProjectViewModel project, SynchronizationContext ui)
    {
        _project = project;
        _ui = ui;
        _worker = Task.Run(WorkAsync);
    }

    /// <summary>A card's new thumbnail is ready, or it has none any more (its set has no template).</summary>
    public event EventHandler<CardId>? Ready;

    /// <summary>The width thumbnails are drawn at, in pixels.</summary>
    public int Width
    {
        get => _width;
        set => _width = Math.Clamp(value, 32, 2048);
    }

    /// <summary>Work queued or being drawn; for tests waiting on the gallery.</summary>
    public int Pending => Volatile.Read(ref _pending);

    private int _pending;

    /// <summary>The card's latest thumbnail, or null while none has been drawn.</summary>
    public Bitmap? Get(CardId card) => _entries.TryGetValue(card, out var e) ? e.Bitmap : null;

    /// <summary>How many pixels wide the card's latest thumbnail was drawn; 0 while none has been.</summary>
    public int DrawnWidth(CardId card) => _entries.TryGetValue(card, out var e) && e.Bitmap is not null ? e.DrawnWidth : 0;

    /// <summary>Pictures or fonts changed: every card is drawn again when next asked.</summary>
    public void SourcesChanged() => _version++;

    /// <summary>
    /// Brings the thumbnails of <paramref name="cards"/> up to date, drawing those whose look changed, in this order.
    /// Cards no longer listed are forgotten.
    /// </summary>
    public void Update(IReadOnlyList<CardId> cards)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var project = _project.Document.Current;
        var listed = cards.ToHashSet();
        foreach (var gone in _entries.Keys.Where(id => !listed.Contains(id)).ToList())
        {
            _entries.Remove(gone);
            _wanted.TryRemove(gone, out _);
        }

        foreach (var id in cards)
        {
            if (!project.Cards.TryGetValue(id, out var card))
            {
                continue;
            }

            var drawing = CardEvaluator.Evaluate(project, card, ProjectViewModel.ArtNames);
            var key = new Key(drawing, _version, _width);
            if (_entries.TryGetValue(id, out var entry) && entry.Key == key)
            {
                continue;
            }

            var redraw = entry?.Bitmap is not null;
            entry ??= _entries[id] = new Entry();
            entry.Key = key;
            _wanted[id] = key;
            if (drawing is null)
            {
                entry.Bitmap = null;
                Ready?.Invoke(this, id);
                continue;
            }

            var sources = _project.Prepare(drawing);
            Interlocked.Increment(ref _pending);
            lock (_jobs)
            {
                _jobs.Enqueue(new Job(id, key, drawing, sources, _width), (redraw ? 0 : 1, _order++));
            }

            _queued.Release();
        }
    }

    private bool _disposed;

    /// <summary>
    /// Stops drawing. The task ends once the card being drawn, if any, is finished: after that nothing the worker draws
    /// with (pictures, the soft proof's profile, kept looks) is touched again, so the project can free them.
    /// </summary>
    public Task StopAsync()
    {
        if (!_disposed)
        {
            _stop.Cancel();
        }

        return _worker;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _stop.Cancel();
        try
        {
            _worker.Wait(TimeSpan.FromSeconds(2));
        }
        catch (AggregateException)
        {
            // The worker stopped while drawing; nothing to keep.
        }

        _stop.Dispose();
        _queued.Dispose();
    }

    private async Task WorkAsync()
    {
        try
        {
            while (true)
            {
                await _queued.WaitAsync(_stop.Token).ConfigureAwait(false);
                Job job;
                lock (_jobs)
                {
                    job = _jobs.Dequeue();
                }

                try
                {
                    if (!_wanted.TryGetValue(job.Card, out var wanted) || wanted != job.Key)
                    {
                        _ui.Post(_ => Interlocked.Decrement(ref _pending), null);
                        continue;
                    }

                    var (bitmap, width) = Draw(job);
                    _ui.Post(_ => Finish(job, bitmap, width), null);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    // One card that can't be drawn mustn't stop the others; it keeps its last thumbnail.
                    _ui.Post(_ => Interlocked.Decrement(ref _pending), null);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Closing.
        }
    }

    private static (Bitmap Bitmap, int Width) Draw(Job job)
    {
        var dpi = job.Width / job.Drawing.Size.Width.Inches;
        using var image = SkiaRenderer.Render(job.Drawing, dpi, withBleed: false, job.Sources);
        using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
        using var stream = data.AsStream();
        return (new Bitmap(stream), image.Width);
    }

    private void Finish(Job job, Bitmap bitmap, int width)
    {
        Interlocked.Decrement(ref _pending);
        if (_entries.TryGetValue(job.Card, out var entry) && entry.Key == job.Key)
        {
            entry.Bitmap = bitmap;
            entry.DrawnWidth = width;
            Ready?.Invoke(this, job.Card);
        }
        else
        {
            bitmap.Dispose();
        }
    }

    private sealed record Key(DisplayList? Drawing, int Version, int Width);

    private sealed record Job(CardId Card, Key Key, DisplayList Drawing, CardSources Sources, int Width);

    private sealed class Entry
    {
        public Key? Key { get; set; }

        public Bitmap? Bitmap { get; set; }

        public int DrawnWidth { get; set; }
    }
}
