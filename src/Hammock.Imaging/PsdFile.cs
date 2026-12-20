using System.Buffers.Binary;

namespace Hammock.Imaging;

/// <summary>
/// Reads the flattened picture Photoshop keeps in every PSD and PSB file beside its layers (the one other apps
/// show; Photoshop writes it unless "Maximize Compatibility" is turned off). Bitmap, grayscale, duotone,
/// indexed, RGB and CMYK documents at 1, 8, 16 and 32 bits are read; CMYK is shown with the same simple formula as
/// CMYK colours until colour management arrives (ADR 0007). Layers themselves are never read.
/// </summary>
/// <remarks>Follows Adobe's "Photoshop File Formats Specification".</remarks>
internal static class PsdFile
{
    private enum Mode
    {
        Bitmap = 0,
        Grayscale = 1,
        Indexed = 2,
        Rgb = 3,
        Cmyk = 4,
        Multichannel = 7,
        Duotone = 8,
        Lab = 9,
    }

    /// <summary>The size and stated resolution (pixels per inch, or null) from the file's header.</summary>
    public static (int Width, int Height, double? PixelsPerInch) Inspect(Stream stream)
    {
        var header = Header.Read(stream);
        SkipSection(stream); // colour mode data
        return (header.Width, header.Height, Resolution(ReadSection(stream)));
    }

    /// <summary>The flattened picture as straight (not premultiplied) RGBA bytes, row by row from the top.</summary>
    public static (int Width, int Height, byte[] Rgba) Read(Stream stream)
    {
        var header = Header.Read(stream);
        var palette = ReadSection(stream);
        SkipSection(stream); // image resources
        var transparent = MergedTransparency(stream, header);

        var colours = header.Mode switch
        {
            Mode.Rgb => 3,
            Mode.Cmyk => 4,
            Mode.Bitmap or Mode.Grayscale or Mode.Duotone or Mode.Indexed => 1,
            _ => throw new InvalidDataException($"Photoshop's {header.Mode} colour mode isn't supported."),
        };
        if (header.Channels < colours || (header.Mode == Mode.Indexed && palette.Length < 768))
        {
            throw new InvalidDataException("The file has fewer channels than its colour mode needs.");
        }

        var alpha = transparent && header.Channels > colours;
        var planes = ReadPlanes(stream, header, colours + (alpha ? 1 : 0));
        return (header.Width, header.Height, ToRgba(header, planes, palette, alpha));
    }

    private sealed record Header(int Version, int Channels, int Height, int Width, int Depth, Mode Mode)
    {
        public bool Big => Version == 2;

        public int RowBytes => Depth switch
        {
            1 => (Width + 7) / 8,
            _ => Width * (Depth / 8),
        };

        public static Header Read(Stream stream)
        {
            Span<byte> b = stackalloc byte[26];
            stream.ReadExactly(b);
            if (!b[..4].SequenceEqual("8BPS"u8))
            {
                throw new InvalidDataException("Not a Photoshop file.");
            }

            var version = BinaryPrimitives.ReadUInt16BigEndian(b[4..]);
            var header = new Header(
                version,
                BinaryPrimitives.ReadUInt16BigEndian(b[12..]),
                checked((int)BinaryPrimitives.ReadUInt32BigEndian(b[14..])),
                checked((int)BinaryPrimitives.ReadUInt32BigEndian(b[18..])),
                BinaryPrimitives.ReadUInt16BigEndian(b[22..]),
                (Mode)BinaryPrimitives.ReadUInt16BigEndian(b[24..]));
            if (version is not (1 or 2) || header.Width < 1 || header.Height < 1 || header.Channels < 1
                || header.Depth is not (1 or 8 or 16 or 32) || header.Width > 300_000 || header.Height > 300_000)
            {
                throw new InvalidDataException("The Photoshop file's header doesn't make sense.");
            }

            return header;
        }
    }

    private static byte[] ReadSection(Stream stream)
    {
        var length = ReadUInt32(stream);
        if (length > 64 * 1024 * 1024)
        {
            throw new InvalidDataException("A section of the file is implausibly long.");
        }

        var data = new byte[length];
        stream.ReadExactly(data);
        return data;
    }

