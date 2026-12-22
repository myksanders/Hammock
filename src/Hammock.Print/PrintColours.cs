using Hammock.Model.Templates;
using Hammock.Rendering;
using static Hammock.Print.Pdf.PdfFile;

namespace Hammock.Print;

/// <summary>The device colour spaces a print PDF paints in.</summary>
internal enum PdfSpace
{
    Gray,
    Rgb,
    Cmyk,
}

/// <summary>A colour as PDF paints it: its space and components, each 0–1.</summary>
internal sealed record PdfColour(PdfSpace Space, double[] Components)
{
    public string Values => string.Join(' ', Components.Select(Num));

    public string FillOp => $"{Values} {Space switch { PdfSpace.Cmyk => "k", PdfSpace.Gray => "g", _ => "rg" }}";

    public string StrokeOp => $"{Values} {Space switch { PdfSpace.Cmyk => "K", PdfSpace.Gray => "G", _ => "RG" }}";

    public string SpaceName => Space switch { PdfSpace.Cmyk => "/DeviceCMYK", PdfSpace.Gray => "/DeviceGray", _ => "/DeviceRGB" };
}

/// <summary>
/// How a card's colours become PDF colours. CMYK passes through untouched, as the designer typed it (ADR 0007);
/// sRGB stays sRGB; Adobe RGB is converted to sRGB exactly. Converting through an output profile comes with the
/// print profiles (Phase 4, step 2).
/// </summary>
internal static class PrintColours
{
    public static PdfColour Of(Colour colour) => colour switch
    {
        CmykColour c => new(PdfSpace.Cmyk, [Ink(c.C), Ink(c.M), Ink(c.Y), Ink(c.K)]),
        RgbColour { Space: RgbSpace.Srgb } c => new(PdfSpace.Rgb, [c.R / 255.0, c.G / 255.0, c.B / 255.0]),
        RgbColour c => Srgb(c),
        _ => throw new NotSupportedException($"No print colour for {colour?.GetType().Name}: swatches are resolved when a card is drawn."),
    };

    /// <summary>
    /// The colours of a gradient's stops, all in one space as a PDF shading needs: CMYK when every stop is CMYK,
    /// otherwise sRGB.
    /// </summary>
    public static IReadOnlyList<PdfColour> OfStops(IEnumerable<Colour> colours)
    {
        var list = colours.ToList();
        return list.All(c => c is CmykColour) ? [.. list.Select(Of)] : [.. list.Select(c => c is CmykColour ? Srgb(c) : Of(c))];
    }

    private static PdfColour Srgb(Colour colour)
    {
        var s = ScreenColours.ToSrgb(colour);
        return new(PdfSpace.Rgb, [s.Red, s.Green, s.Blue]);
    }

    private static double Ink(decimal percent) => (double)(percent / 100);
}
