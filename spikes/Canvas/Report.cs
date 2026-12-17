using System.Globalization;
using System.Text;

namespace Hammock.Spikes.Canvas;

/// <summary>Turns recorded frames into the pass/fail report.</summary>
public static class Report
{
    /// <summary>A frame taking longer than this means a visible stutter, even on a 60 Hz screen.</summary>
    public const double StutterMs = 25;

    /// <summary>Smooth = at most this share of frames stutter overall...</summary>
    public const double MaxStutterShare = 0.01;

    /// <summary>...and in any single phase.</summary>
    public const double MaxPhaseStutterShare = 0.03;

    public sealed record PhaseStats(string Name, string Description, int Frames, double Fps, double MedianMs, double P99Ms, double WorstMs,
        int Stutters, double DrawP50, double DrawP99, double StandInShare, double BlankShare, double CardsPerFrame);

    public static IReadOnlyList<PhaseStats> Analyse(IReadOnlyList<FrameSample> frames, IReadOnlyList<Phase> phases)
    {
        var result = new List<PhaseStats>();
        for (var p = 0; p < phases.Count; p++)
        {
            var mine = frames.Where(f => f.Phase == p).ToList();
            if (mine.Count < 2)
            {
                result.Add(new PhaseStats(phases[p].Name, phases[p].Description, mine.Count, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
                continue;
            }

            var intervals = mine.Zip(mine.Skip(1), (a, b) => FrameLog.Ms(a.Timestamp, b.Timestamp)).ToList();
            var draws = mine.Select(f => f.DrawMs).ToList();
            var cardsDrawn = mine.Sum(f => (double)f.Drawn);
            result.Add(new PhaseStats(
                phases[p].Name, phases[p].Description, mine.Count,
                1000 * intervals.Count / intervals.Sum(),
                Percentile(intervals, 0.5), Percentile(intervals, 0.99), intervals.Max(),
                intervals.Count(i => i > StutterMs),
                Percentile(draws, 0.5), Percentile(draws, 0.99),
                cardsDrawn == 0 ? 0 : mine.Sum(f => f.StandIns) / cardsDrawn,
                cardsDrawn == 0 ? 0 : mine.Sum(f => f.Blank) / cardsDrawn,
                cardsDrawn / mine.Count));
        }

        return result;
    }

    public static bool Passed(IReadOnlyList<PhaseStats> stats) =>
        stats.Sum(s => s.Stutters) <= MaxStutterShare * stats.Sum(s => Math.Max(0, s.Frames - 1))
        && stats.All(s => s.Frames > 1 && s.Stutters <= MaxPhaseStutterShare * (s.Frames - 1));

    public static string Markdown(BenchOptions options, MachineInfo machine, IReadOnlyList<PhaseStats> stats, ThumbnailCache cache,
        double firstGridMs, int edits, double windowWidthPx, double windowHeightPx, double pixelScale, bool? gpu, string? gpuName)
    {
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder();
        var passed = Passed(stats);
        sb.AppendLine(inv, $"# Hammock canvas benchmark{(options.Label.Length > 0 ? " — " + options.Label : "")}");
        sb.AppendLine();
        sb.AppendLine(passed ? "**Result: SMOOTH** — fewer than 1 in 100 frames stuttered." : "**Result: NOT SMOOTH** — see the stutter column below.");
        sb.AppendLine();
        sb.AppendLine("## This run");
        sb.AppendLine(inv, $"- Date: {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine(inv, $"- Machine: {machine.Os}; {machine.Cpu}; {machine.LogicalCores} logical processors, {machine.MemoryGb:0} GB memory");
        sb.AppendLine(inv, $"- Processors used: {(options.Cores > 0 ? options.Cores.ToString(inv) : "all")}; thumbnail workers: {cache.WorkerCount}");
        sb.AppendLine(inv, $"- Drawing: requested {options.Render.ToString().ToLowerInvariant()}; actually {(gpu is true ? "graphics card (GPU)" : gpu is false ? "processor only (software)" : "unknown")}");
        sb.AppendLine(inv, $"- Graphics: {gpuName ?? "none"}; image memory on the graphics card: {(options.GpuCacheMb > 0 ? options.GpuCacheMb + " MB" : "Avalonia default (28 MB)")}");
        sb.AppendLine(inv, $"- Window: {windowWidthPx:0} × {windowHeightPx:0} px at {pixelScale * 100:0}% display scaling{(options.Window is null ? " (maximised)" : " (fixed size)")}");
        sb.AppendLine(inv, $"- Cards: {cache.Count}; text route {options.Text.ToUpperInvariant()}; {edits} live edits during the run (a card on screen changed every 0.2 s)");
        sb.AppendLine();
        sb.AppendLine("## Frames");
        sb.AppendLine(inv, $"A frame over {StutterMs} ms is a visible stutter. Smooth means at most 1% stutters overall and 3% in any phase.");
        sb.AppendLine();
        sb.AppendLine("| Phase | Frames | FPS | Typical frame | 99th percentile | Worst | Stutters | Draw time (typical / 99th) | Cards per frame | Shown at stand-in resolution |");
        sb.AppendLine("|---|---|---|---|---|---|---|---|---|---|");
        foreach (var s in stats)
        {
            var share = s.Frames > 1 ? (double)s.Stutters / (s.Frames - 1) : 0;
            sb.AppendLine(inv, $"| {s.Name} | {s.Frames} | {s.Fps:0} | {s.MedianMs:0.0} ms | {s.P99Ms:0.0} ms | {s.WorstMs:0} ms | {s.Stutters} ({share:0.0%}) | {s.DrawP50:0.00} / {s.DrawP99:0.00} ms | {s.CardsPerFrame:0} | {s.StandInShare:0%}{(s.BlankShare > 0.0005 ? $" ({s.BlankShare:0.0%} blank)" : "")} |");
        }

        sb.AppendLine();
        sb.AppendLine("## Thumbnails");
        sb.AppendLine(inv, $"- All {cache.Count} cards rendered for the overview in {firstGridMs:0} ms");
        sb.AppendLine(inv, $"- Card layout (text rules + fitting): typical {Percentile(cache.LayoutMs, 0.5):0.0} ms, 99th percentile {Percentile(cache.LayoutMs, 0.99):0.0} ms ({cache.LayoutMs.Count} layouts)");
        sb.AppendLine(inv, $"- Rasterising one thumbnail: typical {Percentile(cache.RasterMs, 0.5):0.0} ms, 99th percentile {Percentile(cache.RasterMs, 0.99):0.0} ms ({cache.RasterMs.Count} images)");
        sb.AppendLine(inv, $"- An edited card showed its change after: typical {Percentile(cache.EditLatencyMs, 0.5):0} ms, 99th percentile {Percentile(cache.EditLatencyMs, 0.99):0} ms, worst {(cache.EditLatencyMs.Count > 0 ? cache.EditLatencyMs.Max() : 0):0} ms ({cache.EditLatencyMs.Count} edits; {cache.EditsScrolledAway} more scrolled off screen before updating)");
        sb.AppendLine(inv, $"- Thumbnail memory at the end: {cache.Bytes / 1024.0 / 1024.0:0} MB");
        sb.AppendLine(inv, $"- Background errors: {(cache.WorkerError is null ? "none" : cache.WorkerError.GetType().Name + ": " + cache.WorkerError.Message)}");
        sb.AppendLine();
        sb.AppendLine("Typical = median. \"Stand-in resolution\" = a sharper thumbnail (or, with a graphics card, the vectors of a card over 1,024 px wide) was still being prepared, so a lower- or higher-resolution image was shown meanwhile.");
        return sb.ToString();
    }

    public static double Percentile(IEnumerable<double> values, double q)
    {
        var sorted = values.Order().ToList();
        return sorted.Count == 0 ? 0 : sorted[Math.Min(sorted.Count - 1, (int)(q * sorted.Count))];
    }
}
