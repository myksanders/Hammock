using System.Globalization;

namespace Hammock.Model.Templates;

/// <summary>
/// A colour, always with its colour space (architecture §7). Nothing is converted until output, so a CMYK
/// black designed as 0/0/0/100 prints as exactly that.
/// </summary>
public abstract record Colour;

/// <summary>The RGB spaces a colour can be defined in.</summary>
public enum RgbSpace
{
    /// <summary>The web and screen standard; the default.</summary>
    Srgb,

    /// <summary>Adobe RGB (1998), a wider space some artists work in.</summary>
    AdobeRgb,
}

/// <summary>An RGB colour, 0–255 per channel, in <see cref="Space"/>.</summary>
public sealed record RgbColour(byte R, byte G, byte B, RgbSpace Space = RgbSpace.Srgb) : Colour
{
    public static RgbColour Black { get; } = new(0, 0, 0);

    public static RgbColour White { get; } = new(255, 255, 255);

    /// <summary>"#RRGGBB" (or "RRGGBB"), as designers write colours.</summary>
    public static RgbColour FromHex(string hex, RgbSpace space = RgbSpace.Srgb) =>
        TryFromHex(hex, space, out var colour) ? colour : throw new FormatException($"\"{hex}\" isn't a colour like #FF8800.");

    public static bool TryFromHex(string? hex, RgbSpace space, out RgbColour colour)
    {
        colour = Black;
        var digits = hex?.StartsWith('#') == true ? hex[1..] : hex;
        if (digits is not { Length: 6 } || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
        {
            return false;
        }

        colour = new RgbColour((byte)(value >> 16), (byte)(value >> 8), (byte)value, space);
        return true;
    }

    /// <summary>"#RRGGBB" in capitals.</summary>
    public string Hex => string.Create(CultureInfo.InvariantCulture, $"#{R:X2}{G:X2}{B:X2}");
}

/// <summary>
/// A process colour: cyan, magenta, yellow and black ink, each 0–100 %. Its profile is the output profile
/// it is printed with (Phase 4); until then the screen shows it through a simple uncalibrated conversion.
/// </summary>
public sealed record CmykColour(decimal C, decimal M, decimal Y, decimal K) : Colour
{
    public bool IsValid => InRange(C) && InRange(M) && InRange(Y) && InRange(K);

    private static bool InRange(decimal ink) => ink is >= 0 and <= 100;
}

/// <summary>
/// A colour taken from one of the project's swatches, as Illustrator's global swatches: change the swatch and
/// every layer that uses it changes. It is resolved to the swatch's colour when a card is drawn.
/// </summary>
public sealed record SwatchColour(SwatchId Swatch) : Colour;

/// <summary>
/// A named colour the project's templates share, so a frame's colours are defined once (Phase 2, step 4).
/// <see cref="Colour"/> is a plain RGB or CMYK colour, never another swatch.
/// </summary>
public sealed record Swatch(SwatchId Id, string Name, Colour Colour)
{
    public static Swatch Create(string name, Colour colour) => new(SwatchId.New(), name, colour);
}
