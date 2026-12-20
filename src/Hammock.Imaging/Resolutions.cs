using System.Buffers.Binary;

namespace Hammock.Imaging;

/// <summary>
/// The print resolution PNG and JPEG files state in their headers, which SkiaSharp doesn't report: PNG's pHYs
/// chunk, and JPEG's JFIF header or else its EXIF data, as Photoshop and cameras write them.
/// </summary>
internal static class Resolutions
{
    private const double MillimetresPerInch = 25.4;

    /// <summary>Pixels per inch from a PNG's pHYs chunk, or null when it gives none (or only an aspect ratio).</summary>
    public static double? Png(Stream stream)
    {
        Span<byte> head = stackalloc byte[8];
        if (stream.ReadAtLeast(head, 8, throwOnEndOfStream: false) < 8)
        {
            return null;
        }

        Span<byte> chunk = stackalloc byte[8];
        while (stream.ReadAtLeast(chunk, 8, throwOnEndOfStream: false) == 8)
        {
            var length = BinaryPrimitives.ReadUInt32BigEndian(chunk);
            var type = chunk[4..];
            if (type.SequenceEqual("pHYs"u8) && length >= 9)
            {
                Span<byte> data = stackalloc byte[9];
                stream.ReadExactly(data);
                var perMetre = BinaryPrimitives.ReadUInt32BigEndian(data);
                return data[8] == 1 && perMetre > 0 ? perMetre * MillimetresPerInch / 1000 : null;
            }

            if (type.SequenceEqual("IDAT"u8) || type.SequenceEqual("IEND"u8) || length > int.MaxValue)
            {
                return null; // pHYs comes before the pixels
            }

            stream.Seek(length + 4, SeekOrigin.Current); // the data and its CRC
        }

        return null;
    }

    /// <summary>Pixels per inch from a JPEG's JFIF header, or else its EXIF data; null when neither says.</summary>
    public static double? Jpeg(Stream stream)
    {
        if (stream.ReadByte() != 0xFF || stream.ReadByte() != 0xD8)
        {
            return null;
        }

        double? exif = null;
        Span<byte> marker = stackalloc byte[4];
        while (stream.ReadAtLeast(marker, 4, throwOnEndOfStream: false) == 4 && marker[0] == 0xFF)
        {
            var kind = marker[1];
            var length = BinaryPrimitives.ReadUInt16BigEndian(marker[2..]) - 2;
            if (kind is 0xDA or 0xD9 || length < 0)
            {
                break; // the pixels start: the headers are over
            }

            var data = new byte[length];
            stream.ReadExactly(data);
            if (kind == 0xE0 && data.AsSpan().StartsWith("JFIF\0"u8) && data.Length >= 12)
            {
                var units = data[7];
                var density = BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(8));
                if (density > 0 && units is 1 or 2)
                {
                    return units == 1 ? density : density * 2.54;
                }
            }
            else if (kind == 0xE1 && data.AsSpan().StartsWith("Exif\0\0"u8))
            {
                exif ??= Exif(data.AsSpan(6));
            }
        }

        return exif;
    }

    /// <summary>XResolution and ResolutionUnit from the first directory of EXIF data (a little TIFF file).</summary>
    private static double? Exif(ReadOnlySpan<byte> tiff)
    {
        if (tiff.Length < 8)
        {
            return null;
        }

        var little = tiff[0] == 'I';
        ushort U16(ReadOnlySpan<byte> s, int at) => little ? BinaryPrimitives.ReadUInt16LittleEndian(s[at..]) : BinaryPrimitives.ReadUInt16BigEndian(s[at..]);
        uint U32(ReadOnlySpan<byte> s, int at) => little ? BinaryPrimitives.ReadUInt32LittleEndian(s[at..]) : BinaryPrimitives.ReadUInt32BigEndian(s[at..]);

        var directory = (int)U32(tiff, 4);
        if (directory < 8 || directory + 2 > tiff.Length)
        {
            return null;
        }

        double? resolution = null;
        var unit = 2; // inches, unless it says otherwise
        var count = U16(tiff, directory);
        for (var i = 0; i < count; i++)
        {
            var entry = directory + 2 + (i * 12);
            if (entry + 12 > tiff.Length)
            {
                break;
            }

            switch (U16(tiff, entry))
            {
                case 0x011A: // XResolution, a rational stored elsewhere
                    var at = (int)U32(tiff, entry + 8);
                    if (at > 0 && at + 8 <= tiff.Length && U32(tiff, at + 4) is var denominator and > 0)
                    {
                        resolution = (double)U32(tiff, at) / denominator;
                    }

                    break;
                case 0x0128: // ResolutionUnit
                    unit = U16(tiff, entry + 8);
                    break;
            }
        }

        return resolution is > 0 && unit is 2 or 3 ? (unit == 2 ? resolution : resolution * 2.54) : null;
    }
}
