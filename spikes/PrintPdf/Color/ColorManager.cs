using Hammock.Spikes.TextLayout.Render;
using SkiaSharp;

namespace Hammock.Spikes.PrintPdf.Color;

/// <summary>How each kind of content is converted to the output's CMYK.</summary>
public sealed record ColorPolicy
{
    /// <summary>Vector colours: relative colorimetric + black point compensation (keeps brand colours accurate).</summary>
    public uint VectorIntent { get; init; } = Lcms.IntentRelativeColorimetric;

    /// <summary>Images: perceptual (keeps gradation in out-of-gamut areas of artwork).</summary>
    public uint ImageIntent { get; init; } = Lcms.IntentPerceptual;

    /// <summary>Pure sRGB black becomes 100% K instead of a four-colour mix (sharp small text, no registration halos).</summary>
    public bool PureBlackToK { get; init; } = true;

    /// <summary>
    /// 100% K text and lines print on top of the colours beneath instead of knocking them out,
    /// so slight plate misregistration never shows a white halo (standard prepress practice).
    /// </summary>
    public bool OverprintPureBlack { get; init; } = true;
}

/// <summary>
/// ICC colour management for one output condition (a CMYK press profile).
/// Converts sRGB → CMYK for print, and CMYK → sRGB for soft-proofing on screen.
/// </summary>
public sealed unsafe class ColorManager : IInkConverter, IDisposable
{
    private readonly IntPtr _srgb;
    private readonly IntPtr _cmyk;
    private readonly IntPtr _rgbToCmykVector;
    private readonly IntPtr _rgbaToCmykImage;
    private readonly IntPtr _cmykToRgbProof;
    private readonly Dictionary<RgbInk, CmykInk> _cache = [];

    public ColorManager(string cmykProfilePath, string outputConditionIdentifier, ColorPolicy? policy = null)
    {
        Policy = policy ?? new ColorPolicy();
        ProfileBytes = File.ReadAllBytes(cmykProfilePath);
        OutputConditionIdentifier = outputConditionIdentifier;
        ProfileName = Path.GetFileNameWithoutExtension(cmykProfilePath);
        _srgb = Lcms.cmsCreate_sRGBProfile();
        fixed (byte* p = ProfileBytes)
        {
            _cmyk = Lcms.cmsOpenProfileFromMem(p, (uint)ProfileBytes.Length);
        }

        if (_cmyk == IntPtr.Zero)
        {
            throw new InvalidDataException($"Not a valid ICC profile: {cmykProfilePath}");
        }

        _rgbToCmykVector = Lcms.cmsCreateTransform(_srgb, Lcms.TypeRgbDbl, _cmyk, Lcms.TypeCmykDbl, Policy.VectorIntent, Lcms.FlagBlackPointCompensation);
        _rgbaToCmykImage = Lcms.cmsCreateTransform(_srgb, Lcms.TypeRgba8, _cmyk, Lcms.TypeCmyk8, Policy.ImageIntent, Lcms.FlagBlackPointCompensation);
        _cmykToRgbProof = Lcms.cmsCreateTransform(_cmyk, Lcms.TypeCmykDbl, _srgb, Lcms.TypeRgbDbl, Lcms.IntentRelativeColorimetric, Lcms.FlagBlackPointCompensation);
    }

    public ColorPolicy Policy { get; }
    public byte[] ProfileBytes { get; }
    public string OutputConditionIdentifier { get; }
    public string ProfileName { get; }

    /// <summary>Resolves any ink to output CMYK (spot inks are handled separately by the PDF writer).</summary>
    public CmykInk ToCmyk(Ink ink) => ink switch
    {
        CmykInk c => c, // designer-specified CMYK passes through untouched
        RgbInk r => RgbToCmyk(r),
        SpotInk s => s.Alternate.Tint(s.Tint),
        _ => throw new NotSupportedException(ink.GetType().Name),
    };

