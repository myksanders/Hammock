using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Hammock.App.Controls;

/// <summary>
/// A panel frame with its top-right and bottom-left corners cut off at 45°, the signature shape of
/// Hammock's panels. Draws a fill and a hairline border; the child sits inside <see cref="Padding"/>.
/// </summary>
public sealed class ChamferBorder : Decorator
{
    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        Border.BackgroundProperty.AddOwner<ChamferBorder>();

    public static readonly StyledProperty<IBrush?> BorderBrushProperty =
        Border.BorderBrushProperty.AddOwner<ChamferBorder>();

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<ChamferBorder, double>(nameof(StrokeThickness), 1);

    /// <summary>How far the cut reaches along each edge, in pixels.</summary>
    public static readonly StyledProperty<double> ChamferProperty =
        AvaloniaProperty.Register<ChamferBorder, double>(nameof(Chamfer), 10);

    static ChamferBorder()
    {
        AffectsRender<ChamferBorder>(BackgroundProperty, BorderBrushProperty, StrokeThicknessProperty, ChamferProperty);
    }

    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    public IBrush? BorderBrush
    {
        get => GetValue(BorderBrushProperty);
        set => SetValue(BorderBrushProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public double Chamfer
    {
        get => GetValue(ChamferProperty);
        set => SetValue(ChamferProperty, value);
    }

    /// <summary>The outline, inset by half the stroke so the line stays inside the bounds.</summary>
    internal static StreamGeometry Outline(Size size, double chamfer, double stroke)
    {
        var h = stroke / 2;
        var (l, t, r, b) = (h, h, size.Width - h, size.Height - h);
        var c = Math.Max(0, Math.Min(chamfer, Math.Min(r - l, b - t) / 2));
        var geometry = new StreamGeometry();
        using var g = geometry.Open();
        g.BeginFigure(new Point(l, t), isFilled: true);
        g.LineTo(new Point(r - c, t));
        g.LineTo(new Point(r, t + c));
        g.LineTo(new Point(r, b));
        g.LineTo(new Point(l + c, b));
        g.LineTo(new Point(l, b - c));
        g.EndFigure(isClosed: true);
        return geometry;
    }

    public override void Render(DrawingContext context)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0)
        {
            return;
        }

        var pen = BorderBrush is null || StrokeThickness <= 0 ? null : new Pen(BorderBrush, StrokeThickness);
        context.DrawGeometry(Background, pen, Outline(Bounds.Size, Chamfer, pen is null ? 0 : StrokeThickness));
    }

    protected override Size MeasureOverride(Size availableSize) =>
        LayoutHelper.MeasureChild(Child, availableSize, Padding);

    protected override Size ArrangeOverride(Size finalSize) =>
        LayoutHelper.ArrangeChild(Child, finalSize, Padding);
}
