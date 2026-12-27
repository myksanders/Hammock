using Hammock.ColourManagement;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;

namespace Hammock.Print;

/// <summary>
/// How much ink colours print with, all four inks added up in percent (ADR 0058), by the same conversion the PDF uses. A
/// translucent colour is counted for its own share. Pictures aren't counted: the profile keeps them within the ink its paper takes.
/// </summary>
public sealed class InkUse(OutputProfile profile)
{
    private readonly PrintColours _colours = new(profile ?? throw new ArgumentNullException(nameof(profile)));

    public double Of(Colour colour) => _colours.Of(colour).Components.Sum() * 100;

    /// <summary>The heaviest place in a paint: a blend between two stops never takes more ink than the heavier.</summary>
    public double Of(Paint? paint) => paint switch
    {
        SolidPaint s => Of(s.Colour),
        LinearGradient l => Of(l.Stops),
        RadialGradient r => Of(r.Stops),
        _ => 0,
    };

    public double Of(Stroke? stroke) => Of(stroke?.Paint);

    /// <summary>A text frame's letters and rules, and the line around them.</summary>
    public double Of(LaidOutText text, Stroke? stroke)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Pieces.Select(p => Of(p.Colour)).Append(Of(stroke)).Max();
    }

    /// <summary>The parts of a look that print in inks of their own: shapes and shadows of one colour. The rest prints as pictures.</summary>
    public double Of(Effect look)
    {
        ArgumentNullException.ThrowIfNull(look);
        var parts = EffectParts.Of(look);
        return parts.Under.Concat(parts.Over).Select(p => p switch
        {
            FillEffect f => Of(f.Colour) * f.Opacity,
            ShapeFillEffect s => Of(s.Colour) * s.Opacity,
            FillCopiesEffect c => c.Colours.Select(p => Of(p.Colour)).DefaultIfEmpty(0).Max() * c.Opacity,
            _ => 0,
        }).DefaultIfEmpty(0).Max();
    }

    private double Of(IEnumerable<GradientStop> stops) => stops.Select(s => Of(s.Colour) * s.Opacity).DefaultIfEmpty(0).Max();
}
