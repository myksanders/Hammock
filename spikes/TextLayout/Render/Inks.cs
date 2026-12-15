using SkiaSharp;

namespace Hammock.Spikes.TextLayout.Render;

/// <summary>
/// A colour *with its colour space*. The display list keeps the designer's intent: a CMYK swatch stays
/// CMYK all the way to the PDF, an sRGB colour is converted through the output profile, and a spot ink
/// (foil, spot UV, white) becomes its own separation plate.
/// </summary>
public abstract record Ink;

/// <summary>sRGB colour, 0–255 per channel.</summary>
public sealed record RgbInk(byte R, byte G, byte B) : Ink;

/// <summary>Process colour, 0–1 per channel (shown to designers as 0–100%).</summary>
public sealed record CmykInk(float C, float M, float Y, float K) : Ink
{
    public static CmykInk Black { get; } = new(0, 0, 0, 1);
    public static CmykInk Paper { get; } = new(0, 0, 0, 0);

    public CmykInk Tint(float amount) => new(C * amount, M * amount, Y * amount, K * amount);
}

/// <summary>A named spot ink with a CMYK stand-in for previews. Finishes such as foil overprint.</summary>
public sealed record SpotInk(string Name, CmykInk Alternate, float Tint = 1, bool Overprint = true) : Ink;

/// <summary>Turns inks into screen colours. The print spike supplies an ICC-based soft-proof version.</summary>
public interface IInkConverter
{
    SKColor ToScreen(Ink ink);
}

/// <summary>A naive converter for quick previews when no colour profile is loaded.</summary>
public sealed class NaiveInkConverter : IInkConverter
{
    public static NaiveInkConverter Instance { get; } = new();

    public SKColor ToScreen(Ink ink) => ink switch
    {
        RgbInk r => new SKColor(r.R, r.G, r.B),
        CmykInk c => new SKColor(Byte((1 - c.C) * (1 - c.K)), Byte((1 - c.M) * (1 - c.K)), Byte((1 - c.Y) * (1 - c.K))),
        SpotInk s => ToScreen(s.Alternate.Tint(s.Tint)),
        _ => throw new NotSupportedException(ink.GetType().Name),
    };

    private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);
}
