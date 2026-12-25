namespace Hammock.Model.Templates;

/// <summary>A property of a layer that can take its value from a card's field (ADR 0025).</summary>
public enum BoundProperty
{
    /// <summary>The layer's opacity, from a number field in % (0–100).</summary>
    Opacity,

    /// <summary>A shape's fill, from a field naming a colour: a swatch's name, "#RRGGBB" or four CMYK inks.</summary>
    Fill,

    /// <summary>The colour of a shape's outline, read as <see cref="Fill"/>.</summary>
    StrokeColour,

    /// <summary>A text frame's text colour, read as <see cref="Fill"/>.</summary>
    TextColour,
}

/// <summary>
/// Connects a property of one layer to a card's field, e.g. the background's fill from the Colour field. Where a
/// card's value can't be used (an empty field, a word that names no colour), the layer keeps its own value from
/// the template. Variant rules apply after bindings, so a rule's change wins over a binding of the same property.
/// </summary>
public sealed record Binding(LayerId Layer, BoundProperty Property, FieldId Field)
{
    /// <summary>The properties a layer of this kind can bind, in the order the designer lists them.</summary>
    public static IReadOnlyList<BoundProperty> PropertiesOf(Layer layer)
    {
        ArgumentNullException.ThrowIfNull(layer);
        return layer switch
        {
            ShapeLayer => [BoundProperty.Opacity, BoundProperty.Fill, BoundProperty.StrokeColour],
            TextLayer => [BoundProperty.Opacity, BoundProperty.TextColour, BoundProperty.StrokeColour],
            _ => [BoundProperty.Opacity],
        };
    }

    /// <summary>Whether a field of this type can give <paramref name="property"/> a value.</summary>
    public static bool Accepts(BoundProperty property, FieldType type) => property switch
    {
        BoundProperty.Opacity => type == FieldType.Number,
        BoundProperty.Fill or BoundProperty.StrokeColour or BoundProperty.TextColour => type is FieldType.Text or FieldType.Choice,
        _ => false,
    };
}

/// <summary>
/// "Show only when …": the layer (or folder, with everything in it) is drawn only on cards matching <see cref="When"/>,
/// e.g. the rarity gem only when Rarity is Rare (ADR 0027). It works with the layer's own eye: a layer hidden in the
/// layers panel stays hidden. Variant rules apply after it, so a rule can still show or hide the layer.
/// </summary>
public sealed record ShowCondition(LayerId Layer, Condition When);
