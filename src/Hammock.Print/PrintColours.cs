using Hammock.ColourManagement;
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
/// How a card's colours become PDF colours. CMYK passes through untouched, as the designer typed it (ADR 0007).
/// Without a print profile, sRGB stays sRGB and Adobe RGB is converted to sRGB exactly: an RGB PDF, for home
/// printers. With one (decision W), RGB goes through it into CMYK, relative colorimetric with black point
/// compensation, and pure RGB black prints as 100% black ink alone (ADR 0007).
/// </summary>
internal sealed class PrintColours(OutputProfile? profile)
{
    private readonly Dictionary<Colour, PdfColour> _known = [];

    /// <summary>The print profile, when everything prints in CMYK.</summary>
    public OutputProfile? Profile { get; } = profile;

    public bool IsCmyk => Profile is not null;

    public PdfColour Of(Colour colour)
    {
        ArgumentNullException.ThrowIfNull(colour);
        if (!_known.TryGetValue(colour, out var known))
        {
            known = Convert(colour);
            _known[colour] = known;
        }

        return known;
    }

    /// <summary>
    /// The colours of a gradient's stops, all in one space as a PDF shading needs: CMYK when printing in CMYK or when
    /// every stop is CMYK, otherwise sRGB.
    /// </summary>
    public IReadOnlyList<PdfColour> OfStops(IEnumerable<Colour> colours)
    {
        var list = colours.ToList();
        return IsCmyk || list.All(c => c is CmykColour) ? [.. list.Select(Of)] : [.. list.Select(c => c is CmykColour ? Srgb(c) : Of(c))];
    }

    /// <summary>Whether <paramref name="colour"/> is black ink alone, which prints over what's beneath it (ADR 0007).</summary>
    public bool IsPureBlack(PdfColour colour) =>
        IsCmyk && colour.Space == PdfSpace.Cmyk && colour.Components is [0, 0, 0, 1];

    private PdfColour Convert(Colour colour)
    {
        if (colour is CmykColour c)
        {
            return new(PdfSpace.Cmyk, [Ink(c.C), Ink(c.M), Ink(c.Y), Ink(c.K)]);
        }

        if (colour is not RgbColour rgb)
        {
            throw new NotSupportedException($"No print colour for {colour.GetType().Name}: swatches are resolved when a card is drawn.");
        }

        if (Profile is null)
        {
            return rgb.Space == RgbSpace.Srgb ? new(PdfSpace.Rgb, [rgb.R / 255.0, rgb.G / 255.0, rgb.B / 255.0]) : Srgb(rgb);
        }

        if (rgb is { R: 0, G: 0, B: 0 })
        {
            return new(PdfSpace.Cmyk, [0, 0, 0, 1]);
        }

        var (r, g, b) = (rgb.R / 255.0, rgb.G / 255.0, rgb.B / 255.0);
        var ink = rgb.Space == RgbSpace.Srgb ? Profile.FromSrgb(r, g, b) : Profile.FromAdobeRgb(r, g, b);
        return new(PdfSpace.Cmyk, [Round(ink.C), Round(ink.M), Round(ink.Y), Round(ink.K)]);
    }

    private static PdfColour Srgb(Colour colour)
    {
        var s = ScreenColours.ToSrgb(colour);
        return new(PdfSpace.Rgb, [s.Red, s.Green, s.Blue]);
    }

    private static double Ink(decimal percent) => (double)(percent / 100);

    // Tenths of a percent of ink: finer than any press, and the same colour always writes the same numbers.
    private static double Round(double ink) => Math.Round(ink, 3);
}
