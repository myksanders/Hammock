using System.Diagnostics;

namespace Hammock.Spikes.Canvas;

/// <summary>One frame as drawn on the render thread.</summary>
public readonly record struct FrameSample(long Timestamp, int Phase, double DrawMs, int Drawn, int StandIns, int Blank);

/// <summary>Frames recorded on the render thread, read on the UI thread after the run. Fixed capacity: no allocations while measuring.</summary>
public sealed class FrameLog
{
    private readonly FrameSample[] _samples = new FrameSample[100_000];
    private int _count;

    public void Add(FrameSample sample)
    {
        var i = Interlocked.Increment(ref _count) - 1;
        if (i < _samples.Length)
        {
            _samples[i] = sample;
        }
    }

    public IReadOnlyList<FrameSample> Snapshot() => _samples.AsSpan(0, Math.Min(Volatile.Read(ref _count), _samples.Length)).ToArray();

    public static double Ms(long from, long to) => (to - from) * 1000.0 / Stopwatch.Frequency;
}
