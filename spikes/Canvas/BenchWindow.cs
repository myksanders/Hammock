using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Hammock.Spikes.Canvas;

/// <summary>Runs the scripted benchmark: prepare thumbnails, settle, play each phase, report.</summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "The watchdog is disposed when the run finishes or the window closes.")]
public sealed class BenchWindow : Window
{
    private readonly BenchOptions _options;
    private readonly ThumbnailCache _cache;
    private readonly FrameLog _log = new();
    private readonly CardCanvas _canvas;
    private readonly TextBlock _status = new() { Foreground = Brushes.White, FontSize = 16, TextWrapping = TextWrapping.Wrap };
    private readonly DispatcherTimer _editTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly Random _rng = new(42);
    private IReadOnlyList<Phase> _phases = [];
    private Stopwatch _clock = new();
    private string _stage = "start";
    private int _phase;
    private int _edits;
    private double _firstGridMs;
    private long _lastStatus;
    private int _startFrames;
    private long _lastFrame = Stopwatch.GetTimestamp();
    private readonly Timer _watchdog;
    private int _finished;

    /// <summary>No frame for this long means the run is stuck: report what we have and quit.</summary>
    private static readonly TimeSpan StallLimit = TimeSpan.FromSeconds(30);

    public BenchWindow(BenchOptions options, ThumbnailCache cache)
    {
        _options = options;
        _cache = cache;
        _canvas = new CardCanvas(cache, _log);
        Title = "Hammock canvas benchmark — please don't touch the mouse or keyboard";
        WindowState = options.Window is null ? WindowState.Maximized : WindowState.Normal;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = Brushes.Black;
        Content = new Panel
        {
            Children =
            {
                _canvas,
                new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(200, 0, 0, 0)),
                    Padding = new Thickness(14, 10),
                    Margin = new Thickness(16),
                    CornerRadius = new CornerRadius(6),
                    HorizontalAlignment = HorizontalAlignment.Left,
                    VerticalAlignment = VerticalAlignment.Top,
                    MaxWidth = 900,
                    Child = _status,
                },
            },
        };
        _editTimer.Tick += (_, _) => Edit();
        Opened += (_, _) =>
        {
            if (options.Window is { } px)
            {
                // Sizes are in screen pixels; Avalonia works in units scaled by Windows display scaling.
                ClientSize = new Size(px.Width / RenderScaling, px.Height / RenderScaling);
            }

            RunLog.Write($"Window opened: {Bounds.Width:0} x {Bounds.Height:0} at {RenderScaling * 100:0}% scaling");
            RequestAnimationFrame(OnFrame);
        };
        Dispatcher.UIThread.UnhandledException += (_, e) => RunLog.Write($"CRASH on UI thread: {e.Exception}");
        _watchdog = new Timer(_ => Watch(), null, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(1));
        Closed += (_, _) =>
        {
            Volatile.Write(ref _finished, 1);
            _watchdog.Dispose();
            RunLog.Write("Window closed");
        };
    }

    // Runs on a timer thread, independent of the UI and render threads.
    private void Watch()
    {
        var quiet = Stopwatch.GetElapsedTime(Volatile.Read(ref _lastFrame));
        if (quiet < StallLimit || Volatile.Read(ref _finished) != 0)
        {
            return;
        }

        _watchdog.Dispose();
        RunLog.Write($"STALLED: no frame for {quiet.TotalSeconds:0} s (stage {_stage}, phase {_phase + 1}). Frames recorded: {_log.Snapshot().Count}. Saving a partial report and quitting.");
        try
        {
            WriteReport(partial: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            RunLog.Write($"Could not save the partial report: {e.Message}");
        }

        Environment.Exit(3);
    }

    public int ExitCode { get; private set; }

    private void OnFrame(TimeSpan _)
    {
        Volatile.Write(ref _lastFrame, Stopwatch.GetTimestamp());
        var size = _canvas.Bounds.Size;
        switch (_stage)
        {
            case "start" when size.Width > 0 && ++_startFrames > 5: // let any resize settle
                _phases = Scenario.Build(_cache.Count, size.Width, size.Height, _options.Speed);
                _canvas.Camera = _phases[0].Move(0);
                _cache.PrefetchKept();
                _cache.Prefetch(ThumbnailCache.TierFor(CardCanvas.Card.Width * _canvas.Camera.Zoom * RenderScaling));
                _clock = Stopwatch.StartNew();
                _stage = "preparing";
                RunLog.Write($"First frame; preparing thumbnails for a {size.Width:0} x {size.Height:0} canvas");
                break;
            case "preparing":
                Status($"Preparing {_cache.Count} card thumbnails…");
                var ready = Enumerable.Range(0, ThumbnailCache.KeptTiers).All(_cache.AllHave)
                    && _cache.AllReady(ThumbnailCache.TierFor(CardCanvas.Card.Width * _canvas.Camera.Zoom * RenderScaling));
                if (ready || _clock.Elapsed.TotalSeconds > 120)
                {
                    _firstGridMs = _clock.Elapsed.TotalMilliseconds;
                    _clock.Restart();
                    _stage = "settling";
                    RunLog.Write($"Thumbnails ready after {_firstGridMs:0} ms");
                }

                break;
            case "settling" when _clock.Elapsed.TotalSeconds > 1:
                _clock.Restart();
                _editTimer.Start();
                _stage = "running";
                RunLog.Write($"Phase 1: {_phases[0].Name}");
                break;
            case "running":
                var phase = _phases[_phase];
                var t = _clock.Elapsed.TotalSeconds / phase.Seconds;
                if (t >= 1)
                {
                    _phase++;
                    _clock.Restart();
                    if (_phase == _phases.Count)
                    {
                        Finish();
                        return;
                    }

                    phase = _phases[_phase];
                    t = 0;
                    RunLog.Write($"Phase {_phase + 1}: {phase.Name}");
                }

                _canvas.Phase = _phase;
                _canvas.Camera = phase.Move(t);
                Status($"Measuring — phase {_phase + 1} of {_phases.Count}: {phase.Name}. {phase.Description}.\nPlease don't touch the mouse or keyboard.");
                break;
        }

        _canvas.InvalidateVisual();
        RequestAnimationFrame(OnFrame);
    }

    private void Edit()
    {
        var visible = _cache.Visible();
        if (visible.Count == 0)
        {
            return;
        }

        _edits++;
        var card = visible[_rng.Next(visible.Count)];
        _cache.Edit(card, c => c with { Effect = c.Effect.EndsWith(" Gain 1 REP.", StringComparison.Ordinal) ? c.Effect[..^12] : c.Effect + " Gain 1 REP." });
    }

    private void Finish()
    {
        Volatile.Write(ref _finished, 1);
        _watchdog.Dispose();
        _editTimer.Stop();
        _canvas.Phase = -1;
        _stage = "done";
        RunLog.Write("All phases done; writing the report");
        var (reportPath, stats) = WriteReport(partial: false);
        var passed = Report.Passed(stats);
        ExitCode = _cache.WorkerError is not null || stats.Sum(x => x.Frames) == 0 ? 1 : 0;
        var summary = new StringBuilder();
        summary.AppendLine(passed ? "SMOOTH" : "NOT SMOOTH");
        foreach (var s in stats)
        {
            summary.AppendLine(CultureInfo.InvariantCulture, $"{s.Name}: {s.Fps:0} fps, {s.Stutters} stutters in {s.Frames} frames");
        }

        summary.AppendLine();
        summary.Append("Report saved to ").AppendLine(reportPath);
        summary.Append("You can close this window.");
        _status.FontSize = 20;
        _status.Text = summary.ToString();
        _canvas.InvalidateVisual();
        RunLog.Write($"Report saved: {reportPath}");
        if (_options.Exit)
        {
            RunLog.Write("Closing the window");
            Close();
        }
    }

    private (string Path, IReadOnlyList<Report.PhaseStats> Stats) WriteReport(bool partial)
    {
        var frames = _log.Snapshot();
        var stats = Report.Analyse(frames, _phases);
        var scale = _canvas.PixelScale;
        var markdown = Report.Markdown(_options, MachineInfo.Detect(), stats, _cache, _firstGridMs, _edits,
            _canvas.Bounds.Width * scale, _canvas.Bounds.Height * scale, scale, _canvas.GpuAccelerated, _canvas.GpuName);
        if (partial)
        {
            markdown = $"**INCOMPLETE RUN:** the window stopped receiving frames during stage \"{_stage}\", phase {_phase + 1}. See last-run-log.txt.\n\n" + markdown;
        }

        var dir = _options.ResultsDir;
        Directory.CreateDirectory(dir);
        var name = $"canvas-{Slug(_options.Label.Length > 0 ? _options.Label : _options.Render.ToString())}-{DateTime.Now:yyyyMMdd-HHmmss}{(partial ? "-incomplete" : "")}";
        var reportPath = Path.Combine(dir, name + ".md");
        File.WriteAllText(reportPath, markdown);
        File.WriteAllText(Path.Combine(dir, name + "-frames.csv"), FramesCsv(frames));
        Console.WriteLine(markdown);
        return (reportPath, stats);
    }

    private void Status(string text)
    {
        if (Stopwatch.GetElapsedTime(_lastStatus).TotalMilliseconds > 250)
        {
            _status.Text = text;
            _lastStatus = Stopwatch.GetTimestamp();
        }
    }

    private static string FramesCsv(IReadOnlyList<FrameSample> frames)
    {
        var sb = new StringBuilder("phase,interval_ms,draw_ms,cards_drawn,stand_ins,blank\n");
        for (var i = 1; i < frames.Count; i++)
        {
            var f = frames[i];
            var interval = frames[i - 1].Phase == f.Phase ? FrameLog.Ms(frames[i - 1].Timestamp, f.Timestamp) : double.NaN;
            sb.AppendLine(CultureInfo.InvariantCulture, $"{f.Phase},{interval:0.000},{f.DrawMs:0.000},{f.Drawn},{f.StandIns},{f.Blank}");
        }

        return sb.ToString();
    }

    private static string Slug(string s) => new([.. s.Trim().ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-')]);
}
