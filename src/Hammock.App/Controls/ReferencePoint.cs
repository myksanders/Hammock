using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace Hammock.App.Controls;

/// <summary>
/// Illustrator's reference point: nine points on a square, one chosen. X and Y in the properties panel give the
/// chosen point's place, and sizes and turns typed there keep it still. <see cref="Index"/> counts the points
/// along rows from the top left (0) to the bottom right (8); 4 is the centre. The arrow keys move the choice.
/// </summary>
public sealed class ReferencePoint : Control
{
    public static readonly StyledProperty<int> IndexProperty =
        AvaloniaProperty.Register<ReferencePoint, int>(nameof(Index), 4, defaultBindingMode: BindingMode.TwoWay, coerce: (_, i) => Math.Clamp(i, 0, 8));

    /// <summary>The lines and the points not chosen.</summary>
    public static readonly StyledProperty<IBrush?> LineProperty =
        AvaloniaProperty.Register<ReferencePoint, IBrush?>(nameof(Line));

    /// <summary>The chosen point.</summary>
    public static readonly StyledProperty<IBrush?> ChosenProperty =
        AvaloniaProperty.Register<ReferencePoint, IBrush?>(nameof(Chosen));

    private const double Dot = 3.5;

    static ReferencePoint()
    {
        AffectsRender<ReferencePoint>(IndexProperty, LineProperty, ChosenProperty);
        FocusableProperty.OverrideDefaultValue<ReferencePoint>(true);
        WidthProperty.OverrideDefaultValue<ReferencePoint>(40);
        HeightProperty.OverrideDefaultValue<ReferencePoint>(40);
        CursorProperty.OverrideDefaultValue<ReferencePoint>(new Cursor(StandardCursorType.Hand));
    }

    public int Index
    {
        get => GetValue(IndexProperty);
        set => SetValue(IndexProperty, value);
    }

    public IBrush? Line
    {
        get => GetValue(LineProperty);
        set => SetValue(LineProperty, value);
    }

    public IBrush? Chosen
    {
        get => GetValue(ChosenProperty);
        set => SetValue(ChosenProperty, value);
    }

    /// <summary>Where point <paramref name="index"/> sits in the control.</summary>
    public Point PointAt(int index)
    {
        var inset = Dot + 3;
        var step = new Size((Bounds.Width - (2 * inset)) / 2, (Bounds.Height - (2 * inset)) / 2);
        return new Point(inset + (index % 3 * step.Width), inset + (index / 3 * step.Height));
    }

    public override void Render(DrawingContext context)
    {
        if (Line is null)
        {
            return;
        }

        var pen = new Pen(Line, 1);
        var (topLeft, bottomRight) = (PointAt(0), PointAt(8));
        context.DrawRectangle(null, pen, new Rect(topLeft, bottomRight));
        for (var i = 0; i < 9; i++)
        {
            var at = PointAt(i);
            var chosen = i == Index;
            var radius = chosen ? Dot + 0.5 : Dot - 1;
            context.DrawEllipse(chosen ? Chosen ?? Line : Line, null, at, radius, radius);
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var at = e.GetPosition(this);
        Index = Enumerable.Range(0, 9).MinBy(i => Distance(PointAt(i), at));
        Focus();
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        var (column, row) = (Index % 3, Index / 3);
        (column, row) = e.Key switch
        {
            Key.Left => (Math.Max(column - 1, 0), row),
            Key.Right => (Math.Min(column + 1, 2), row),
            Key.Up => (column, Math.Max(row - 1, 0)),
            Key.Down => (column, Math.Min(row + 1, 2)),
            _ => (column, row),
        };

        if (e.Key is Key.Left or Key.Right or Key.Up or Key.Down)
        {
            Index = (row * 3) + column;
            e.Handled = true;
        }
    }

    private static double Distance(Point a, Point b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
}
