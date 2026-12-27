using Hammock.Model.Templates;

namespace Hammock.Evaluation.Looks;

/// <summary>A colour between two others, without changing what kind of colour they are.</summary>
public static class ColourMix
{
    /// <summary>
    /// The colour <paramref name="t"/> of the way (0 to 1) from <paramref name="a"/> to <paramref name="b"/>; null when
    /// one is ink and the other screen colour, which only their ends can be.
    /// </summary>
    public static Colour? Between(Colour a, Colour b, double t)
    {
        static byte Byte(byte x, byte y, double t) => (byte)Math.Round(x + ((y - x) * t));
        static decimal Ink(decimal x, decimal y, double t) => Math.Round(x + ((y - x) * (decimal)t), 1);
        return (a, b) switch
        {
            (RgbColour x, RgbColour y) when x.Space == y.Space => new RgbColour(Byte(x.R, y.R, t), Byte(x.G, y.G, t), Byte(x.B, y.B, t), x.Space),
            (CmykColour x, CmykColour y) => new CmykColour(Ink(x.C, y.C, t), Ink(x.M, y.M, t), Ink(x.Y, y.Y, t), Ink(x.K, y.K, t)),
            _ when t <= 0 => a,
            _ when t >= 1 => b,
            _ => null,
        };
    }
}
