using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>
/// One layer of a template: what the layers panel lists. Every layer has a name, a position
/// (<see cref="Transform"/>), an opacity from 0 to 1, and can be hidden or locked. Shapes are measured from
/// their own top-left corner.
/// </summary>
public abstract record Layer(LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked)
{
    /// <summary>How the layer, its look and all, mixes with what is beneath it.</summary>
    public LayerBlend Blend { get; init; }

    /// <summary>The finishes everywhere the layer covers (ADR 0062).</summary>
    public LayerFinish Finish { get; init; }

    /// <summary>
    /// Whether foil and gloss beneath the layer show through it, as ink printed over foil does, rather than being covered.
    /// </summary>
    public bool LetsFinishesThrough { get; init; }

    /// <summary>The layers inside this one: a group's children; none for any other layer.</summary>
    public virtual ValueList<Layer> Children => [];
}

/// <summary>
/// Layers kept together: hidden and locked as one, with whatever is inside. When <see cref="Clips"/> is set, the
/// first child is a clipping mask: only what lies inside its shape shows (as Illustrator's clipping masks).
/// <para>
/// A group is either a group in Illustrator's sense, picked and moved as one on the canvas, or, with
/// <see cref="IsFolder"/>, a folder of the layers panel (ADR 0027): it only keeps layers together in the panel, and a
/// click on the canvas picks the layer inside it. A folder never clips.
/// </para>
/// </summary>
public sealed record GroupLayer(
    LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked, ValueList<Layer> Layers, bool Clips = false, bool IsFolder = false)
    : Layer(Id, Name, Transform, Opacity, Visible, Locked)
{
    public override ValueList<Layer> Children => Layers;

    public static GroupLayer Create(string name, params ReadOnlySpan<Layer> layers) =>
        new(LayerId.New(), name, Transform.Identity, 1, true, false, [.. layers]);

    /// <summary>A folder of the layers panel holding <paramref name="layers"/>.</summary>
    public static GroupLayer Folder(string name, params ReadOnlySpan<Layer> layers) =>
        new(LayerId.New(), name, Transform.Identity, 1, true, false, [.. layers], IsFolder: true);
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

/// <summary>
/// A shape drawn with the pen tool. With a <see cref="Mirror"/>, <see cref="Path"/> is one side of it only: editing works on
/// that, and <see cref="Outline"/> is what shows.
/// </summary>
public sealed record PathLayer(
    LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked, Paint? Fill, Stroke? Stroke,
    PathGeometry Path)
    : ShapeLayer(Id, Name, Transform, Opacity, Visible, Locked, Fill, Stroke)
{
    /// <summary>The path's symmetry, or null for none.</summary>
    public PathMirror? Mirror { get; init; }

    /// <summary>The whole outline: the path and, when it is symmetrical, its other side.</summary>
    public PathGeometry Outline => Mirror is { } mirror ? mirror.Whole(Path) : Path;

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
    : Layer(Id, Name, Transform, Opacity, Visible, Locked)
{
    public PictureScaling Scaling { get; init; }
}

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
    public PictureScaling Scaling { get; init; }

    public static ArtFrameLayer Create(string name, Length x, Length y, Length width, Length height) =>
        new(LayerId.New(), name, Transform.At(x, y), 1, true, false, width, height);
}

/// <summary>
/// A box of text that wraps inside <see cref="Width"/> × <see cref="Height"/>: paragraphs, one after another, each
/// mixing fixed words and card fields in its own style (decision P), fitted together as <see cref="Fit"/> says.
/// </summary>
public sealed record TextLayer(
    LayerId Id, string Name, Transform Transform, double Opacity, bool Visible, bool Locked,
    ValueList<TextParagraph> Paragraphs, TextFit Fit, Length Width, Length Height)
    : Layer(Id, Name, Transform, Opacity, Visible, Locked)
{
    /// <summary>
    /// The line around the letters, or null for none. It lies behind them and shows <see cref="Stroke.Width"/> beyond their
    /// edge, so a thick one never eats into them. Symbols in the text have none.
    /// </summary>
    public Stroke? Stroke { get; init; }

    /// <summary>A frame of one paragraph.</summary>
    public static TextLayer Create(
        string name, Length x, Length y, Length width, Length height, ValueList<TextPart> content, TextStyle? style = null, TextFit? fit = null) =>
        new(LayerId.New(), name, Transform.At(x, y), 1, true, false, [new TextParagraph(content, style ?? TextStyle.Default)], fit ?? TextFit.Default, width, height);

    /// <summary>Every part of every paragraph, in order: where the frame uses fields.</summary>
    public IEnumerable<TextPart> Parts => Paragraphs.SelectMany(p => p.Content);

    /// <summary>The frame with each paragraph's look changed by <paramref name="change"/>.</summary>
    public TextLayer WithStyles(Func<TextStyle, TextStyle> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        return this with { Paragraphs = [.. Paragraphs.Select(p => p with { Style = change(p.Style) })] };
    }
}
