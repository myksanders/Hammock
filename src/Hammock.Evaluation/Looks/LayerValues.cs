using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Looks;

/// <summary>
/// The layer's own properties as values a look can use (ADR 0050): a text's font, size and colour, a shape's fill and
/// outline. They are read from the layer as it is on the card, after its bindings and variant rules, never copied into
/// the graph: change the layer and everything wired to it follows.
/// </summary>
public static class LayerValues
{
    public const string Font = "Font";
    public const string Style = "Style";
    public const string Size = "Size";
    public const string Colour = "Colour";
    public const string Fill = "Fill";
    public const string OutlineColour = "Outline colour";
    public const string OutlineWidth = "Outline width";
    public const string CornerRadius = "Corner radius";
    public const string Width = "Width";
    public const string Height = "Height";

    /// <summary>Every value a layer of some kind has, with its type, in the order the layer node lists them.</summary>
    public static IReadOnlyList<(string Name, PortType Type)> All { get; } =
    [
        (Font, PortType.Text),
        (Style, PortType.Text),
        (Size, PortType.Length),
        (Colour, PortType.Colour),
        (Fill, PortType.Colour),
        (OutlineColour, PortType.Colour),
        (OutlineWidth, PortType.Length),
        (CornerRadius, PortType.Length),
        (Width, PortType.Length),
        (Height, PortType.Length),
    ];

    /// <summary>Whether <paramref name="layer"/> is of a kind that has the value, even if it has none now (no fill).</summary>
    public static bool Has(Layer layer, string name)
    {
        ArgumentNullException.ThrowIfNull(layer);
        return name switch
        {
            Font or Style or Size or Colour => layer is TextLayer,
            Fill => layer is ShapeLayer,
            OutlineColour or OutlineWidth => LayerOutline.IsPossibleOn(layer),
            CornerRadius => layer is RectangleLayer,
            Width or Height => layer is not GroupLayer,
            _ => false,
        };
    }

    /// <summary>
    /// The value <paramref name="layer"/> has now; null when it has none: no fill, or a gradient, which isn't one colour.
    /// A text's are its first paragraph's.
    /// </summary>
    public static Flow? Of(Layer? layer, string name) => (layer, name) switch
    {
        (null, _) => null,
        (TextLayer t, Font) => First(t) is { } s ? new TextFlow(s.FontFamily) : null,
        (TextLayer t, Style) => First(t) is { } s ? new TextFlow(StyleName(s.Weight, s.Italic)) : null,
        (TextLayer t, Size) => First(t) is { } s ? new LengthFlow(s.Size) : null,
        (TextLayer t, Colour) => First(t) is { } s ? new ColourFlow(s.Colour) : null,
        (ShapeLayer { Fill: SolidPaint p }, Fill) => new ColourFlow(p.Colour),
        (_, OutlineColour) => LayerOutline.Of(layer)?.Paint is SolidPaint p ? new ColourFlow(p.Colour) : null,
        (_, OutlineWidth) when LayerOutline.IsPossibleOn(layer) => new LengthFlow(LayerOutline.Of(layer)?.Width ?? Length.Zero),
        (RectangleLayer r, CornerRadius) => new LengthFlow(r.CornerRadius),
        (not GroupLayer, Width) => new LengthFlow(Length.Point((decimal)LayerGeometry.LocalBounds(layer).Width)),
        (not GroupLayer, Height) => new LengthFlow(Length.Point((decimal)LayerGeometry.LocalBounds(layer).Height)),
        _ => null,
    };

    private static TextStyle? First(TextLayer text) => text.Paragraphs.Count > 0 ? text.Paragraphs[0].Style : null;

    // In English whatever the app's language, as graphs keep every name: a look that compares it works for everyone.
    private static string StyleName(int weight, bool italic)
    {
        var name = weight switch
        {
            < 150 => "Thin",
            < 250 => "Extra Light",
            < 350 => "Light",
            < 450 => "Regular",
            < 550 => "Medium",
            < 650 => "Semibold",
            < 750 => "Bold",
            < 850 => "Extra Bold",
            _ => "Black",
        };
        return !italic ? name : name == "Regular" ? "Italic" : name + " Italic";
    }
}
