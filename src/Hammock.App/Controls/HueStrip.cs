using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace Hammock.App.Controls;

/// <summary>
/// The colour picker's hue strip: the colour wheel unrolled from red at the top, through yellow, green, cyan, blue and
/// magenta, back to red at the bottom, as in Adobe's picker. Click or drag to choose a hue (0–360°).
/// </summary>
public sealed class HueStrip : Control
{
    public static readonly StyledProperty<double> HueProperty =
        AvaloniaProperty.Register<HueStrip, double>(nameof(Hue), defaultBindingMode: BindingMode.TwoWay);

    private static readonly IBrush Rainbow = new LinearGradientBrush
    {
        StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
        EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
        GradientStops =
        {
            new GradientStop(Color.FromRgb(255, 0, 0), 0),
            new GradientStop(Color.FromRgb(255, 0, 255), 1 / 6.0),
            new GradientStop(Color.FromRgb(0, 0, 255), 2 / 6.0),
            new GradientStop(Color.FromRgb(0, 255, 255), 3 / 6.0),
            new GradientStop(Color.FromRgb(0, 255, 0), 4 / 6.0),
            new GradientStop(Color.FromRgb(255, 255, 0), 5 / 6.0),
            new GradientStop(Color.FromRgb(255, 0, 0), 1),
        },
    };

    private static readonly IPen MarkOuter = new Pen(Brushes.Black, 1);
    private static readonly IPen MarkInner = new Pen(Brushes.White, 1.5);
    private bool _dragging;

    static HueStrip() => AffectsRender<HueStrip>(HueProperty);

    public HueStrip()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public double Hue
    {
        get => GetValue(HueProperty);
        set => SetValue(HueProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        var box = new Rect(Bounds.Size);
        context.FillRectangle(Rainbow, box);

        // Adobe's strip runs red at the top through magenta: hue counts up from the bottom.
        var y = (1 - (Hue / 360)) * box.Height;
        if (Hue <= 0)
        {
            y = box.Height;
        }

        var mark = new Rect(-1, y - 3, box.Width + 2, 6);
        context.DrawRectangle(null, MarkOuter, mark.Inflate(1));
        context.DrawRectangle(null, MarkInner, mark);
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
        if (Bounds.Height > 0)
        {
            Hue = Math.Clamp(1 - (point.Y / Bounds.Height), 0, 1) * 360 % 360;
        }
    }
}
