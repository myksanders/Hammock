using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using Hammock.ColourManagement;
using Hammock.Model.Templates;
using Hammock.Rendering;
using SkiaSharp;

namespace Hammock.App.Drawing;

/// <summary>
/// Soft-proofing (Phase 4, step 7): colours and pictures shown as a print profile will print them, by the same rules
/// as the PDF (<c>PrintColours</c>, ADR 0007). CMYK prints as typed; RGB goes through the profile, relative
/// colorimetric, except pure black, which prints as black ink alone; pictures go through it perceptually. What prints
/// is then shown in sRGB. Safe to use from several threads: thumbnails draw on worker threads.
/// </summary>
public sealed class ScreenProof : IColourProof, IInks, IDisposable
{
    private readonly OutputProfile _profile;
    private readonly ConcurrentDictionary<Colour, (float R, float G, float B)> _colours = new();
    private readonly ConditionalWeakTable<SourceImage, SourceImage> _pictures = [];
    private int _disposed;

    public ScreenProof(string name, OutputProfile profile)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(profile);
        Name = name;
        _profile = profile;
    }

    /// <summary>The profile's file name in the project, as the View menu lists it.</summary>
    public string Name { get; }

    public SKColorF Show(Colour colour, double opacity = 1)
    {
        ArgumentNullException.ThrowIfNull(colour);
        var (r, g, b) = _colours.GetOrAdd(colour, Convert);
        return new SKColorF(r, g, b, (float)Math.Clamp(opacity, 0, 1));
    }

    /// <summary><paramref name="picture"/> as it will print, worked out once and kept while the picture is.</summary>
    public SourceImage Picture(SourceImage picture)
    {
        ArgumentNullException.ThrowIfNull(picture);
        return _pictures.GetValue(picture, Proofed);
    }

    public (double C, double M, double Y, double K) InksOf(Colour colour)
    {
        ArgumentNullException.ThrowIfNull(colour);
        var ink = Ink(colour);
        return (ink.C, ink.M, ink.Y, ink.K);
    }

    public void PictureToInks(ReadOnlySpan<byte> rgb, Span<byte> cmyk) => _profile.PicturesToCmyk(rgb, cmyk);

    public void Show(ReadOnlySpan<byte> cmyk, Span<byte> rgb) => _profile.InksToSrgb(cmyk, rgb);

    private (float, float, float) Convert(Colour colour)
    {
        var (r, g, b) = _profile.ToSrgb(Ink(colour));
        return ((float)r, (float)g, (float)b);
    }

    private Cmyk Ink(Colour colour) => colour switch
    {
        CmykColour c => new Cmyk((double)(c.C / 100), (double)(c.M / 100), (double)(c.Y / 100), (double)(c.K / 100)),
        RgbColour { R: 0, G: 0, B: 0 } => new Cmyk(0, 0, 0, 1),
        RgbColour { Space: RgbSpace.AdobeRgb } c => _profile.FromAdobeRgb(c.R / 255.0, c.G / 255.0, c.B / 255.0),
        RgbColour c => _profile.FromSrgb(c.R / 255.0, c.G / 255.0, c.B / 255.0),
        _ => throw new NotSupportedException($"No proof colour for {colour.GetType().Name}."),
    };

    private SourceImage Proofed(SourceImage picture)
    {
        var source = picture.Image;
        var info = new SKImageInfo(source.Width, source.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
        using var bitmap = new SKBitmap(info);
        if (!source.ReadPixels(info, bitmap.GetPixels(), info.RowBytes, 0, 0))
        {
            return picture;
        }

        // Colour without its transparency through the profile, then the transparency back as it was.
        var pixels = bitmap.GetPixelSpan();
        var count = source.Width * source.Height;
        var rgb = new byte[count * 3];
        for (var i = 0; i < count; i++)
        {
            rgb[i * 3] = pixels[i * 4];
            rgb[(i * 3) + 1] = pixels[(i * 4) + 1];
            rgb[(i * 3) + 2] = pixels[(i * 4) + 2];
        }

        _profile.ProofPictures(rgb, rgb);
        for (var i = 0; i < count; i++)
        {
            pixels[i * 4] = rgb[i * 3];
            pixels[(i * 4) + 1] = rgb[(i * 3) + 1];
            pixels[(i * 4) + 2] = rgb[(i * 3) + 2];
        }

        bitmap.SetImmutable();
        return picture with { Image = SKImage.FromBitmap(bitmap) };
    }

    /// <summary>Frees the profile. Only once nothing draws with it any more: the project closing.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            _profile.Dispose();
        }
    }
}
