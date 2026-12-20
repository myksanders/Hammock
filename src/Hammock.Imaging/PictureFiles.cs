using Hammock.Rendering;
using SkiaSharp;

namespace Hammock.Imaging;

/// <summary>
/// Reads picture files: their size and resolution from the header, and their pixels at the size they're needed.
/// PNG, JPEG and WebP are decoded by SkiaSharp, which honours their colour profiles; TIFF by LibTiff.NET; and the
/// flattened picture in a Photoshop file by Hammock itself (ADR 0022).
/// </summary>
/// <remarks>
/// Every method reads the file afresh and holds no state, so any thread may call them; they are slow enough to
/// belong on a background thread. The kind of file is taken from its extension.
/// </remarks>
public static class PictureFiles
{
    private enum Kind
    {
        Png,
        Jpeg,
        WebP,
        Tiff,
        Psd,
    }

    private static readonly Dictionary<string, Kind> Kinds = new(StringComparer.OrdinalIgnoreCase)
    {
        [".png"] = Kind.Png,
        [".jpg"] = Kind.Jpeg,
        [".jpeg"] = Kind.Jpeg,
        [".webp"] = Kind.WebP,
        [".tif"] = Kind.Tiff,
        [".tiff"] = Kind.Tiff,
        [".psd"] = Kind.Psd,
    };

    /// <summary>The extensions of the files this reads, with their dot, in lower case.</summary>
    public static IReadOnlyList<string> Extensions { get; } = [.. Kinds.Keys];

    /// <summary>Whether <paramref name="path"/> names a kind of picture this reads.</summary>
    public static bool CanRead(string path) => Kinds.ContainsKey(Path.GetExtension(path));

    /// <summary>The picture's size and resolution, read from its header.</summary>
    /// <exception cref="UnreadablePictureException">The file is missing, damaged, or not a picture this reads.</exception>
    public static PictureInfo Inspect(string path)
    {
        var kind = KindOf(path);
        return Guarded(path, () =>
        {
            var (width, height, ppi) = kind switch
            {
                Kind.Tiff => TiffFiles.Inspect(path),
                Kind.Psd => WithFile(path, PsdFile.Inspect),
                _ => InspectWithSkia(path, kind),
            };
            return new PictureInfo(width, height, ppi ?? SourceImage.DefaultPixelsPerInch, ppi is not null);
        });
    }

    /// <summary>
    /// The picture's pixels, upright and ready for the screen, shrunk to fit within <paramref name="maxSide"/>
    /// pixels on its longer side when it's bigger; never enlarged. The image's resolution shrinks with it, so it
    /// still prints at the picture's natural size.
    /// </summary>
    /// <exception cref="UnreadablePictureException">The file is missing, damaged, or not a picture this reads.</exception>
    public static SourceImage Read(string path, int maxSide)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxSide, 1);
        var info = Inspect(path);
        var kind = KindOf(path);
        return Guarded(path, () =>
        {
            using var bitmap = kind switch
            {
                Kind.Tiff => Bitmap(TiffFiles.Read(path), SKAlphaType.Premul),
                Kind.Psd => Bitmap(WithFile(path, PsdFile.Read), SKAlphaType.Unpremul),
                _ => ReadWithSkia(path),
            };
            var image = Shrink(bitmap, maxSide);
            return new SourceImage(image, info.PixelsPerInch * image.Width / info.PixelWidth);
        });
    }

    private static Kind KindOf(string path) =>
        Kinds.TryGetValue(Path.GetExtension(path), out var kind)
            ? kind
            : throw new UnreadablePictureException(path, "not a kind of picture Hammock reads");

    /// <summary>Runs a read, turning every way a file can be missing or wrong into one exception.</summary>
    private static T Guarded<T>(string path, Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException
            or OverflowException or IndexOutOfRangeException or ArgumentException)
        {
            throw new UnreadablePictureException(path, e.Message, e);
        }
    }

    private static T WithFile<T>(string path, Func<Stream, T> read)
    {
        using var stream = File.OpenRead(path);
        return read(stream);
    }

    private static (int, int, double?) InspectWithSkia(string path, Kind kind)
    {
        using var stream = File.OpenRead(path);
        using (var codec = SKCodec.Create(path) ?? throw new InvalidDataException("Not a picture SkiaSharp knows."))
        {
            var (width, height) = (codec.Info.Width, codec.Info.Height);
            if (Turned(codec.EncodedOrigin))
            {
                (width, height) = (height, width);
            }

            var ppi = kind switch
            {
                Kind.Png => Resolutions.Png(stream),
                Kind.Jpeg => Resolutions.Jpeg(stream),
                _ => null,
            };
            return (width, height, ppi);
        }
    }

    private static SKBitmap ReadWithSkia(string path)
    {
        using var codec = SKCodec.Create(path) ?? throw new InvalidDataException("Not a picture SkiaSharp knows.");
        var alpha = codec.Info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul;
        var info = codec.Info.WithColorType(SKColorType.Rgba8888).WithAlphaType(alpha);
        using var bitmap = new SKBitmap(info);
        var result = codec.GetPixels(info, bitmap.GetPixels());
        if (result is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
        {
            throw new InvalidDataException(result.ToString());
        }

        return Orient(bitmap, codec.EncodedOrigin);
    }

    private static SKBitmap Bitmap((int Width, int Height, byte[] Rgba) pixels, SKAlphaType alpha)
    {
        var info = new SKImageInfo(pixels.Width, pixels.Height, SKColorType.Rgba8888, alpha, SKColorSpace.CreateSrgb());
        var bitmap = new SKBitmap(info);
        System.Runtime.InteropServices.Marshal.Copy(pixels.Rgba, 0, bitmap.GetPixels(), pixels.Rgba.Length);
        return bitmap;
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
            bitmap.ColorType,
            bitmap.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul,
            bitmap.ColorSpace);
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

        var (w, h) = Turned(origin) ? (bitmap.Height, bitmap.Width) : (bitmap.Width, bitmap.Height);
        var upright = new SKBitmap(bitmap.Info.WithSize(w, h));
        using var canvas = new SKCanvas(upright);
        canvas.SetMatrix(OriginMatrix(origin, bitmap.Width, bitmap.Height));
        canvas.DrawBitmap(bitmap, 0, 0);
        return upright;
    }

    private static bool Turned(SKEncodedOrigin origin) =>
        origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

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
}
