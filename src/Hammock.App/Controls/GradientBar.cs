using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Hammock.App.ViewModels;

namespace Hammock.App.Controls;

/// <summary>
/// A gradient's colours on a bar, with a mark under each one between the ends. Click the bar to add a colour, drag a mark
/// to move it, drag it off the bar (or press Delete) to take it away, double-click it to change its colour. The ends'
/// marks are square: they belong to the node's own colours and stay where they are.
/// </summary>
internal sealed class GradientBar : Control
{
    public static readonly StyledProperty<ColoursSettingRow?> RowProperty = AvaloniaProperty.Register<GradientBar, ColoursSettingRow?>(nameof(Row));

    private const double BarHeight = 18;
    private const double MarkTop = BarHeight + 2;
    private const double MarkWidth = 11;
    private const double MarkHeight = 15;

    // The bar is as far in as half a mark, so the end marks aren't cut.
    private const double Inset = (MarkWidth / 2) + 1;

    /// <summary>How far above or below the bar a mark is let go to take it away.</summary>
    private const double Off = 22;

    private bool _held;
    private bool _moved;
    private Point _pressed;

    // Whether letting go without moving changes the colour: the second click of a double-click.
    private bool _picks;

    static GradientBar()
    {
        FocusableProperty.OverrideDefaultValue<GradientBar>(true);
        HeightProperty.OverrideDefaultValue<GradientBar>(MarkTop + MarkHeight + 1);
    }

