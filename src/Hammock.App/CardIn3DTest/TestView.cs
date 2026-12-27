using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.OpenGL;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using SkiaSharp;

namespace Hammock.App.CardIn3DTest;

/// <summary>What the last frames cost and what drew them.</summary>
internal sealed record FrameNews(bool OnGraphicsCard, double Milliseconds, double FramesPerSecond, SKSizeI Pixels, string? Measuring, string? Report);

/// <summary>The sample card, tilted by dragging. It draws on the window's own Skia canvas, as <c>CardCanvas</c> does.</summary>
internal sealed class TestView : Control
{
    // On a processor the whole window would take a second or more, so a small picture is drawn and enlarged.
    private const float LargestOnProcessor = 200;

    private readonly TestCard? _card;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Queue<double> _shown = [];
    private double _milliseconds;
    private Measurement? _measurement;
    private Point? _from;
    private Vector _tilt = new(.35, .18);
    private double _swayedAt;
    private double? _rateBefore;
    private string? _name;

    public TestView()
    {
        _card = TestCard.Load(out var error);
        Error = error;
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public string? Error { get; }

    /// <summary>0 for silver, 1 for holographic.</summary>
    public double Foil { get; set; } = 1;

    public bool Sways { get; set; } = true;

    /// <summary>After each frame, on the UI thread.</summary>
    public event EventHandler<FrameNews>? Drawn;

    public void Measure() => _measurement = _card is null ? null : new Measurement(_card);

    public override void Render(DrawingContext context)
    {
        if (_card is null)
        {
            return;
        }

        var tilt = _tilt;
        if (Sways && _from is null)
        {
            var at = _clock.Elapsed.TotalSeconds - _swayedAt;
            tilt += new Vector(Math.Sin(at * 1.1) * .35, Math.Sin(at * .7) * .16);
        }

        context.Custom(new Frame(this, _card, new Rect(Bounds.Size), tilt, (float)Foil));

        // Always the next frame too, so that the rate means something.
        TopLevel.GetTopLevel(this)?.RequestAnimationFrame(_ => InvalidateVisual());
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _from = e.GetPosition(this);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_from is { } from)
        {
            var now = e.GetPosition(this);
            _tilt = new Vector(Math.Clamp(_tilt.X + ((now.X - from.X) * .006), -1.2, 1.2), Math.Clamp(_tilt.Y + ((now.Y - from.Y) * .006), -1.0, 1.0));
            _from = now;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _from = null;
        _swayedAt = _clock.Elapsed.TotalSeconds;
    }

    // On the render thread.
    private void Paint(TestCard card, ISkiaSharpApiLease skia, Rect bounds, Vector tilt, float foil)
    {
        var canvas = skia.SkCanvas;
        var graphics = skia.GrContext;
        var scale = canvas.TotalMatrix.ScaleX;
        var size = new SKSizeI(Math.Max(1, (int)(bounds.Width * scale)), Math.Max(1, (int)(bounds.Height * scale)));
        graphics?.Flush(submit: true, synchronous: true);
        var began = _clock.Elapsed.TotalMilliseconds;
        var saved = canvas.Save();
        canvas.Scale(1 / scale);
        if (graphics is not null)
        {
            card.Draw(canvas, size, (float)tilt.X, (float)tilt.Y, foil, true);
            canvas.Flush();
            graphics.Flush(submit: true, synchronous: true);
        }
        else
        {
            var shrink = Math.Min(1, LargestOnProcessor / Math.Max(size.Width, size.Height));
            var small = new SKSizeI(Math.Max(1, (int)(size.Width * shrink)), Math.Max(1, (int)(size.Height * shrink)));
            using var surface = SKSurface.Create(new SKImageInfo(small.Width, small.Height));
            card.Draw(surface.Canvas, small, (float)tilt.X, (float)tilt.Y, foil, false);
            using var picture = surface.Snapshot();
            canvas.DrawImage(picture, SKRect.Create(size.Width, size.Height), new SKSamplingOptions(SKFilterMode.Linear));
            size = small;
        }

        canvas.RestoreToCount(saved);
        var ended = _clock.Elapsed.TotalMilliseconds;

        // Evened out, or the numbers can't be read.
        _milliseconds = _milliseconds == 0 ? ended - began : (_milliseconds * .9) + ((ended - began) * .1);
        _shown.Enqueue(ended);
        while (_shown.Count > 2 && ended - _shown.Peek() > 1000)
        {
            _shown.Dequeue();
        }

        var rate = _shown.Count > 1 ? (_shown.Count - 1) * 1000 / (ended - _shown.Peek()) : 0;
        string? report = null;
        string? measuring = null;
        if (_measurement is { Report: null } measurement)
        {
            _rateBefore ??= rate;
            measurement.Continue(graphics, Drawer(skia), scale, _rateBefore.Value);
            (report, measuring) = (measurement.Report, measurement.Now);
            if (report is not null)
            {
                _rateBefore = null;
                _shown.Clear();
            }
        }

        var news = new FrameNews(graphics is not null, _milliseconds, rate, size, measuring, report);
        Dispatcher.UIThread.Post(() => Drawn?.Invoke(this, news));
    }

    // The kind of graphics and the card's name, where the system says it: "OpenGL: ANGLE (NVIDIA, NVIDIA GeForce … Direct3D11 …)".
    private string Drawer(ISkiaSharpApiLease skia)
    {
        if (_name is null && skia.GrContext is { } graphics)
        {
            _name = graphics.Backend.ToString();
            using var platform = skia.TryLeasePlatformGraphicsApi();
            if (platform?.Context is IGlContext gl)
            {
                _name += $": {gl.GlInterface.Renderer}, {gl.GlInterface.Version}";
            }
        }

        return _name ?? "";
    }

    private sealed class Frame(TestView owner, TestCard card, Rect bounds, Vector tilt, float foil) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public bool HitTest(Point p) => bounds.Contains(p);

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Dispose()
        {
        }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is { } feature)
            {
                using var skia = feature.Lease();
                owner.Paint(card, skia, bounds, tilt, foil);
            }
        }
    }
}
