using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace Hammock.App.Controls;

/// <summary>
/// The colour picker's big square: saturation from left to right and brightness from bottom to top, for
/// <see cref="Hue"/>. Click or drag to choose; the ring shows the colour chosen. Its colours are the picker's content,
/// not the theme's, so they are drawn here rather than taken from the palette.
/// </summary>
public sealed class ColourField : Control
{
    public static readonly StyledProperty<double> HueProperty =
        AvaloniaProperty.Register<ColourField, double>(nameof(Hue));

    public static readonly StyledProperty<double> SaturationProperty =
        AvaloniaProperty.Register<ColourField, double>(nameof(Saturation), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<double> BrightnessProperty =
        AvaloniaProperty.Register<ColourField, double>(nameof(Brightness), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>The pure hue, as a brush: the square's top-right corner.</summary>
    public static readonly StyledProperty<IBrush?> HueBrushProperty =
        AvaloniaProperty.Register<ColourField, IBrush?>(nameof(HueBrush));

    private static readonly IBrush Whiten = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(1, 0, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) },
    };

    private static readonly IBrush Darken = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops = { new GradientStop(Color.FromArgb(0, 0, 0, 0), 0), new GradientStop(Colors.Black, 1) },
    };

    private static readonly IPen RingOuter = new Pen(Brushes.Black, 1);
    private static readonly IPen RingInner = new Pen(Brushes.White, 1.5);
    private bool _dragging;

    static ColourField()
    {
        AffectsRender<ColourField>(HueBrushProperty, SaturationProperty, BrightnessProperty);
        FocusableProperty.OverrideDefaultValue<ColourField>(true);
    }

    public ColourField()
    {
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    public double Hue
    {
        get => GetValue(HueProperty);
        set => SetValue(HueProperty, value);
    }

    public double Saturation
    {
        get => GetValue(SaturationProperty);
        set => SetValue(SaturationProperty, value);
    }

    public double Brightness
    {
        get => GetValue(BrightnessProperty);
        set => SetValue(BrightnessProperty, value);
    }

    public IBrush? HueBrush
    {
        get => GetValue(HueBrushProperty);
        set => SetValue(HueBrushProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var box = new Rect(Bounds.Size);
        context.FillRectangle(HueBrush ?? Brushes.Red, box);
        context.FillRectangle(Whiten, box);
        context.FillRectangle(Darken, box);
        var at = new Point(Saturation * box.Width, (1 - Brightness) * box.Height);
        context.DrawEllipse(null, RingOuter, at, 6, 6);
        context.DrawEllipse(null, RingInner, at, 5, 5);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        _dragging = true;
        e.Pointer.Capture(this);
        PickAt(e.GetPosition(this));
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_dragging)
        {
            PickAt(e.GetPosition(this));
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;
        e.Pointer.Capture(null);
    }

    private void PickAt(Point point)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        Saturation = Math.Clamp(point.X / Bounds.Width, 0, 1);
        Brightness = Math.Clamp(1 - (point.Y / Bounds.Height), 0, 1);
    }
}
