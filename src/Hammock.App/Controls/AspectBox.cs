using Avalonia;
using Avalonia.Controls;

namespace Hammock.App.Controls;

/// <summary>Gives its child all the room there is in one shape: <see cref="Ratio"/> times as wide as high, in the middle.</summary>
internal sealed class AspectBox : Decorator
{
    public static readonly StyledProperty<double> RatioProperty = AvaloniaProperty.Register<AspectBox, double>(nameof(Ratio), 1, validate: r => r > 0);

    static AspectBox() => AffectsMeasure<AspectBox>(RatioProperty);

    public double Ratio
    {
        get => GetValue(RatioProperty);
        set => SetValue(RatioProperty, value);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = Fit(availableSize);
        Child?.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        Child?.Arrange(new Rect(finalSize).CenterRect(new Rect(Fit(finalSize))));
        return finalSize;
    }

    private Size Fit(Size room)
    {
        var height = Math.Min(room.Height, room.Width / Ratio);
        return double.IsFinite(height) ? new Size(height * Ratio, height) : default;
    }
}