    public GradientBar()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
    }

    public ColoursSettingRow? Row
    {
        get => GetValue(RowProperty);
        set => SetValue(RowProperty, value);
    }

    /// <summary>Where along the control a place on the row is.</summary>
    public double At(double place) => Inset + (place * Math.Max(1, Bounds.Width - (2 * Inset)));

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == RowProperty)
        {
            if (change.OldValue is ColoursSettingRow old)
            {
                old.PropertyChanged -= OnRowChanged;
            }

            if (change.NewValue is ColoursSettingRow row)
            {
                row.PropertyChanged += OnRowChanged;
            }

            InvalidateVisual();
        }
    }

    private void OnRowChanged(object? sender, EventArgs e) => InvalidateVisual();

    public override void Render(DrawingContext context)
    {
        // Everywhere on the control takes the pointer, not only what is painted.
        context.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));
        if (Row is not { } row)
        {
            return;
        }

        var all = row.All;
        var line = new Pen(Find("Hammock.Line"), 1);
        context.DrawRectangle(Fill(all, row.Bands), line, new Rect(At(0), 0.5, At(1) - At(0), BarHeight - 1), 2, 2);

        if (row.HasEnds)
        {
            DrawEnd(context, all[0], line);
            DrawEnd(context, all[^1], line);
        }

        var marks = row.Marks;
        for (var i = 0; i < marks.Count; i++)
        {
            if (i != row.Selected)
            {
                DrawMark(context, marks[i], new Pen(Find("Hammock.TextSoft"), 1));
            }
        }

        if (row.Selected >= 0 && row.Selected < marks.Count)
        {
            DrawMark(context, marks[row.Selected], new Pen(Find("Hammock.Accent"), 2));
        }
    }

    /// <summary>A row of colours from left to right: running into each other, or side by side when there are <paramref name="bands"/>.</summary>
    internal static LinearGradientBrush Fill(IReadOnlyList<BarColour> all, IReadOnlyList<(double From, double To, Color Colour)> bands)
    {
        var brush = new LinearGradientBrush { StartPoint = new RelativePoint(0, 0.5, RelativeUnit.Relative), EndPoint = new RelativePoint(1, 0.5, RelativeUnit.Relative) };
        foreach (var (from, to, colour) in bands)
        {
            brush.GradientStops.Add(new GradientStop(colour, from));
            brush.GradientStops.Add(new GradientStop(colour, to));
        }

        foreach (var colour in bands.Count > 0 ? [] : all)
        {
            brush.GradientStops.Add(new GradientStop(colour.Colour, colour.Place));
        }

        return brush;
    }

    private void DrawEnd(DrawingContext context, BarColour end, Pen line) =>
        context.DrawRectangle(new SolidColorBrush(end.Colour), line, new Rect(At(end.Place) - 4, MarkTop + 5, 8, 8));

    // A house: its roof points at the colour's place on the bar.
    private void DrawMark(DrawingContext context, BarColour mark, Pen line)
    {
        var x = At(mark.Place);
        var house = new StreamGeometry();
        using (var draw = house.Open())
        {
            draw.BeginFigure(new Point(x, MarkTop), true);
            draw.LineTo(new Point(x + (MarkWidth / 2), MarkTop + 5));
            draw.LineTo(new Point(x + (MarkWidth / 2), MarkTop + MarkHeight - 1));
            draw.LineTo(new Point(x - (MarkWidth / 2), MarkTop + MarkHeight - 1));
            draw.LineTo(new Point(x - (MarkWidth / 2), MarkTop + 5));
            draw.EndFigure(true);
        }

        context.DrawGeometry(new SolidColorBrush(mark.Colour), line, house);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (Row is not { } row || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        Focus();
        var at = e.GetPosition(this);
        var mark = MarkAt(row, at);
        e.Handled = true;
        if (mark >= 0)
        {
            row.Hold(mark);
        }
        else if (at.Y <= BarHeight + 2 || !row.HasEnds || at.X > At(0) + MarkWidth && at.X < At(1) - MarkWidth)
        {
            row.Add(PlaceAt(at.X));
        }
        else
        {
            return;
        }

        (_held, _moved, _pressed, _picks) = (true, false, at, mark >= 0 && e.ClickCount == 2);
        e.Pointer.Capture(this);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        if (_held && Row is { } row && (_moved || Point.Distance(at, _pressed) > 2))
        {
            _moved = true;
            row.Move(at.Y < -Off || at.Y > Bounds.Height + Off ? null : PlaceAt(at.X));
            e.Handled = true;
        }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_held)
        {
            _held = false;
            Row?.Release();
            e.Pointer.Capture(null);
            e.Handled = true;
            if (_picks && !_moved)
            {
                Row?.PickCommand.Execute(null);
            }
        }
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_held)
        {
            _held = false;
            Row?.Release();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (Row is not { } row)
        {
            return;
        }

        var step = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.1 : 0.01;
        switch (e.Key)
        {
            case Key.Escape when _held:
                _held = false;
                row.Cancel();
                break;
            case Key.Delete or Key.Back when row.HasSelected: row.RemoveCommand.Execute(null); break;
            case Key.Left when row.HasSelected: row.Nudge(-step); break;
            case Key.Right when row.HasSelected: row.Nudge(step); break;
            case Key.Enter or Key.Return when row.HasSelected: row.PickCommand.Execute(null); break;
            default: return;
        }

        e.Handled = true;
    }

    private double PlaceAt(double x) => Math.Clamp((x - Inset) / Math.Max(1, Bounds.Width - (2 * Inset)), 0, 1);

    // The selected mark is on top, so it is tried first; then the nearest.
    private int MarkAt(ColoursSettingRow row, Point at)
    {
        if (at.Y < MarkTop - 1)
        {
            return -1;
        }

        var marks = row.Marks;
        bool Hit(int i) => Math.Abs(At(marks[i].Place) - at.X) <= (MarkWidth / 2) + 1;
        if (row.Selected >= 0 && row.Selected < marks.Count && Hit(row.Selected))
        {
            return row.Selected;
        }

        return Enumerable.Range(0, marks.Count).Where(Hit).OrderBy(i => Math.Abs(At(marks[i].Place) - at.X)).FirstOrDefault(-1);
    }

    private IBrush Find(string key) => this.TryFindResource(key, out var value) && value is IBrush brush ? brush : Brushes.Gray;
}
