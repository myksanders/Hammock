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

    public BenchWindow(BenchOptions options, ThumbnailCache cache)
    {
        _options = options;
        _cache = cache;
        _canvas = new CardCanvas(cache, _log);
        Title = "Hammock canvas benchmark — please don't touch the mouse or keyboard";
        WindowState = WindowState.Maximized;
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
        Opened += (_, _) => RequestAnimationFrame(OnFrame);
    }

    public int ExitCode { get; private set; }

    private void OnFrame(TimeSpan _)
    {
        var size = _canvas.Bounds.Size;
        switch (_stage)
        {
            case "start" when size.Width > 0:
                _phases = Scenario.Build(_cache.Count, size.Width, size.Height, _options.Speed);
                _canvas.Camera = _phases[0].Move(0);
                _cache.Prefetch(ThumbnailCache.TierFor(CardCanvas.Card.Width * _canvas.Camera.Zoom * RenderScaling));
                _clock = Stopwatch.StartNew();
                _stage = "preparing";
                break;
            case "preparing":
                Status($"Preparing {_cache.Count} card thumbnails…");
                if (_cache.AllReady(ThumbnailCache.TierFor(CardCanvas.Card.Width * _canvas.Camera.Zoom * RenderScaling)) || _clock.Elapsed.TotalSeconds > 120)
                {
                    _firstGridMs = _clock.Elapsed.TotalMilliseconds;
                    _clock.Restart();
                    _stage = "settling";
                }

                break;
            case "settling" when _clock.Elapsed.TotalSeconds > 1:
                _clock.Restart();
                _editTimer.Start();
                _stage = "running";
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
        _editTimer.Stop();
        _canvas.Phase = -1;
        _stage = "done";
        var frames = _log.Snapshot();
        var stats = Report.Analyse(frames, _phases);
        var scale = _canvas.PixelScale;
        var markdown = Report.Markdown(_options, MachineInfo.Detect(), stats, _cache, _firstGridMs, _edits,
            _canvas.Bounds.Width * scale, _canvas.Bounds.Height * scale, scale, _canvas.GpuAccelerated);

        var dir = _options.OutDir ?? Path.Combine(AppContext.BaseDirectory, "results");
        Directory.CreateDirectory(dir);
        var name = $"canvas-{Slug(_options.Label.Length > 0 ? _options.Label : _options.Render.ToString())}-{DateTime.Now:yyyyMMdd-HHmmss}";
        var reportPath = Path.Combine(dir, name + ".md");
        File.WriteAllText(reportPath, markdown);
        File.WriteAllText(Path.Combine(dir, name + "-frames.csv"), FramesCsv(frames));
        Console.WriteLine(markdown);

        var passed = Report.Passed(stats);
        ExitCode = _cache.WorkerError is not null || frames.Count == 0 ? 1 : 0;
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
        if (_options.Exit)
        {
            Close();
        }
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
