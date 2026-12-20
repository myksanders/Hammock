using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Hammock.App.ViewModels;
using Hammock.Services.Design;

namespace Hammock.App.Controls;

/// <summary>
/// A text box holding a number that can also be dragged, as in Adobe's apps: press on it and drag up (or right, with
/// the preference) to raise the number, down (or left) to lower it, one <see cref="Step"/> per pixel. A click without
/// a drag goes into the box with its text selected, ready to type over. In the box, the up and down arrow keys step
/// the number. Shift makes steps ten times bigger and Alt ten times finer, while dragging or with the arrows.
/// <para>
/// The box only changes its text; whoever shows it commits that text as for a typed value, on
/// <see cref="SteppedEvent"/>. A drag raises <see cref="ScrubStartedEvent"/> and <see cref="ScrubEndedEvent"/> around
/// its steps, so they can be undone as one.
/// </para>
/// </summary>
public sealed class NumberBox : TextBox
{
    /// <summary>How far the pointer moves before a press becomes a drag, so a slightly shaky click still types.</summary>
    private const double DragThreshold = 3;

    public static readonly StyledProperty<double> StepProperty =
        AvaloniaProperty.Register<NumberBox, double>(nameof(Step), 1);

    public static readonly StyledProperty<double> MinimumProperty =
        AvaloniaProperty.Register<NumberBox, double>(nameof(Minimum), double.MinValue);

    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<NumberBox, double>(nameof(Maximum), double.MaxValue);

    /// <summary>
    /// Whether dragging runs left to right instead of up and down: the person's preference, set once on the window and
    /// inherited by every box in it.
    /// </summary>
    public static readonly AttachedProperty<bool> DragsAcrossProperty =
        AvaloniaProperty.RegisterAttached<NumberBox, Control, bool>("DragsAcross", inherits: true);

    /// <summary>The text changed by a step (a drag or an arrow key) and should be applied.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> SteppedEvent =
        RoutedEvent.Register<NumberBox, RoutedEventArgs>(nameof(Stepped), RoutingStrategies.Bubble);

    public static readonly RoutedEvent<RoutedEventArgs> ScrubStartedEvent =
        RoutedEvent.Register<NumberBox, RoutedEventArgs>(nameof(ScrubStarted), RoutingStrategies.Bubble);

    public static readonly RoutedEvent<RoutedEventArgs> ScrubEndedEvent =
        RoutedEvent.Register<NumberBox, RoutedEventArgs>(nameof(ScrubEnded), RoutingStrategies.Bubble);

    private Point? _pressedAt;
    private Point _last;
    private bool _scrubbing;
    private string _startText = "";
    private double _offset;

    public NumberBox()
    {
        UpdateCursor();

        // Tunnelling, so the press is seen before the text inside the box takes it to place the caret.
        AddHandler(PointerPressedEvent, OnPressing, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerMovedEvent, OnMoving, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerReleasedEvent, OnReleasing, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    protected override Type StyleKeyOverride => typeof(TextBox);

    /// <summary>How much one arrow press, or one pixel of drag, changes the number.</summary>
    public double Step
    {
        get => GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    public double Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public bool IsScrubbing => _scrubbing;

    public static bool GetDragsAcross(Control control) => control.GetValue(DragsAcrossProperty);

    public static void SetDragsAcross(Control control, bool value) => control.SetValue(DragsAcrossProperty, value);

    public event EventHandler<RoutedEventArgs> Stepped
    {
        add => AddHandler(SteppedEvent, value);
        remove => RemoveHandler(SteppedEvent, value);
    }

    public event EventHandler<RoutedEventArgs> ScrubStarted
    {
        add => AddHandler(ScrubStartedEvent, value);
        remove => RemoveHandler(ScrubStartedEvent, value);
    }

    public event EventHandler<RoutedEventArgs> ScrubEnded
    {
        add => AddHandler(ScrubEndedEvent, value);
        remove => RemoveHandler(ScrubEndedEvent, value);
    }

    /// <summary>Changes the number by <paramref name="steps"/> steps from what the box shows, and says so.</summary>
    public void StepBy(double steps)
    {
        if (NumberText.Step(Text, steps * Step, Minimum, Maximum, Wording.Culture) is { } text && text != Text)
        {
            Text = text;
            RaiseEvent(new RoutedEventArgs(SteppedEvent));
        }
    }

    /// <summary>How many steps a key or a pixel is worth with these keys held: Shift ten, Alt a tenth.</summary>
    public static double Rate(KeyModifiers keys) =>
        keys.HasFlag(KeyModifiers.Shift) ? 10 : keys.HasFlag(KeyModifiers.Alt) ? 0.1 : 1;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsFocusedProperty || change.Property == DragsAcrossProperty)
        {
            UpdateCursor();
        }
    }

    private void OnPressing(object? sender, PointerPressedEventArgs e)
    {
        // In the box, the pointer places the caret and selects as in any text box.
        if (IsFocused || !IsEnabled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _pressedAt = _last = e.GetPosition(this);
        _scrubbing = false;
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnMoving(object? sender, PointerEventArgs e)
    {
        if (_pressedAt is not { } start)
        {
            return;
        }

        var at = e.GetPosition(this);
        if (!_scrubbing)
        {
            if (Math.Abs(at.X - start.X) < DragThreshold && Math.Abs(at.Y - start.Y) < DragThreshold)
            {
                e.Handled = true;
                return;
            }

            _scrubbing = true;
            _startText = Text ?? "";
            _offset = 0;
            RaiseEvent(new RoutedEventArgs(ScrubStartedEvent));
        }

        // Up (or right) raises the number; the rate follows the keys held now, so a drag can speed up or slow down.
        var moved = GetDragsAcross(this) ? at.X - _last.X : _last.Y - at.Y;
        _last = at;
        _offset += moved * Rate(e.KeyModifiers);
        if (NumberText.Step(_startText, Math.Round(_offset, 1) * Step, Minimum, Maximum, Wording.Culture) is { } text && text != Text)
        {
            Text = text;
            RaiseEvent(new RoutedEventArgs(SteppedEvent));
        }

        e.Handled = true;
    }

    private void OnReleasing(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressedAt is null)
        {
            return;
        }

        _pressedAt = null;
        e.Handled = true;
        var scrubbed = _scrubbing;
        _scrubbing = false;
        e.Pointer.Capture(null);
        if (scrubbed)
        {
            RaiseEvent(new RoutedEventArgs(ScrubEndedEvent));
            return;
        }

        // A click: into the box, ready to type over the number.
        Focus();
        SelectAll();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        if (_scrubbing)
        {
            _scrubbing = false;
            RaiseEvent(new RoutedEventArgs(ScrubEndedEvent));
        }

        _pressedAt = null;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key is Key.Up or Key.Down)
        {
            StepBy((e.Key == Key.Up ? 1 : -1) * Rate(e.KeyModifiers));
            e.Handled = true;
            return;
        }

        base.OnKeyDown(e);
    }

    // Outside the box the pointer shows the drag; inside, it's a text cursor as usual.
    private void UpdateCursor() =>
        Cursor = IsFocused ? new Cursor(StandardCursorType.Ibeam)
            : new Cursor(GetDragsAcross(this) ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth);
}
