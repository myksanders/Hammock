using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Hammock.App.Controls;

/// <summary>
/// One of the window's panels: a cut-corner frame with a title tab at the top (Theme/Controls.axaml).
/// <see cref="HeaderedContentControl.Header"/> is the title; <see cref="Tools"/> sits at the right of the title row.
/// </summary>
public sealed class HammockPanel : HeaderedContentControl
{
    public static readonly StyledProperty<object?> ToolsProperty =
        AvaloniaProperty.Register<HammockPanel, object?>(nameof(Tools));

    public object? Tools
    {
        get => GetValue(ToolsProperty);
        set => SetValue(ToolsProperty, value);
    }
}
