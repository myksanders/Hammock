using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Hammock.App.Controls;

/// <summary>A small dot in a palette colour named by its key: what a node is for, or what a port carries.</summary>
internal sealed class FamilyDot : Control
{
    public static readonly StyledProperty<string?> ColourProperty = AvaloniaProperty.Register<FamilyDot, string?>(nameof(Colour));

    static FamilyDot()
    {
        AffectsRender<FamilyDot>(ColourProperty);
        WidthProperty.OverrideDefaultValue<FamilyDot>(8);
        HeightProperty.OverrideDefaultValue<FamilyDot>(8);
    }

    public string? Colour
    {
        get => GetValue(ColourProperty);
        set => SetValue(ColourProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        if (Colour is { } key && this.TryFindResource(key, out var found) && found is IBrush brush)
        {
            context.DrawEllipse(brush, null, new Rect(Bounds.Size));
        }
    }
}
