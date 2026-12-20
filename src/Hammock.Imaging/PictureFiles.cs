using Hammock.Rendering;
using ImageMagick;
using SkiaSharp;

namespace Hammock.Imaging;

/// <summary>
/// Reads picture files: their size and resolution from the header, and their pixels at the size they're needed.
/// PNG, JPEG and WebP are decoded by SkiaSharp, which is fast and honours their colour profiles; TIFF and PSD by
/// Magick.NET, which also turns CMYK into the RGB the screen shows (ADR 0022). A PSD is read as its flattened
/// image, the one Photoshop saves for other apps ("maximize compatibility").
/// </summary>
/// <remarks>
/// Every method reads the file afresh and holds no state, so any thread may call them; they are slow enough to
/// belong on a background thread. The kind of file is taken from its extension and Magick.NET is told it, so a
/// file can never make Magick.NET pick some other reader for itself.
/// </remarks>
public static class PictureFiles
{
    private static readonly Dictionary<string, MagickFormat> Formats = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = MagickFormat.Png,
        [".jpg"] = MagickFormat.Jpeg,
        [".jpeg"] = MagickFormat.Jpeg,
        [".webp"] = MagickFormat.WebP,
        [".tif"] = MagickFormat.Tiff,
        [".tiff"] = MagickFormat.Tiff,
        [".psd"] = MagickFormat.Psd,
    };

    /// <summary>The extensions of the files this reads, with their dot, in lower case.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [.. Formats.Keys];

    /// <summary>Whether <paramref name="path"/> names a kind of picture this reads.</summary>
    public static bool CanRead(string path) => Formats.ContainsKey(Path.GetExtension(path));

    /// <summary>The picture's size and resolution, read from its header.</summary>
    /// <exception cref="UnreadablePictureException">The file is missing, damaged, or not a picture this reads.</exception>
    public static PictureInfo Inspect(string path)
    {
        var format = FormatOf(path);
        try
        {
            var info = new MagickImageInfo(path, new MagickReadSettings { Format = format, FrameIndex = 0, FrameCount = 1 });
            var (width, height) = ((int)info.Width, (int)info.Height);
            if (Rotated(info.Orientation))
            {
                (width, height) = (height, width);
            }

            var ppi = PixelsPerInch(info.Density);
            return new PictureInfo(width, height, ppi ?? SourceImage.DefaultPixelsPerInch, ppi is not null, info.ColorSpace == ColorSpace.CMYK);
        }
        catch (MagickException e)
        {
            throw new UnreadablePictureException(path, e.Message, e);
        }
        catch (IOException e)
        {
            throw new UnreadablePictureException(path, e.Message, e);
        }
    }

    /// <summary>
    /// The picture's pixels, upright and in screen colours, shrunk to fit within <paramref name="maxSide"/> pixels
    /// on its longer side when it's bigger; never enlarged. The image's resolution shrinks with it, so it still
    /// prints at the picture's natural size.
    /// </summary>
    /// <exception cref="UnreadablePictureException">The file is missing, damaged, or not a picture this reads.</exception>
    public static SourceImage Read(string path, int maxSide)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSide, 1);
        var info = Inspect(path);
        var image = UsesSkia(FormatOf(path)) && !info.IsCmyk ? ReadWithSkia(path, maxSide) : ReadWithMagick(path, maxSide);
        return new SourceImage(image, info.PixelsPerInch * image.Width / info.PixelWidth);
    }

    private static MagickFormat FormatOf(string path) =>
        Formats.TryGetValue(Path.GetExtension(path), out var format)
            ? format
            : throw new UnreadablePictureException(path, "not a kind of picture Hammock reads");

    private static bool UsesSkia(MagickFormat format) => format is MagickFormat.Png or MagickFormat.Jpeg or MagickFormat.WebP;

    private static SKImage ReadWithSkia(string path, int maxSide)
    {
        using var codec = SKCodec.Create(path, out var result)
            ?? throw new UnreadablePictureException(path, result.ToString());
        var info = codec.Info.WithColorType(SKColorType.Rgba8888).WithAlphaType(codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        result = codec.GetPixels(info, bitmap.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            throw new UnreadablePictureException(path, result.ToString());
        }

        using var upright = Orient(bitmap, codec.EncodedOrigin);
        return Shrink(upright, maxSide);
    }

    private static SKImage ReadWithMagick(string path, int maxSide)
    {
        try
        {
            using var image = new MagickImage(path, new MagickReadSettings { Format = FormatOf(path), FrameIndex = 0, FrameCount = 1 });
            image.AutoOrient();
            ToScreenColours(image);
            if (Math.Max(image.Width, image.Height) > maxSide)
            {
                image.FilterType = FilterType.Mitchell;
                image.Resize(new MagickGeometry((uint)maxSide, (uint)maxSide));
            }

            using var pixels = image.GetPixelsUnsafe();
            var bytes = pixels.ToByteArray(PixelMapping.RGBA)
                ?? throw new UnreadablePictureException(path, "no pixels");
            var info = new SKImageInfo((int)image.Width, (int)image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
            return SKImage.FromPixelCopy(info, bytes) ?? throw new UnreadablePictureException(path, "no pixels");
        }
        catch (MagickException e)
        {
            throw new UnreadablePictureException(path, e.Message, e);
        }
    }

    /// <summary>
    /// Converts the pixels to sRGB, through the file's own profile when it has one (Adobe RGB, say). CMYK goes through the file's own profile, or through U.S. Web Coated (SWOP)
    /// when it has none, which is what Photoshop and Illustrator assume too.
    /// </summary>
    private static void ToScreenColours(MagickImage image)
    {
        var profile = image.GetColorProfile();
        if (image.ColorSpace == ColorSpace.CMYK)
        {
            if (profile is null)
            {
                image.TransformColorSpace(ColorProfiles.USWebCoatedSWOP, ColorProfiles.SRGB);
            }
            else
            {
                image.TransformColorSpace(ColorProfiles.SRGB);
            }
        }
        else if (profile is not null)
        {
            image.TransformColorSpace(ColorProfiles.SRGB);
        }

        if (image.ColorSpace != ColorSpace.sRGB)
        {
            image.ColorSpace = ColorSpace.sRGB;
        }
    }

    private static SKImage Shrink(SKBitmap bitmap, int maxSide)
    {
        var longer = Math.Max(bitmap.Width, bitmap.Height);
        if (longer <= maxSide)
        {
            return SKImage.FromBitmap(bitmap);
        }

        var ratio = (double)maxSide / longer;
        var size = new SKImageInfo(
            Math.Max(1, (int)Math.Round(bitmap.Width * ratio)),
            Math.Max(1, (int)Math.Round(bitmap.Height * ratio)),
            bitmap.ColorType, bitmap.AlphaType, bitmap.ColorSpace);
        using var smaller = new SKBitmap(size);
        bitmap.ScalePixels(smaller, new SKSamplingOptions(SKCubicResampler.Mitchell));
        return SKImage.FromBitmap(smaller);
    }

    /// <summary>The bitmap turned upright, as a camera's orientation tag asks.</summary>
    private static SKBitmap Orient(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft)
        {
            return bitmap.Copy();
        }

        var swaps = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var (w, h) = swaps ? (bitmap.Height, bitmap.Width) : (bitmap.Width, bitmap.Height);
        var upright = new SKBitmap(bitmap.Info.WithSize(w, h));
        using var canvas = new SKCanvas(upright);
        canvas.SetMatrix(OriginMatrix(origin, bitmap.Width, bitmap.Height));
        canvas.DrawBitmap(bitmap, 0, 0);
        return upright;
    }

    /// <summary>The transform that takes stored pixels to upright ones, for each EXIF orientation.</summary>
    private static SKMatrix OriginMatrix(SKEncodedOrigin origin, int w, int h) => origin switch
    {
        SKEncodedOrigin.TopRight => new SKMatrix(-1, 0, w, 0, 1, 0, 0, 0, 1),
        SKEncodedOrigin.BottomRight => new SKMatrix(-1, 0, w, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.BottomLeft => new SKMatrix(1, 0, 0, 0, -1, h, 0, 0, 1),
        SKEncodedOrigin.LeftTop => new SKMatrix(0, 1, 0, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightTop => new SKMatrix(0, -1, h, 1, 0, 0, 0, 0, 1),
        SKEncodedOrigin.RightBottom => new SKMatrix(0, -1, h, -1, 0, w, 0, 0, 1),
        SKEncodedOrigin.LeftBottom => new SKMatrix(0, 1, 0, -1, 0, w, 0, 0, 1),
        _ => SKMatrix.Identity,
    };

    private static bool Rotated(Orientation orientation) =>
        orientation is Orientation.LeftTop or Orientation.RightTop or Orientation.RightBottom or Orientation.LeftBottom;

    /// <summary>The density in pixels per inch, or null when the file gives none (or only an aspect ratio).</summary>
    private static double? PixelsPerInch(Density? density)
    {
        if (density is null || density.X <= 0)
        {
            return null;
        }

        return density.Units switch
        {
            DensityUnit.PixelsPerInch => density.X,
            DensityUnit.PixelsPerCentimeter => density.X * 2.54,
            _ => null,
        };
    }
}
