using System.Diagnostics;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Looks on a canvas someone is working on (ADR 0050), where waiting for a slow one would freeze the view. A look that
/// is kept, or quick to draw, shows as it is. For any other a stand-in shows at once: the same look drawn at another
/// zoom, stretched, or a coarser drawing of it; and the look itself is drawn in the background, after which
/// <see cref="Refined"/> asks the canvas to paint again. Only what the latest painting asked for is drawn, so a quick
/// run of changes ends in one full drawing. Safe to use from several threads.
/// </summary>
public sealed class LiveLooks : IDisposable
{
    private const int TimesKept = 32;

    private readonly LookPictures _kept;
    private readonly NodePictures _nodes = new(256L * 1024 * 1024);
    private readonly TimeSpan _frame;
    private readonly TimeSpan _settle;
    private readonly TimeProvider _time;
    private readonly Lock _lock = new();
    private readonly Dictionary<object, List<Job>> _wanted = [];
    private readonly List<(Effect Effect, IReadOnlyDictionary<Effect, TimeSpan> Times)> _times = [];
    private readonly CancellationTokenSource _stop = new();
    private Task _worker = Task.CompletedTask;
    private bool _working;

    // How long this computer takes to draw a pixel of a node, in nanoseconds: a guess, then what drawings took. A card's finishes draw every step of the
    // card in one node, so they have a pace of their own, or a foil card would make every small look seem slow.
    private readonly double[] _pace = [20, 80];

    /// <param name="kept">Where finished looks are kept, shared with the project's other drawings.</param>
    /// <param name="frame">How long painting may wait for a look; one expected to take longer shows a stand-in.</param>
    /// <param name="settle">How long what is wanted must stay the same before it is drawn in full.</param>
    /// <param name="time">The clock that waiting goes by.</param>
    public LiveLooks(LookPictures kept, TimeSpan? frame = null, TimeSpan? settle = null, TimeProvider? time = null)
    {
        ArgumentNullException.ThrowIfNull(kept);
        _kept = kept;
        _frame = frame ?? TimeSpan.FromMilliseconds(12);
        _settle = settle ?? TimeSpan.FromMilliseconds(40);
        _time = time ?? TimeProvider.System;
    }

    /// <summary>
    /// A look has been drawn in full: canvases should paint again, and <see cref="TimesOf"/> may say more. Raised on
    /// whichever thread drew it.
    /// </summary>
    public event EventHandler? Refined;

    /// <summary>
    /// Starts a painting by <paramref name="canvas"/>. Dispose it once painted: what it asked for is then drawn in full,
    /// and what the canvas's earlier paintings asked for and this one didn't is dropped.
    /// </summary>
    public Pass Begin(object canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        return new Pass(this, canvas);
    }

    /// <summary>Forgets <paramref name="canvas"/>, which is going away.</summary>
    public void Forget(object canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        Want(canvas, new Dictionary<LookKey, IRenderSources>());
    }

    /// <summary>
    /// How long each picture of <paramref name="effect"/> took the last time it was drawn in full, not counting the
    /// pictures it is made from; null when it hasn't been.
    /// </summary>
    public IReadOnlyDictionary<Effect, TimeSpan>? TimesOf(Effect effect)
    {
        lock (_lock)
        {
            foreach (var (drawn, times) in _times)
            {
                if (drawn == effect)
                {
                    return times;
                }
            }

            return null;
        }
    }

