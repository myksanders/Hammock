using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Hammock.App.Controls;
using Hammock.App.ViewModels;
using Hammock.Evaluation;

namespace Hammock.App.Views;

/// <summary>
/// The box for editing a card's text in place (<see cref="CardTextEditor"/>). Enter adds a line in a multi-line field
/// and finishes in a one-line one; Ctrl+Enter finishes; Esc cancels; clicking away finishes.
/// </summary>
internal sealed partial class CardTextBox : UserControl
{
    public CardTextBox()
    {
        InitializeComponent();
        WordsBox.AddHandler(KeyDownEvent, OnWordsKeyDown, RoutingStrategies.Tunnel);
        LostFocus += (_, _) => Dispatcher.UIThread.Post(FinishIfLeft, DispatcherPriority.Input);
    }

    private CardTextEditor? Editor => DataContext as CardTextEditor;

    /// <summary>
    /// Puts the box just under <paramref name="frame"/> (card points) as <paramref name="canvas"/> shows it, as wide as
    /// the frame (at least wide enough to type in), so the frame stays in view and shows what is typed; above it when
    /// there's no room below. The box sits in a <see cref="Canvas"/> laid over the card canvas.
    /// </summary>
    public void PlaceUnder(CardCanvas canvas, RectD frame)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        var topLeft = canvas.ToScreen(new PointD(frame.X, frame.Y));
        var bottomRight = canvas.ToScreen(new PointD(frame.X + frame.Width, frame.Y + frame.Height));
        var width = Math.Max(MinimumWidth, bottomRight.X - topLeft.X);
        Width = width;
        Measure(new Size(width, double.PositiveInfinity));
        var height = DesiredSize.Height;
        var below = bottomRight.Y + Gap;
        var top = below + height <= canvas.Bounds.Height || topLeft.Y - height - Gap < 0 ? below : topLeft.Y - height - Gap;
        Canvas.SetLeft(this, Math.Clamp(topLeft.X, 0, Math.Max(0, canvas.Bounds.Width - width)));
        Canvas.SetTop(this, top);
    }

    private const double MinimumWidth = 260;
    private const double Gap = 6;

    /// <summary>Puts the cursor at the end of the words, ready to type.</summary>
    public void FocusWords()
    {
        WordsBox.Focus();
        WordsBox.CaretIndex = WordsBox.Text?.Length ?? 0;
    }

    private void OnWordsKeyDown(object? sender, KeyEventArgs e)
    {
        if (Editor is not { } editor)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            editor.Cancel();
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Return && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || !editor.IsMultiline))
        {
            editor.Finish();
            e.Handled = true;
        }
    }

    // Focus went somewhere else: outside the box, it's done. Choosing another field keeps editing.
    private void FinishIfLeft()
    {
        if (Editor is { } editor && IsVisible && !IsKeyboardFocusWithin && !FieldBox.IsDropDownOpen)
        {
            editor.Finish();
        }
    }
}
