using System.Globalization;

namespace Hammock.Model.Templates;

/// <summary>
/// Colours written as words, as designers type them and as a card's field may hold them (ADR 0025): a swatch's
/// name, "#RRGGBB" for RGB, or four numbers ("0 20 80 10") for CMYK inks in %.
/// </summary>
public static class ColourNames
{
    /// <summary>
    /// Reads <paramref name="text"/> as a colour. A swatch's name (ignoring capitals) gives that swatch; an RGB colour
    /// gets <paramref name="space"/>. Returns false for text that is none of the three forms, or inks outside 0–100.
    /// </summary>
    public static bool TryParse(string? text, IReadOnlyList<Swatch> swatches, IFormatProvider culture, RgbSpace space, out Colour colour)
    {
        ArgumentNullException.ThrowIfNull(swatches);
        colour = RgbColour.Black;
        var trimmed = text?.Trim() ?? "";
        if (trimmed.Length == 0)
        {
            return false;
        }

        if (swatches.FirstOrDefault(s => string.Equals(s.Name, trimmed, StringComparison.OrdinalIgnoreCase)) is { } swatch)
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
