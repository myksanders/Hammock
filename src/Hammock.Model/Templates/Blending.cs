namespace Hammock.Model.Templates;

/// <summary>
/// How a layer mixes with what is beneath it (ADR 0051): the modes PDF and Illustrator share, in Illustrator's order.
/// </summary>
public enum LayerBlend
{
    Normal,

    Darken,
    Multiply,
    ColourBurn,

    Lighten,
    Screen,
    ColourDodge,

    Overlay,
    SoftLight,
    HardLight,

    Difference,
    Exclusion,

    Hue,
    Saturation,
    Colour,
    Luminosity,
}

/// <summary>How a picture is drawn larger than its own pixels.</summary>
public enum PictureScaling
{
    /// <summary>Between its pixels, as photographs and paintings want.</summary>
    Smooth,

    /// <summary>Each pixel a hard-edged square, as pixel art wants.</summary>
    Pixels,
}

/// <summary>The outline of any layer that can have one: a shape's stroke, or the line around a text's letters.</summary>
public static class LayerOutline
{
    /// <summary>Whether a layer of this kind can have an outline, even if it has none now.</summary>
    public static bool IsPossibleOn(Layer? layer) => layer is ShapeLayer or TextLayer;

    public static Stroke? Of(Layer? layer) => layer switch
    {
        ShapeLayer s => s.Stroke,
        TextLayer t => t.Stroke,
        _ => null,
    };

    /// <summary><paramref name="layer"/> with <paramref name="stroke"/>; a layer that can't have one stays as it is.</summary>
    public static Layer With(Layer layer, Stroke? stroke) => layer switch
    {
        ShapeLayer s => s with { Stroke = stroke },
        TextLayer t => t with { Stroke = stroke },
        _ => layer,
    };
}
