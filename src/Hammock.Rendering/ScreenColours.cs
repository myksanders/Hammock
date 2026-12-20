using Hammock.Model.Templates;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Colours as sRGB for the screen and images. Adobe RGB is converted exactly; CMYK uses a simple formula
/// until Phase 4's colour management converts it through the output profile (ADR 0007).
/// </summary>
public static class ScreenColours
{
    // Adobe RGB (1998) to sRGB, both D65, in linear light: M(sRGB←XYZ) · M(XYZ←Adobe RGB).
    private static readonly double[,] AdobeToSrgb =
    {
        { 1.39836, -0.39836, 0.00000 },
        { 0.00000, 1.00000, 0.00000 },
        { 0.00000, -0.04293, 1.04293 },
    };

    public static SKColorF ToSrgb(Colour colour, double opacity = 1)
    {
        ArgumentNullException.ThrowIfNull(colour);
        var alpha = (float)Math.Clamp(opacity, 0, 1);
        return colour switch
        {
            RgbColour { Space: RgbSpace.Srgb } c => new SKColorF(c.R / 255f, c.G / 255f, c.B / 255f, alpha),
            RgbColour { Space: RgbSpace.AdobeRgb } c => FromAdobeRgb(c, alpha),
            CmykColour c => FromCmyk(c, alpha),
            _ => throw new NotSupportedException($"No screen colour for {colour.GetType().Name}."),
        };
    }

    private static SKColorF FromAdobeRgb(RgbColour c, float alpha)
    {
        // Adobe RGB's transfer curve is a pure power of 563/256.
        double Linear(byte v) => Math.Pow(v / 255.0, 563.0 / 256.0);
        double[] rgb = [Linear(c.R), Linear(c.G), Linear(c.B)];
        var srgb = new float[3];
        for (var i = 0; i < 3; i++)
        {
            var v = (AdobeToSrgb[i, 0] * rgb[0]) + (AdobeToSrgb[i, 1] * rgb[1]) + (AdobeToSrgb[i, 2] * rgb[2]);
            srgb[i] = (float)Encode(Math.Clamp(v, 0, 1));
        }

        return new SKColorF(srgb[0], srgb[1], srgb[2], alpha);
    }

    private static double Encode(double linear) =>
        linear <= 0.0031308 ? 12.92 * linear : (1.055 * Math.Pow(linear, 1 / 2.4)) - 0.055;

    private static SKColorF FromCmyk(CmykColour c, float alpha)
    {
        var k = 1 - (double)(c.K / 100);
        float Channel(decimal ink) => (float)((1 - (double)(ink / 100)) * k);
        return new SKColorF(Channel(c.C), Channel(c.M), Channel(c.Y), alpha);
    }
}
