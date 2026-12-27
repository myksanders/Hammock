using Hammock.Model;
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

    /// <summary>
    /// The colour at <paramref name="place"/> (0 to 1) along a row of colours: mixed from the two either side of it, or the nearer of them where one is ink
    /// and the other screen colour. Before the first and after the last it is theirs.
    /// </summary>
    public static Colour Along(ValueList<PlacedColour> row, double place)
    {
        var next = row.TakeWhile(c => c.Place < place).Count();
        if (next == 0 || next == row.Count)
        {
            return row[Math.Min(next, row.Count - 1)].Colour;
        }

        var (before, after) = (row[next - 1], row[next]);
        var part = (place - before.Place) / (after.Place - before.Place);
        return Between(before.Colour, after.Colour, part) ?? (part < 0.5 ? before.Colour : after.Colour);
    }

    /// <summary>Whether two neighbours in the row are different kinds of colour, so that nothing between them can be mixed.</summary>
    public static bool CannotMix(ValueList<PlacedColour> row) =>
        row.Zip(row.Skip(1)).Any(p => (p.First.Colour, p.Second.Colour) is (RgbColour, CmykColour) or (CmykColour, RgbColour));
}
