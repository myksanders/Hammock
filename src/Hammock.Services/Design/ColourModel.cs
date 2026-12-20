using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>A colour as hue (0–360°), saturation and brightness (0–1), as a colour picker's square and strip show it.</summary>
public readonly record struct Hsb(double Hue, double Saturation, double Brightness);

/// <summary>
/// The arithmetic behind the colour picker (ADR 0027): RGB to and from hue, saturation and brightness, and RGB to and
/// from CMYK inks by the same simple formula the screen shows CMYK with until Phase 4's colour management. The picker
/// works in the numbers of the colour's own space, so an Adobe RGB colour stays Adobe RGB.
/// </summary>
public static class ColourModel
{
    public static Hsb ToHsb(RgbColour colour)
    {
        ArgumentNullException.ThrowIfNull(colour);
        double r = colour.R / 255.0, g = colour.G / 255.0, b = colour.B / 255.0;
        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var range = max - min;
        var hue = range == 0 ? 0
            : max == r ? 60 * (((g - b) / range) % 6)
            : max == g ? 60 * (((b - r) / range) + 2)
            : 60 * (((r - g) / range) + 4);
        return new Hsb(hue < 0 ? hue + 360 : hue, max == 0 ? 0 : range / max, max);
    }

    public static RgbColour ToRgb(Hsb hsb, RgbSpace space = RgbSpace.Srgb)
    {
        var hue = ((hsb.Hue % 360) + 360) % 360;
        var s = Math.Clamp(hsb.Saturation, 0, 1);
        var v = Math.Clamp(hsb.Brightness, 0, 1);
        var chroma = v * s;
        var x = chroma * (1 - Math.Abs((hue / 60 % 2) - 1));
        var m = v - chroma;
        var (r, g, b) = (int)(hue / 60) switch
        {
            0 => (chroma, x, 0.0),
            1 => (x, chroma, 0.0),
            2 => (0.0, chroma, x),
            3 => (0.0, x, chroma),
            4 => (x, 0.0, chroma),
            _ => (chroma, 0.0, x),
        };
        return new RgbColour(Byte(r + m), Byte(g + m), Byte(b + m), space);
    }

    /// <summary>The inks that show as this RGB colour on screen, in whole percent, black taking the shared darkness.</summary>
    public static CmykColour ToCmyk(RgbColour colour)
    {
        ArgumentNullException.ThrowIfNull(colour);
        double r = colour.R / 255.0, g = colour.G / 255.0, b = colour.B / 255.0;
        var k = 1 - Math.Max(r, Math.Max(g, b));
        if (k >= 1)
        {
            return new CmykColour(0, 0, 0, 100);
        }

        decimal Ink(double channel) => Math.Round((decimal)((1 - channel - k) / (1 - k) * 100), MidpointRounding.AwayFromZero);
        return new CmykColour(Ink(r), Ink(g), Ink(b), Math.Round((decimal)(k * 100), MidpointRounding.AwayFromZero));
    }

    /// <summary>How the inks show on screen, as RGB.</summary>
    public static RgbColour ToRgb(CmykColour colour)
    {
        ArgumentNullException.ThrowIfNull(colour);
        var k = 1 - (double)(colour.K / 100);
        byte Channel(decimal ink) => Byte((1 - (double)(ink / 100)) * k);
        return new RgbColour(Channel(colour.C), Channel(colour.M), Channel(colour.Y));
    }

    private static byte Byte(double unit) => (byte)Math.Round(Math.Clamp(unit, 0, 1) * 255, MidpointRounding.AwayFromZero);
}