    public CmykInk RgbToCmyk(RgbInk rgb)
    {
        if (Policy.PureBlackToK && rgb is { R: 0, G: 0, B: 0 })
        {
            return CmykInk.Black;
        }

        if (_cache.TryGetValue(rgb, out var cached))
        {
            return cached;
        }

        var input = stackalloc double[] { rgb.R / 255.0, rgb.G / 255.0, rgb.B / 255.0 };
        var output = stackalloc double[4];
        Lcms.cmsDoTransform(_rgbToCmykVector, input, output, 1);
        var result = new CmykInk((float)(output[0] / 100), (float)(output[1] / 100), (float)(output[2] / 100), (float)(output[3] / 100));
        _cache[rgb] = result;
        return result;
    }

    /// <summary>Converts premultiplied-free RGBA8 pixels to CMYK8, perceptual intent. Alpha is returned separately.</summary>
    public (byte[] Cmyk, byte[] Alpha) ImageToCmyk(SKBitmap rgba)
    {
        var count = rgba.Width * rgba.Height;
        var src = new byte[count * 4];
        for (var y = 0; y < rgba.Height; y++)
        {
            for (var x = 0; x < rgba.Width; x++)
            {
                var c = rgba.GetPixel(x, y);
                var i = (y * rgba.Width + x) * 4;
                src[i] = c.Red;
                src[i + 1] = c.Green;
                src[i + 2] = c.Blue;
                src[i + 3] = c.Alpha;
            }
        }

        var cmyk = new byte[count * 4];
        fixed (byte* s = src)
        fixed (byte* d = cmyk)
        {
            Lcms.cmsDoTransform(_rgbaToCmykImage, s, d, (uint)count);
        }

        var alpha = new byte[count];
        for (var i = 0; i < count; i++)
        {
            alpha[i] = src[i * 4 + 3];
        }

        return (cmyk, alpha);
    }

    /// <summary>Soft proof: how an ink will look once printed under this output condition.</summary>
    public SKColor ToScreen(Ink ink)
    {
        var c = ToCmyk(ink);
        var input = stackalloc double[] { c.C * 100.0, c.M * 100.0, c.Y * 100.0, c.K * 100.0 };
        var output = stackalloc double[3];
        Lcms.cmsDoTransform(_cmykToRgbProof, input, output, 1);
        return new SKColor(Byte(output[0]), Byte(output[1]), Byte(output[2]));
    }

    /// <summary>Soft-proofs a whole image: sRGB → CMYK (as printed) → sRGB (for the screen).</summary>
    public SKImage ProofImage(SKImage image)
    {
        using var bitmap = SKBitmap.FromImage(image);
        var (cmyk, alpha) = ImageToCmyk(bitmap);
        var count = bitmap.Width * bitmap.Height;
        var rgb = new double[count * 3];
        var cmykDbl = new double[count * 4];
        for (var i = 0; i < count * 4; i++)
        {
            cmykDbl[i] = cmyk[i] / 2.55;
        }

        fixed (double* s = cmykDbl)
        fixed (double* d = rgb)
        {
            Lcms.cmsDoTransform(_cmykToRgbProof, s, d, (uint)count);
        }

        var result = new SKBitmap(bitmap.Width, bitmap.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        for (var i = 0; i < count; i++)
        {
            result.SetPixel(i % bitmap.Width, i / bitmap.Width, new SKColor(Byte(rgb[i * 3]), Byte(rgb[i * 3 + 1]), Byte(rgb[i * 3 + 2]), alpha[i]));
        }

        return SKImage.FromBitmap(result);
    }

    private static byte Byte(double v) => (byte)Math.Clamp(Math.Round(v * 255), 0, 255);

    public void Dispose()
    {
        Lcms.cmsDeleteTransform(_rgbToCmykVector);
        Lcms.cmsDeleteTransform(_rgbaToCmykImage);
        Lcms.cmsDeleteTransform(_cmykToRgbProof);
        Lcms.cmsCloseProfile(_cmyk);
        Lcms.cmsCloseProfile(_srgb);
    }
}
