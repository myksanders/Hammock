using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Avalonia.Threading;
using Hammock.App.Drawing;
using Hammock.Rendering.Space;
using SkiaSharp;

namespace Hammock.App.Controls;

/// <summary>
/// The card of the 3D window (ADR 0064), drawn on the window's own Skia canvas as <see cref="CardCanvas"/> draws. Drag to turn it, drag with the right button to
/// move the light, turn the wheel to zoom, double-click to turn it over. Without a graphics card it is drawn in the background, roughly while it moves.
/// </summary>
internal sealed class CardInSpace : Control, ICardPainter3D
{
    public static readonly StyledProperty<CardBody?> BodyProperty = AvaloniaProperty.Register<CardInSpace, CardBody?>(nameof(Body));

    public static readonly StyledProperty<CardMotion?> MotionProperty = AvaloniaProperty.Register<CardInSpace, CardMotion?>(nameof(Motion));

    public static readonly StyledProperty<int> LightingProperty = AvaloniaProperty.Register<CardInSpace, int>(nameof(Lighting));

    public static readonly StyledProperty<LightAngle> LightProperty =
        AvaloniaProperty.Register<CardInSpace, LightAngle>(nameof(Light), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    public static readonly StyledProperty<CardBackdrop> BackdropProperty = AvaloniaProperty.Register<CardInSpace, CardBackdrop>(nameof(Backdrop));

    public static readonly StyledProperty<bool> IsOnProcessorProperty =
        AvaloniaProperty.Register<CardInSpace, bool>(nameof(IsOnProcessor), defaultBindingMode: Avalonia.Data.BindingMode.TwoWay);

    // The longest side drawn on a processor, while the card moves and once it is still.
    private const int MovingOnProcessor = 240;
    private const int StillOnProcessor = 1000;

    private readonly PicturePace _pace = new();
    private TimeSpan? _last;
    private bool _asked;
    private bool _moving;
    private Point? _from;
    private bool _movesLight;
    private SKImage? _still;
    private (CardBody Card, CardView View, SKSizeI Size)? _stillOf;
    private bool _drawing;
    private readonly GraphicsCardPainter _painter;

    static CardInSpace()
    {
        AffectsRender<CardInSpace>(BodyProperty, MotionProperty, LightingProperty, LightProperty, BackdropProperty);
        FocusableProperty.OverrideDefaultValue<CardInSpace>(true);
        ClipToBoundsProperty.OverrideDefaultValue<CardInSpace>(true);
    }

    public CardInSpace()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        _painter = new GraphicsCardPainter(Wake);
    }

    public CardBody? Body
    {
        get => GetValue(BodyProperty);
        set => SetValue(BodyProperty, value);
    }

    public CardMotion? Motion
    {
        get => GetValue(MotionProperty);
        set => SetValue(MotionProperty, value);
    }

    /// <summary>The place of the <see cref="CardLighting"/> in the list.</summary>
    public int Lighting
    {
        get => GetValue(LightingProperty);
        set => SetValue(LightingProperty, value);
    }

    public LightAngle Light
    {
        get => GetValue(LightProperty);
        set => SetValue(LightProperty, value);
    }

    /// <summary>What is behind the card; what is see-through shows what lies under this view.</summary>
    public CardBackdrop Backdrop
    {
        get => GetValue(BackdropProperty);
        set => SetValue(BackdropProperty, value);
    }

    /// <summary>Found out at the first drawing: there is no graphics card to draw with.</summary>
    public bool IsOnProcessor
    {
        get => GetValue(IsOnProcessorProperty);
        set => SetValue(IsOnProcessorProperty, value);
    }

    /// <summary>The part of the pixels it draws while the card moves, for tests.</summary>
    internal double PaceNow => _pace.Scale;

    /// <summary>How many pixels of the screen a millimetre of the card takes.</summary>
    public event EventHandler<double>? DetailChanged;

    /// <summary>Double-clicked: the card is to turn over.</summary>
    public event EventHandler? TurnedOver;

