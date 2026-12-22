using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Hammock.App.Controls;

/// <summary>
/// Shift+Enter in a box of card text types a line break inside the paragraph (decision S, ADR 0035): a backslash at the
/// end of the line, as Markdown writes one and a sheet would hold it. Enter on its own starts a new paragraph.
/// </summary>
public static class LineBreaks
{
    /// <summary>The backslash and line end that break a line without starting a paragraph.</summary>
    public const string Typed = "\\\n";

    public static readonly AttachedProperty<bool> InMarkdownProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("InMarkdown", typeof(LineBreaks));

    static LineBreaks()
    {
        InMarkdownProperty.Changed.AddClassHandler<TextBox>((box, e) =>
        {
            box.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            if (e.NewValue is true)
            {
                // Before the box's own handling, which would type a plain line end.
                box.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
            }
        });
    }

    public static bool GetInMarkdown(TextBox box) => box.GetValue(InMarkdownProperty);

    public static void SetInMarkdown(TextBox box, bool value) => box.SetValue(InMarkdownProperty, value);

    private static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is TextBox { AcceptsReturn: true, IsReadOnly: false } box
            && e.Key is Key.Enter or Key.Return
            && e.KeyModifiers == KeyModifiers.Shift)
        {
            // Typed as text input, so the box's own undo takes it back.
            box.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = Typed });
            e.Handled = true;
        }
    }
}
