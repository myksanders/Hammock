using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>
/// One layer of a template: what the layers panel lists. Every layer has a name, a position
/// (<see cref="Transform"/>), an opacity from 0 to 1, and can be hidden or locked. Shapes are measured from
/// their own top-left corner.
/// </summary>
public abstract record Layer(LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked)
{
    /// <summary>The layers inside this one: a group's children; none for any other layer.</summary>
    public virtual ValueList<Layer> Children => [];
}

/// <summary>
/// Layers kept together: moved, hidden and locked as one. When <see cref="Clips"/> is set, the first child is a
/// clipping mask: only what lies inside its shape shows (as Illustrator's clipping masks).
/// </summary>
public sealed record GroupLayer(LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked, ValueList<Layer> Layers, bool Clips = false)
    : Layer(Id, Name, Transform, Opacity, Visible, Locked)
{
    public override ValueList<Layer> Children => Layers;

    public static GroupLayer Create(string name, params ReadOnlySpan<Layer> layers) =>
        new(LayerId.New(), name, Transform.Identity, 1, true, false, [.. layers]);
}

/// <summary>A layer with an area that can be filled and outlined: rectangles, ellipses, paths.</summary>
public abstract record ShapeLayer(LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked, Paint? Fill, Stroke? Stroke)
    : Layer(Id, Name, Transform, Opacity, Visible, Locked);

/// <summary>A rectangle, with rounded corners when <see cref="CornerRadius"/> is above zero.</summary>
public sealed record RectangleLayer(
    LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked, Paint? Fill, Stroke? Stroke,
    Length Width, Length Height, Length CornerRadius = default)
    : ShapeLayer(Id, Name, Transform, Opacity, Visible, Locked, Fill, Stroke)
{
    public static RectangleLayer Create(string name, Length x, Length y, Length width, Length height, Paint? fill = null, Stroke? stroke = null) =>
        new(LayerId.New(), name, Transform.At(x, y), 1, true, false, fill, stroke, width, height);
}

/// <summary>An ellipse filling a <see cref="Width"/> × <see cref="Height"/> box.</summary>
public sealed record EllipseLayer(
    LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked, Paint? Fill, Stroke? Stroke,
    Length Width, Length Height)
    : ShapeLayer(Id, Name, Transform, Opacity, Visible, Locked, Fill, Stroke)
{
    public static EllipseLayer Create(string name, Length x, Length y, Length width, Length height, Paint? fill = null, Stroke? stroke = null) =>
        new(LayerId.New(), name, Transform.At(x, y), 1, true, false, fill, stroke, width, height);
}

/// <summary>A shape drawn with the pen tool.</summary>
public sealed record PathLayer(
    LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked, Paint? Fill, Stroke? Stroke,
    PathGeometry Path)
    : ShapeLayer(Id, Name, Transform, Opacity, Visible, Locked, Fill, Stroke)
{
    public static PathLayer Create(string name, PathGeometry path, Paint? fill = null, Stroke? stroke = null) =>
        new(LayerId.New(), name, Transform.Identity, 1, true, false, fill, stroke, path);
}

/// <summary>How a picture fills its box.</summary>
public enum ImageFit
{
    /// <summary>Covers the whole box, cropping what sticks out.</summary>
    Fill,

    /// <summary>Shows the whole picture inside the box, leaving empty space if the shapes differ.</summary>
    Fit,

    /// <summary>Sized and placed by hand, with <see cref="ArtFrameLayer.Offset"/> and <see cref="ArtFrameLayer.Scale"/>.</summary>
    Manual,
}

/// <summary>
/// A picture that belongs to the project, such as a frame texture or an icon. <see cref="Asset"/> is its path
/// inside the project's assets folder, with forward slashes ("icons/attack.png").
/// </summary>
public sealed record ImageLayer(
    LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked,
    string Asset, Length Width, Length Height, ImageFit Fit = ImageFit.Fit)
    : Layer(Id, Name, Transform, Opacity, Visible, Locked);

/// <summary>
/// The box each card's own art appears in. The art itself is linked per card, outside the project (decision E).
/// With <see cref="ImageFit.Manual"/>, the art is scaled by <see cref="Scale"/> (1 = its size at the art's own
/// resolution) and its top-left corner placed at <see cref="Offset"/> inside the box.
/// </summary>
public sealed record ArtFrameLayer(
    LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked,
    Length Width, Length Height, ImageFit Fit = ImageFit.Fill, LengthPoint Offset = default, double Scale = 1)
    : Layer(Id, Name, Transform, Opacity, Visible, Locked)
{
    public static ArtFrameLayer Create(string name, Length x, Length y, Length width, Length height) =>
        new(LayerId.New(), name, Transform.At(x, y), 1, true, false, width, height);
}

/// <summary>A box of text that wraps inside <see cref="Width"/> × <see cref="Height"/>, mixing fixed words and card fields.</summary>
public sealed record TextLayer(
    LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked,
    ValueList<TextPart> Content, TextStyle Style, Length Width, Length Height)
    : Layer(Id, Name, Transform, Opacity, Visible, Locked)
{
    public static TextLayer Create(string name, Length x, Length y, Length width, Length height, ValueList<TextPart> content, TextStyle? style = null) =>
        new(LayerId.New(), name, Transform.At(x, y), 1, true, false, content, style ?? TextStyle.Default, width, height);
}
