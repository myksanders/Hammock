using System.Text;

namespace Hammock.ColourManagement;

/// <summary>Why a file can't be used as a print profile.</summary>
public enum ProfileProblem
{
    /// <summary>It isn't an ICC profile at all, or it is damaged.</summary>
    NotAProfile,

    /// <summary>It is a profile, but not for CMYK (an RGB or grey one, say).</summary>
    NotCmyk,

    /// <summary>It is CMYK, but describes something other than a press or printer (a device link or a colour space).</summary>
    NotForPrinting,
}

/// <summary>A file that can't be used as a print profile, and why.</summary>
public sealed class ProfileException(ProfileProblem problem)
    : Exception($"Not a CMYK print profile: {problem}.")
{
    public ProfileProblem Problem { get; } = problem;
}

/// <summary>
/// A CMYK print profile (decision W: the user chooses the file, as their printer gives it or ECI publishes it) and the
/// conversions Hammock prints with (ADR 0007): RGB colours relative colorimetric, pictures perceptual, both with black
/// point compensation; CMYK back to sRGB for the screen. Conversions are safe to use from several threads.
/// </summary>
public sealed unsafe class OutputProfile : IDisposable
{
    private readonly IntPtr _profile;
    private readonly IntPtr _srgb;
    private readonly IntPtr _adobeRgb;
    private readonly IntPtr _srgbToCmyk;
    private readonly IntPtr _adobeToCmyk;
    private readonly IntPtr _picturesToCmyk;
    private readonly IntPtr _cmykToSrgb;
    private readonly IntPtr _cmykToSrgb8;

    private OutputProfile(byte[] bytes, IntPtr profile)
    {
        Bytes = bytes;
        _profile = profile;
        Description = Info(profile);
        _srgb = Lcms.cmsCreate_sRGBProfile();
        _adobeRgb = AdobeRgb();
        const uint bpc = Lcms.FlagBlackPointCompensation;
        _srgbToCmyk = Lcms.cmsCreateTransform(_srgb, Lcms.TypeRgbDouble, profile, Lcms.TypeCmykDouble, Lcms.IntentRelativeColorimetric, bpc);
        _adobeToCmyk = Lcms.cmsCreateTransform(_adobeRgb, Lcms.TypeRgbDouble, profile, Lcms.TypeCmykDouble, Lcms.IntentRelativeColorimetric, bpc);
        _picturesToCmyk = Lcms.cmsCreateTransform(_srgb, Lcms.TypeRgb8, profile, Lcms.TypeCmyk8, Lcms.IntentPerceptual, bpc);
        _cmykToSrgb = Lcms.cmsCreateTransform(profile, Lcms.TypeCmykDouble, _srgb, Lcms.TypeRgbDouble, Lcms.IntentRelativeColorimetric, bpc);
        _cmykToSrgb8 = Lcms.cmsCreateTransform(profile, Lcms.TypeCmyk8, _srgb, Lcms.TypeRgb8, Lcms.IntentRelativeColorimetric, bpc);
        if (_srgbToCmyk == IntPtr.Zero || _adobeToCmyk == IntPtr.Zero || _picturesToCmyk == IntPtr.Zero || _cmykToSrgb == IntPtr.Zero || _cmykToSrgb8 == IntPtr.Zero)
        {
            Dispose();
            throw new ProfileException(ProfileProblem.NotAProfile);
        }
    }

    /// <summary>The profile file's bytes, embedded as is in every PDF made with it.</summary>
    public byte[] Bytes { get; }

    /// <summary>The name the profile gives itself, like "PSO Coated v3".</summary>
    public string Description { get; }

    /// <summary>Reads a print profile, refusing anything that isn't a CMYK output profile.</summary>
    public static OutputProfile Load(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        IntPtr profile;
        fixed (byte* p = bytes)
        {
            profile = bytes.Length < 132 ? IntPtr.Zero : Lcms.cmsOpenProfileFromMem(p, (uint)bytes.Length);
        }

        if (profile == IntPtr.Zero)
        {
            throw new ProfileException(ProfileProblem.NotAProfile);
        }

        var problem = Lcms.cmsGetColorSpace(profile) != Lcms.SignatureCmyk ? ProfileProblem.NotCmyk
            : Lcms.cmsGetDeviceClass(profile) != Lcms.SignatureOutput ? ProfileProblem.NotForPrinting
            : (ProfileProblem?)null;
        if (problem is { } refused)
        {
            Lcms.cmsCloseProfile(profile);
            throw new ProfileException(refused);
        }

        return new OutputProfile([.. bytes], profile);
    }

    /// <summary>An sRGB colour (each 0–1) as inks (each 0–1).</summary>
    public Cmyk FromSrgb(double r, double g, double b) => ToCmyk(_srgbToCmyk, r, g, b);

    /// <summary>An Adobe RGB (1998) colour (each 0–1) as inks (each 0–1).</summary>
    public Cmyk FromAdobeRgb(double r, double g, double b) => ToCmyk(_adobeToCmyk, r, g, b);

    /// <summary>Inks (each 0–1) as they will look, in sRGB (each 0–1): for soft-proofing and checks.</summary>
    public (double R, double G, double B) ToSrgb(Cmyk ink)
    {
        var input = stackalloc double[] { ink.C * 100, ink.M * 100, ink.Y * 100, ink.K * 100 };
        var output = stackalloc double[3];
        Lcms.cmsDoTransform(_cmykToSrgb, input, output, 1);
        return (Math.Clamp(output[0], 0, 1), Math.Clamp(output[1], 0, 1), Math.Clamp(output[2], 0, 1));
    }

