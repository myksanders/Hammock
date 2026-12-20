using System.Globalization;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>
/// Colours as people type them in the designer: "#FF8800" for RGB, four numbers ("0 20 80 10") for CMYK
/// inks in %, or a swatch's name.
/// </summary>
public static class ColourText
{
    /// <summary>The colour as text: a swatch's name, "#RRGGBB", or the four CMYK inks.</summary>
    public static string Format(Colour colour, Project project, IFormatProvider culture)
    {
        ArgumentNullException.ThrowIfNull(colour);
        ArgumentNullException.ThrowIfNull(project);
        return colour switch
        {
            SwatchColour s => project.FindSwatch(s.Swatch)?.Name ?? "",
            RgbColour rgb => rgb.Hex,
            CmykColour c => string.Join(' ', new[] { c.C, c.M, c.Y, c.K }.Select(v => v.ToString("0.##", culture))),
            _ => "",
        };
    }

    /// <summary>
    /// Reads typed text as a colour. An RGB colour keeps <paramref name="space"/> (the space of the colour being
    /// edited). Returns false for text that is none of the three forms, or inks outside 0–100.
    /// </summary>
    public static bool TryParse(string? text, Project project, IFormatProvider culture, RgbSpace space, out Colour colour)
    {
        ArgumentNullException.ThrowIfNull(project);
        return ColourNames.TryParse(text, project.Swatches, culture, space, out colour);
    }
}
