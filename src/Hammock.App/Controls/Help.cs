using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Hammock.App.Controls;

/// <summary>
/// F1: opens the guide at whatever the pointer is on. A panel or window says which part of the guide explains it with
/// <c>c:Help.Topic="printing.md#preflight"</c>, a link as the guide's own pages write them.
/// </summary>
public static class Help
{
    public static readonly AttachedProperty<string?> TopicProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Topic", typeof(Help));

    public static string? GetTopic(Control control) => (control ?? throw new ArgumentNullException(nameof(control))).GetValue(TopicProperty);

    public static void SetTopic(Control control, string? value) => (control ?? throw new ArgumentNullException(nameof(control))).SetValue(TopicProperty, value);

    /// <summary>Has F1 in the window ask for the guide at a topic (null where nothing names one).</summary>
    internal static void Listen(Window window, Action<string?> open) =>

        // On the way down, so F1 works wherever the keyboard is, a text box included.
        window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.F1 && e.KeyModifiers == KeyModifiers.None)
            {
                e.Handled = true;
                open(TopicFor(window));
            }
        }, RoutingStrategies.Tunnel);

    /// <summary>The topic under the pointer, or else where the keyboard is, or else the window's own.</summary>
    internal static string? TopicFor(Window window) =>
        window.GetVisualDescendants().OfType<Control>().LastOrDefault(c => c.IsPointerOver && GetTopic(c) is not null) is { } pointed ? GetTopic(pointed)
        : (window.FocusManager?.GetFocusedElement() as Visual)?.GetSelfAndVisualAncestors().OfType<Control>().Select(GetTopic).FirstOrDefault(t => t is not null)
          ?? window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible).Select(GetTopic).FirstOrDefault(t => t is not null)
          ?? GetTopic(window);
}