    /// <summary>Draws a picture for a file, on the graphics card if there is one.</summary>
    public Task<byte[]> DrawAsync(CardView view, SKSizeI size, CardBody card, CancellationToken cancel) =>
        (IsOnProcessor ? (ICardPainter3D)ProcessorPainter.Instance : _painter).DrawAsync(view, size, card, cancel);

    /// <summary>Goes on drawing for as long as something moves.</summary>
    public void Wake()
    {
        InvalidateVisual();
        if (!_asked && TopLevel.GetTopLevel(this) is { } top)
        {
            _asked = true;
            top.RequestAnimationFrame(Advance);
        }
    }

    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 1 || bounds.Height < 1)
        {
            return;
        }

        context.Custom(new Frame(this, bounds, Body, View(), _moving, _still));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Wake();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == BodyProperty || change.Property == LightingProperty || change.Property == LightProperty || change.Property == BackdropProperty || change.Property == BoundsProperty || change.Property == MotionProperty)
        {
            TellDetail();
            Wake();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var properties = e.GetCurrentPoint(this).Properties;
        if (_from is not null || !(properties.IsLeftButtonPressed || properties.IsRightButtonPressed))
        {
            return;
        }

        Focus();
        e.Handled = true;
        if (properties.IsLeftButtonPressed && e.ClickCount == 2)
        {
            TurnedOver?.Invoke(this, EventArgs.Empty);
            return;
        }

        _from = e.GetPosition(this);
        _movesLight = properties.IsRightButtonPressed;
        e.Pointer.Capture(this);
        if (!_movesLight)
        {
            Motion?.Grab();
        }

        Wake();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_from is not { } from)
        {
            return;
        }

        var now = e.GetPosition(this);
        var (right, down) = ((now.X - from.X) / Bounds.Height, (now.Y - from.Y) / Bounds.Height);
        _from = now;
        if (_movesLight)
        {
            Light = CardMotion.MoveLight(Light, right, down);
        }
        else
        {
            Motion?.Drag(right, down);
        }

        Wake();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        LetGo();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        LetGo();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        var at = e.GetPosition(this);
        Motion?.ZoomBy(e.Delta.Y, (at.X - (Bounds.Width / 2)) / Bounds.Height, (at.Y - (Bounds.Height / 2)) / Bounds.Height);
        e.Handled = true;
        Wake();
    }

    private void LetGo()
    {
        if (_from is not null)
        {
            _from = null;
            if (!_movesLight)
            {
                Motion?.Release();
            }

            Wake();
        }
    }

    private CardView View() => Motion is { } motion
        ? new CardView(motion.Pose, motion.Zoom, (CardLighting)Lighting, Light, Backdrop) { Shift = motion.Shift }
        : new CardView(default, 1, (CardLighting)Lighting, Light, Backdrop);

    private void Advance(TimeSpan now)
    {
        _asked = false;
        var seconds = _last is { } last ? (now - last).TotalSeconds : 1 / 60.0;
        var before = Motion?.Zoom;
        _moving = Motion?.Advance(seconds) == true;
        _last = _moving ? now : null;
        if (Motion?.Zoom != before)
        {
            TellDetail();
        }

        // Once more when it has stopped, with all the pixels.
        InvalidateVisual();
        if (IsOnProcessor)
        {
            DrawOnProcessor();
        }

        if (_moving || _painter.HasWork)
        {
            Wake();
        }
    }

    private void TellDetail()
    {
        if (Body is { } body && Bounds.Height > 0)
        {
            var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
            var size = new SKSizeI((int)(Bounds.Width * scaling), (int)(Bounds.Height * scaling));
            DetailChanged?.Invoke(this, CardSpace.PixelsPerMillimetre(size, body.Size, Motion?.Zoom ?? 1));
        }
    }

    // One picture at a time in the background, the newest view each time; the last one, once the card is still, is a good one.
    private async void DrawOnProcessor()
    {
        if (_drawing || Body is not { } card)
        {
            return;
        }

        _drawing = true;
        try
        {
            while (Body is { } body && IsOnProcessor)
            {
                var scaling = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
                var most = _moving ? MovingOnProcessor : StillOnProcessor;
                var shrink = Math.Min(scaling, most / Math.Max(Bounds.Width, Bounds.Height));
                var size = new SKSizeI(Math.Max(1, (int)(Bounds.Width * shrink)), Math.Max(1, (int)(Bounds.Height * shrink)));
                var wanted = (body, View(), size);
                if (_stillOf == wanted)
                {
                    return;
                }

                var pixels = await Task.Run(() => CardPictures.Draw(wanted.Item2, size, body, finer: 1));
                _still = SKImage.FromPixelCopy(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul), pixels);
                _stillOf = wanted;
                InvalidateVisual();
            }
        }
        finally
        {
            _drawing = false;
        }
    }

    // On the render thread, as is everything in Frame.
    private void NoGraphicsCard() => Dispatcher.UIThread.Post(() =>
    {
        if (!IsOnProcessor)
        {
            IsOnProcessor = true;
            Wake();
        }
    });

    private sealed class Frame(CardInSpace owner, Rect bounds, CardBody? card, CardView view, bool moving, SKImage? still) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public bool HitTest(Point p) => bounds.Contains(p);

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Dispose()
        {
        }

        public void Render(ImmediateDrawingContext context)
        {
            if (context.TryGetFeature<ISkiaSharpApiLeaseFeature>() is not { } feature)
            {
                return;
            }

            using var skia = feature.Lease();
            var canvas = skia.SkCanvas;
            var scale = canvas.TotalMatrix.ScaleX;
            var size = new SKSizeI(Math.Max(1, (int)MathF.Ceiling((float)bounds.Width * scale)), Math.Max(1, (int)MathF.Ceiling((float)bounds.Height * scale)));
            var saved = canvas.Save();
            canvas.Scale(1 / scale);
            if (skia.GrContext is { } graphics)
            {
                Paint(canvas, graphics, size);
                owner._painter.Work(graphics);
            }
            else
            {
                owner.NoGraphicsCard();
                if (still is not null)
                {
                    canvas.DrawImage(still, SKRect.Create(size.Width, size.Height), new SKSamplingOptions(SKCubicResampler.Mitchell));
                }
            }

            canvas.RestoreToCount(saved);
        }

        private void Paint(SKCanvas canvas, GRContext graphics, SKSizeI size)
        {
            var pace = owner._pace;
            var timed = moving && pace.TimesNext((double)size.Width * size.Height);
            if (timed)
            {
                // What was waiting isn't this frame's to pay for.
                canvas.Flush();
                graphics.Flush(submit: true, synchronous: true);
            }

            var began = Stopwatch.GetTimestamp();
            var part = moving ? pace.Scale : 1;
            if (part >= 1)
            {
                CardSpace.Draw(canvas, size, view, card, onGraphicsCard: true);
            }
            else
            {
                var fewer = new SKSizeI(Math.Max(1, (int)(size.Width * part)), Math.Max(1, (int)(size.Height * part)));
                using var surface = SKSurface.Create(graphics, budgeted: true, new SKImageInfo(fewer.Width, fewer.Height));
                if (surface is null)
                {
                    return;
                }

                surface.Canvas.Clear(SKColors.Transparent);
                CardSpace.Draw(surface.Canvas, fewer, view, card, onGraphicsCard: true);
                using var picture = surface.Snapshot();
                canvas.DrawImage(picture, SKRect.Create(size.Width, size.Height), new SKSamplingOptions(SKFilterMode.Linear));
            }

            if (timed)
            {
                canvas.Flush();
                graphics.Flush(submit: true, synchronous: true);
                pace.Took(Stopwatch.GetElapsedTime(began).TotalMilliseconds);
            }
        }
    }
}