    private static void SkipSection(Stream stream) => Skip(stream, ReadUInt32(stream));

    /// <summary>
    /// Whether the flattened picture's first extra channel is its transparency, which the layer section says by
    /// giving its layer count as a negative number.
    /// </summary>
    private static bool MergedTransparency(Stream stream, Header header)
    {
        var length = header.Big ? ReadUInt64(stream) : ReadUInt32(stream);
        var end = stream.Position + (long)length;
        var transparent = false;
        if (length >= (header.Big ? 10UL : 6UL))
        {
            var layerInfo = header.Big ? ReadUInt64(stream) : ReadUInt32(stream);
            if (layerInfo >= 2)
            {
                Span<byte> count = stackalloc byte[2];
                stream.ReadExactly(count);
                transparent = BinaryPrimitives.ReadInt16BigEndian(count) < 0;
            }
        }

        stream.Position = end;
        return transparent;
    }

    /// <summary>The resolution in pixels per inch from the ResolutionInfo resource (0x03ED), if there is one.</summary>
    private static double? Resolution(byte[] resources)
    {
        var at = 0;
        while (at + 12 <= resources.Length && resources.AsSpan(at, 4).SequenceEqual("8BIM"u8))
        {
            var id = BinaryPrimitives.ReadUInt16BigEndian(resources.AsSpan(at + 4));
            var nameLength = resources[at + 6];
            var afterName = at + 6 + ((nameLength + 2) & ~1); // a Pascal string padded to an even length
            if (afterName + 4 > resources.Length)
            {
                return null;
            }

            var size = (int)BinaryPrimitives.ReadUInt32BigEndian(resources.AsSpan(afterName));
            var data = afterName + 4;
            if (size < 0 || data + size > resources.Length)
            {
                return null;
            }

            if (id == 0x03ED && size >= 4)
            {
                // Always stored as pixels per inch, in 16.16 fixed point, whatever unit Photoshop displays.
                var ppi = BinaryPrimitives.ReadUInt32BigEndian(resources.AsSpan(data)) / 65536.0;
                return ppi > 0 ? ppi : null;
            }

            at = data + ((size + 1) & ~1);
        }

        return null;
    }

    /// <summary>The first <paramref name="count"/> channels of the flattened picture, each a plane of rows.</summary>
    private static byte[][] ReadPlanes(Stream stream, Header h, int count)
    {
        Span<byte> c = stackalloc byte[2];
        stream.ReadExactly(c);
        var compression = BinaryPrimitives.ReadUInt16BigEndian(c);
        var planes = new byte[count][];
        var rowBytes = h.RowBytes;
        switch (compression)
        {
            case 0:
                for (var i = 0; i < count; i++)
                {
                    planes[i] = new byte[checked(rowBytes * h.Height)];
                    stream.ReadExactly(planes[i]);
                }

                break;
            case 1:
                // PackBits: first every row's compressed length, for every channel, then the rows.
                var lengths = new int[checked(h.Channels * h.Height)];
                for (var i = 0; i < lengths.Length; i++)
                {
                    lengths[i] = h.Big ? (int)ReadUInt32(stream) : ReadUInt16(stream);
                }

                var packed = new byte[rowBytes * 2 + 128];
                for (var i = 0; i < count; i++)
                {
                    planes[i] = new byte[checked(rowBytes * h.Height)];
                    for (var y = 0; y < h.Height; y++)
                    {
                        var length = lengths[(i * h.Height) + y];
                        if (length > packed.Length)
                        {
                            packed = new byte[length];
                        }

                        stream.ReadExactly(packed, 0, length);
                        UnpackBits(packed.AsSpan(0, length), planes[i].AsSpan(y * rowBytes, rowBytes));
                    }
                }

                break;
            default:
                throw new InvalidDataException("The flattened picture uses a compression Photoshop doesn't write for it.");
        }

        return planes;
    }

    private static void UnpackBits(ReadOnlySpan<byte> source, Span<byte> row)
    {
        int s = 0, d = 0;
        while (s < source.Length && d < row.Length)
        {
            var n = (sbyte)source[s++];
            if (n >= 0)
            {
                var run = Math.Min(n + 1, Math.Min(row.Length - d, source.Length - s));
                source.Slice(s, run).CopyTo(row[d..]);
                (s, d) = (s + n + 1, d + run);
            }
            else if (n != -128 && s < source.Length)
            {
                var run = Math.Min(1 - n, row.Length - d);
                row.Slice(d, run).Fill(source[s++]);
                d += run;
            }
        }
    }