    /// <summary>A picture's sRGB pixels (3 bytes each) as CMYK pixels (4 bytes each), perceptually.</summary>
    public void PicturesToCmyk(ReadOnlySpan<byte> rgb, Span<byte> cmyk)
    {
        var count = rgb.Length / 3;
        if (rgb.Length % 3 != 0 || cmyk.Length != count * 4)
        {
            throw new ArgumentException("Pixels must be 3 bytes in, 4 bytes out.", nameof(cmyk));
        }

        fixed (byte* input = rgb)
        fixed (byte* output = cmyk)
        {
            Lcms.cmsDoTransform(_picturesToCmyk, input, output, (uint)count);
        }
    }

    /// <summary>
    /// A picture's sRGB pixels (3 bytes each) as they will print, back in sRGB: converted to CMYK as
    /// <see cref="PicturesToCmyk"/> does, then shown. For soft-proofing; <paramref name="rgb"/> may be <paramref name="proofed"/>.
    /// </summary>
    public void ProofPictures(ReadOnlySpan<byte> rgb, Span<byte> proofed)
    {
        if (rgb.Length % 3 != 0 || proofed.Length != rgb.Length)
        {
            throw new ArgumentException("Pixels must be 3 bytes each, as many out as in.", nameof(proofed));
        }

        // A row's worth at a time, so a big picture needs no CMYK copy of itself.
        const int Chunk = 4096;
        Span<byte> cmyk = stackalloc byte[Chunk * 4];
        for (var start = 0; start < rgb.Length; start += Chunk * 3)
        {
            var count = Math.Min(Chunk, (rgb.Length - start) / 3);
            fixed (byte* input = rgb[start..])
            fixed (byte* ink = cmyk)
            fixed (byte* output = proofed[start..])
            {
                Lcms.cmsDoTransform(_picturesToCmyk, input, ink, (uint)count);
                Lcms.cmsDoTransform(_cmykToSrgb8, ink, output, (uint)count);
            }
        }
    }

    /// <summary>Inks (4 bytes a pixel) as they will look, in sRGB (3 bytes a pixel).</summary>
    public void InksToSrgb(ReadOnlySpan<byte> cmyk, Span<byte> rgb)
    {
        var count = cmyk.Length / 4;
        if (cmyk.Length % 4 != 0 || rgb.Length != count * 3)
        {
            throw new ArgumentException("Pixels must be 4 bytes in, 3 bytes out.", nameof(rgb));
        }

        fixed (byte* input = cmyk)
        fixed (byte* output = rgb)
        {
            Lcms.cmsDoTransform(_cmykToSrgb8, input, output, (uint)count);
        }
    }

    public void Dispose()
    {
        foreach (var transform in new[] { _srgbToCmyk, _adobeToCmyk, _picturesToCmyk, _cmykToSrgb, _cmykToSrgb8 })
        {
            if (transform != IntPtr.Zero)
            {
                Lcms.cmsDeleteTransform(transform);
            }
        }

        foreach (var profile in new[] { _profile, _srgb, _adobeRgb })
        {
            if (profile != IntPtr.Zero)
            {
                Lcms.cmsCloseProfile(profile);
            }
        }
    }

    private static Cmyk ToCmyk(IntPtr transform, double r, double g, double b)
    {
        var input = stackalloc double[] { r, g, b };
        var output = stackalloc double[4];
        Lcms.cmsDoTransform(transform, input, output, 1);
        return new Cmyk(Ink(output[0]), Ink(output[1]), Ink(output[2]), Ink(output[3]));
    }

    private static double Ink(double percent) => Math.Clamp(percent / 100, 0, 1);

    // Adobe RGB (1998): D65 white, its primaries, and a pure power curve of 563/256.
    private static IntPtr AdobeRgb()
    {
        var white = stackalloc double[] { 0.3127, 0.3290, 1 };
        var primaries = stackalloc double[] { 0.64, 0.33, 1, 0.21, 0.71, 1, 0.15, 0.06, 1 };
        var gamma = Lcms.cmsBuildGamma(IntPtr.Zero, 563.0 / 256);
        var curves = stackalloc IntPtr[] { gamma, gamma, gamma };
        var profile = Lcms.cmsCreateRGBProfile(white, primaries, curves);
        Lcms.cmsFreeToneCurve(gamma);
        return profile;
    }

    private static string Info(IntPtr profile)
    {
        var language = stackalloc byte[] { (byte)'e', (byte)'n', 0 };
        var country = stackalloc byte[] { (byte)'U', (byte)'S', 0 };
        var size = Lcms.cmsGetProfileInfoASCII(profile, Lcms.InfoDescription, language, country, null, 0);
        if (size == 0)
        {
            return "";
        }

        var buffer = new byte[size];
        uint written;
        fixed (byte* p = buffer)
        {
            written = Lcms.cmsGetProfileInfoASCII(profile, Lcms.InfoDescription, language, country, p, size);
        }

        return Encoding.ASCII.GetString(buffer, 0, (int)Math.Min(written, size)).TrimEnd('\0').Trim();
    }
}

/// <summary>Amounts of cyan, magenta, yellow and black ink, each 0–1.</summary>
public readonly record struct Cmyk(double C, double M, double Y, double K);
