using System.Collections.Concurrent;
using System.Diagnostics;
using Hammock.Rendering.Space;
using SkiaSharp;

namespace Hammock.App.Drawing;

/// <summary>Draws pictures of a card in 3D for files (ADR 0064), called on the UI thread.</summary>
internal interface ICardPainter3D
{
    /// <summary>The picture as four bytes a pixel, red first, colours already dimmed by see-through.</summary>
    Task<byte[]> DrawAsync(CardView view, SKSizeI size, CardBody card, CancellationToken cancel);
}

/// <summary>Draws them on the processor, one after another, as each uses all of it.</summary>
internal sealed class ProcessorPainter : ICardPainter3D
{
    private static readonly SemaphoreSlim One = new(1);

    public static ProcessorPainter Instance { get; } = new();

    public async Task<byte[]> DrawAsync(CardView view, SKSizeI size, CardBody card, CancellationToken cancel)
    {
        await One.WaitAsync(cancel);
        try
        {
            return await Task.Run(() => CardPictures.Draw(view, size, card, cancel: cancel), cancel);
        }
        finally
        {
            One.Release();
        }
    }
}

/// <summary>
/// Draws them on the graphics card, which only the window's own drawing may use: each time the window is drawn, a few tiles come along. Should the window
/// not be drawn for a while, or the graphics card refuse, the processor does the picture instead.
/// </summary>
internal sealed class GraphicsCardPainter(Action drawWindow) : ICardPainter3D
{
    // How much of a frame goes to the pictures, so that the window still answers.
    private const double MillisecondsAFrame = 25;

    /// <summary>How long nothing may happen before the processor takes over.</summary>
    internal TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(4);

    private readonly ConcurrentQueue<Job> _jobs = new();
    private int _tiles;

    /// <summary>Whether the window has to be drawn again for the pictures.</summary>
    public bool HasWork => !_jobs.IsEmpty;

    public async Task<byte[]> DrawAsync(CardView view, SKSizeI size, CardBody card, CancellationToken cancel)
    {
        var job = new Job(new CardPictures.Tiles(view, size, card), cancel);
        _jobs.Enqueue(job);
        drawWindow();
        while (true)
        {
            var before = Volatile.Read(ref _tiles);
            await Task.WhenAny(job.Drawn.Task, Task.Delay(Patience, cancel));
            cancel.ThrowIfCancellationRequested();
            if (job.Drawn.Task.IsCompletedSuccessfully)
            {
                return await job.Drawn.Task;
            }

            if (job.Drawn.Task.IsCompleted || Volatile.Read(ref _tiles) == before)
            {
                job.IsGivenUp = true;
                return await ProcessorPainter.Instance.DrawAsync(view, size, card, cancel);
            }

            drawWindow();
        }
    }

    /// <summary>Draws some of what is asked for, on the thread that draws the window.</summary>
    public void Work(GRContext graphics)
    {
        var began = Stopwatch.GetTimestamp();
        while (_jobs.TryPeek(out var job))
        {
            try
            {
                if (!job.IsGivenUp && !job.Cancel.IsCancellationRequested && job.Tiles.DrawNext(graphics))
                {
                    Interlocked.Increment(ref _tiles);
                }
                else
                {
                    _jobs.TryDequeue(out _);
                    job.Drawn.TrySetResult(job.Tiles.Pixels);
                }
            }
            catch (InvalidOperationException problem)
            {
                _jobs.TryDequeue(out _);
                job.Drawn.TrySetException(problem);
            }

            if (Stopwatch.GetElapsedTime(began).TotalMilliseconds > MillisecondsAFrame)
            {
                return;
            }
        }
    }

    private sealed record Job(CardPictures.Tiles Tiles, CancellationToken Cancel)
    {
        public TaskCompletionSource<byte[]> Drawn { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public volatile bool IsGivenUp;
    }
}