    private static byte[] ToRgba(Header h, byte[][] planes, byte[] palette, bool alpha)
    {
        var (w, height) = (h.Width, h.Height);
        var rgba = new byte[checked(w * height * 4)];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < w; x++)
            {
                byte V(int plane) => Sample(h, planes[plane], y, x);
                byte r, g, b;
                switch (h.Mode)
                {
                    case Mode.Rgb:
                        (r, g, b) = (V(0), V(1), V(2));
                        break;
                    case Mode.Cmyk:
                        // Photoshop stores ink inverted (255 is no ink): the simple formula of ScreenColours.
                        var k = V(3);
                        (r, g, b) = (Mul(V(0), k), Mul(V(1), k), Mul(V(2), k));
                        break;
                    case Mode.Indexed:
                        var i = planes[0][(y * h.RowBytes) + x];
                        (r, g, b) = (palette[i], palette[256 + i], palette[512 + i]);
                        break;
                    case Mode.Bitmap:
                        // One bit a pixel, 1 for black.
                        var bit = (planes[0][(y * h.RowBytes) + (x >> 3)] >> (7 - (x & 7))) & 1;
                        r = g = b = bit == 1 ? (byte)0 : (byte)255;
                        break;
                    default:
                        r = g = b = V(0);
                        break;
                }

                var a = alpha ? V(planes.Length - 1) : (byte)255;
                if (alpha && a is > 0 and < 255)
                {
                    // Photoshop mattes the flattened picture against white where it is see-through: take that out.
                    (r, g, b) = (Unmatte(r, a), Unmatte(g, a), Unmatte(b, a));
                }

                var at = ((y * w) + x) * 4;
                (rgba[at], rgba[at + 1], rgba[at + 2], rgba[at + 3]) = (r, g, b, a);
            }
        }

        return rgba;
    }

    /// <summary>One sample as 8 bits: 16-bit samples keep their high byte; 32-bit ones are linear light, encoded as sRGB.</summary>
    private static byte Sample(Header h, byte[] plane, int y, int x)
    {
        var row = y * h.RowBytes;
        return h.Depth switch
        {
            8 => plane[row + x],
            16 => plane[row + (2 * x)],
            32 => Encode(BinaryPrimitives.ReadSingleBigEndian(plane.AsSpan(row + (4 * x)))),
            _ => ((plane[row + (x >> 3)] >> (7 - (x & 7))) & 1) == 1 ? (byte)0 : (byte)255,
        };
    }

    private static byte Encode(float linear)
    {
        var v = Math.Clamp(linear, 0, 1);
        var srgb = v <= 0.0031308 ? 12.92 * v : (1.055 * Math.Pow(v, 1 / 2.4)) - 0.055;
        return (byte)Math.Round(srgb * 255);
    }

    private static byte Mul(byte a, byte b) => (byte)((a * b + 127) / 255);

    private static byte Unmatte(byte c, byte a) => (byte)Math.Clamp(Math.Round((c - (255.0 - a)) * 255 / a), 0, 255);

    private static ushort ReadUInt16(Stream stream)
    {
        Span<byte> b = stackalloc byte[2];
        stream.ReadExactly(b);
        return BinaryPrimitives.ReadUInt16BigEndian(b);
    }

    private static uint ReadUInt32(Stream stream)
    {
        Span<byte> b = stackalloc byte[4];
        stream.ReadExactly(b);
        return BinaryPrimitives.ReadUInt32BigEndian(b);
    }

    private static ulong ReadUInt64(Stream stream)
    {
        Span<byte> b = stackalloc byte[8];
        stream.ReadExactly(b);
        return BinaryPrimitives.ReadUInt64BigEndian(b);
    }

    private static void Skip(Stream stream, long count)
    {
        if (count < 0 || stream.Position + count > stream.Length)
        {
            throw new EndOfStreamException();
        }

        stream.Position += count;
    }
}
