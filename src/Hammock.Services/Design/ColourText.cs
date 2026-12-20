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
        colour = RgbColour.Black;
        var trimmed = text?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            return false;
        }

        if (project.Swatches.FirstOrDefault(s => string.Equals(s.Name, trimmed, StringComparison.OrdinalIgnoreCase)) is { } swatch)
        {
            colour = new SwatchColour(swatch.Id);
            return true;
        }

        if (trimmed.StartsWith('#'))
        {
            var ok = RgbColour.TryFromHex(trimmed, space, out var rgb);
            colour = rgb;
            return ok;
        }

        // Inks are separated by spaces, or by semicolons where a comma is the decimal mark.
        var separators = culture is CultureInfo { NumberFormat.NumberDecimalSeparator: "," } ? new[] { ' ', ';', '/' } : [' ', ',', ';', '/'];
        var parts = trimmed.Split(separators, StringSplitOptions.RemoveEmptyEntries);
        var inks = new decimal[4];
        if (parts.Length != 4)
        {
            return false;
        }

        for (var i = 0; i < 4; i++)
        {
            if (!decimal.TryParse(parts[i].TrimEnd('%'), NumberStyles.Number, culture, out inks[i]) || inks[i] is < 0 or > 100)
            {
                return false;
            }
        }

        colour = new CmykColour(inks[0], inks[1], inks[2], inks[3]);
        return true;
    }
}
