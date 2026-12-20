using System.Globalization;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Evaluation;

/// <summary>What a card's field gives a bound property.</summary>
public enum BoundOutcome
{
    /// <summary>The value is used.</summary>
    Used,

    /// <summary>The field is empty, so the layer keeps its own value (a visibility binding hides the layer instead).</summary>
    Empty,

    /// <summary>The field holds something the property can't use, e.g. a word that names no colour; the layer keeps its own value.</summary>
    NotUnderstood,
}

/// <summary>Reads bound properties from a card's fields, as ADR 0025 describes, and applies them to a template.</summary>
public static class BoundValues
{
    /// <summary>What <paramref name="card"/> gives <paramref name="binding"/>'s property, with the value when it is used.</summary>
    public static (BoundOutcome Outcome, object? Value) Read(Binding binding, Card card, IReadOnlyList<Swatch> swatches)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(swatches);
        var value = card.Get(binding.Field);
        if (binding.Property == BoundProperty.Visible)
        {
            // Visibility always has an answer: a value shows the layer, an empty field (or "no") hides it.
            return (value is null ? BoundOutcome.Empty : BoundOutcome.Used, value is not null and not YesNoValue { Value: false });
        }

        if (value is null)
        {
            return (BoundOutcome.Empty, null);
        }

        return binding.Property switch
        {
            BoundProperty.Opacity => value is NumberValue n
                ? (BoundOutcome.Used, Math.Clamp((double)n.Number / 100, 0, 1))
                : (BoundOutcome.NotUnderstood, null),
            _ => ColourNames.TryParse(Words(value), swatches, CultureInfo.InvariantCulture, RgbSpace.Srgb, out var colour)
                ? (BoundOutcome.Used, colour)
                : (BoundOutcome.NotUnderstood, null),
        };
    }

    /// <summary>
    /// The template with every binding applied for <paramref name="card"/>. A field naming a swatch gives that swatch,
    /// so the result may use swatches from <paramref name="swatches"/>.
    /// </summary>
    public static Template Apply(Template template, Card card, IReadOnlyList<Swatch> swatches)
    {
        ArgumentNullException.ThrowIfNull(template);
        var result = template;
        foreach (var binding in template.Bindings)
        {
            if (result.FindLayer(binding.Layer) is null || Read(binding, card, swatches) is not (BoundOutcome.Used or BoundOutcome.Empty, { } value))
            {
                continue;
            }

            result = result.UpdateLayer(binding.Layer, layer => (binding.Property, layer, value) switch
            {
                (BoundProperty.Visible, _, bool visible) => layer with { Visible = visible },
                (BoundProperty.Opacity, _, double opacity) => layer with { Opacity = opacity },
                (BoundProperty.Fill, ShapeLayer shape, Colour colour) => shape with { Fill = new SolidPaint(colour) },
                (BoundProperty.StrokeColour, ShapeLayer { Stroke: { } stroke } shape, Colour colour) => shape with { Stroke = stroke with { Paint = new SolidPaint(colour) } },
                (BoundProperty.TextColour, TextLayer text, Colour colour) => text with { Style = text.Style with { Colour = colour } },
                _ => layer,
            });
        }

        return result;
    }

    private static string Words(FieldValue value) => value switch
    {
        TextValue t => t.Text,
        ChoiceValue c => c.Choice,
        PlaceholderValue p => p.Text,
        _ => "",
    };
}