    /// <summary>Ends once nothing is waiting to be drawn in full.</summary>
    public async Task IdleAsync()
    {
        while (true)
        {
            Task worker;
            lock (_lock)
            {
                if (!_working)
                {
                    return;
                }

                worker = _worker;
            }

            await worker.ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Stops drawing in the background. Once the task ends nothing here touches the pictures or the proof of a painting
    /// again, so they can be freed.
    /// </summary>
    public Task StopAsync()
    {
        _stop.Cancel();
        lock (_lock)
        {
            return _worker;
        }
    }

    public void Dispose()
    {
        StopAsync().Wait(TimeSpan.FromSeconds(5));
        _nodes.Dispose();
    }

    private LookPictures.Lease Get(Pass pass, Effect effect, IReadOnlyList<DrawOp> layer, RectD area, double scale, IRenderSources sources)
    {
        var key = LookPictures.KeyOf(effect, layer, area, scale, sources);
        if (_kept.Find(key) is { } found)
        {
            return found;
        }

        // Work is pixels times nodes; how long it takes follows from the pace so far.
        var (width, height) = EffectPictures.Pixels(area, scale);
        var nodes = EffectTree.All(effect).Count;
        double pace;
        lock (_lock)
        {
            pace = _pace[PaceOf(effect)];
        }

        var affordable = _frame.TotalNanoseconds / pace / nodes; // pixels
        if (affordable >= (double)width * height)
        {
            return Draw(key, sources, exact: true, default);
        }

        pass.Asked.TryAdd(key, sources);

        // In steps, so the scale stays the same while a value is dragged and pictures between nodes can be used again.
        var share = Math.Sqrt(Math.Max(affordable, 1024) / ((double)width * height));
        var coarse = scale * Math.Pow(2, Math.Floor(Math.Log2(share) * 2) / 2);
        if (_kept.FindAtAnotherScale(key) is { } other)
        {
            if (other.Scale >= coarse)
            {
                return other;
            }

            other.Dispose();
        }

        return Draw(key with { Scale = coarse }, sources, exact: false, default);
    }

    private static int PaceOf(Effect effect) => EffectTree.All(effect).Any(e => e is FinishPicture) ? 1 : 0;

    /// <summary>What it now takes a pixel of a node of <paramref name="effect"/> to draw, in nanoseconds, for tests.</summary>
    internal double Pace(Effect effect)
    {
        lock (_lock)
        {
            return _pace[PaceOf(effect)];
        }
    }

    private LookPictures.Lease Draw(LookKey key, IRenderSources sources, bool exact, CancellationToken cancel)
    {
        if (_kept.Find(key) is { } found)
        {
            return found;
        }

        var (raster, isNew) = _nodes.Take(key, sources);
        SKImage image;
        try
        {
            var start = Stopwatch.GetTimestamp();
            image = raster.Render(key.Effect, sources, cancel);
            var took = Stopwatch.GetElapsedTime(start);
            var times = raster.Times;
            lock (_lock)
            {
                if (isNew)
                {
                    // Only whole drawings say how fast this computer is, and one odd one shouldn't swing it.
                    var measured = took.TotalNanoseconds / ((double)raster.Width * raster.Height * times.Count);
                    ref var pace = ref _pace[PaceOf(key.Effect)];
                    pace = Math.Clamp((pace * 0.75) + (measured * 0.25), 1, 500);
                }

                if (exact)
                {
                    _times.RemoveAll(t => t.Effect == key.Effect);
                    _times.Insert(0, (key.Effect, times));
                    if (_times.Count > TimesKept)
                    {
                        _times.RemoveAt(TimesKept);
                    }
                }
            }
        }
        finally
        {
            _nodes.Return(key, raster);
        }

        var lease = _kept.Keep(key, image);
        if (exact)
        {
            Refined?.Invoke(this, EventArgs.Empty);
        }

        return lease;
    }

    // What a canvas wants drawn in full now, in place of what it wanted before. A drawing still wanted goes on.
    private void Want(object canvas, IReadOnlyDictionary<LookKey, IRenderSources> asked)
    {
        lock (_lock)
        {
            var before = _wanted.GetValueOrDefault(canvas) ?? [];
            var now = asked.Select(a => before.FirstOrDefault(j => j.Key == a.Key) ?? new Job(a.Key, a.Value)).ToList();
            foreach (var job in before.Except(now))
            {
                job.Outdated.Cancel();
            }

            if (now.Count == 0)
            {
                _wanted.Remove(canvas);
                return;
            }

            _wanted[canvas] = now;
            if (!_working && !_stop.IsCancellationRequested)
            {
                _working = true;
                _worker = Task.Run(WorkAsync);
            }
        }
    }

    private async Task WorkAsync()
    {
        while (true)
        {
            Job job;
            lock (_lock)
            {
                if (_stop.IsCancellationRequested || _wanted.Values.FirstOrDefault(w => w.Count > 0) is not { } next)
                {
                    _working = false;
                    return;
                }

                job = next[0];
            }

            try
            {
                using var either = CancellationTokenSource.CreateLinkedTokenSource(job.Outdated.Token, _stop.Token);
                await Task.Delay(_settle, _time, either.Token).ConfigureAwait(false);
                Draw(job.Key, job.Sources, exact: true, either.Token).Dispose();
            }
            catch (OperationCanceledException)
            {
                // Something newer is wanted, or the project is closing.
            }
            catch (Exception e) when (e is InvalidOperationException or ArgumentException or NotSupportedException)
            {
                // A look that can't be drawn keeps its stand-in; the next painting asks again.
            }

            lock (_lock)
            {
                foreach (var wanted in _wanted.Values)
                {
                    wanted.Remove(job);
                }
            }
        }
    }

    /// <summary>One painting of a canvas: the looks it asks for are the ones worth drawing in full.</summary>
    public sealed class Pass : IDisposable
    {
        private readonly LiveLooks _owner;
        private readonly object _canvas;

        internal Pass(LiveLooks owner, object canvas)
        {
            _owner = owner;
            _canvas = canvas;
        }

        internal Dictionary<LookKey, IRenderSources> Asked { get; } = [];

        internal LookPictures.Lease Get(Effect effect, IReadOnlyList<DrawOp> layer, RectD area, double scale, IRenderSources sources) =>
            _owner.Get(this, effect, layer, area, scale, sources);

        public void Dispose() => _owner.Want(_canvas, Asked);
    }

    private sealed class Job(LookKey key, IRenderSources sources)
    {
        public LookKey Key { get; } = key;

        public IRenderSources Sources { get; } = sources;

        public CancellationTokenSource Outdated { get; } = new();
    }
}
