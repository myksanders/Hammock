using System.Buffers.Binary;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>PNG files that say their resolution, so a print shop or layout app opens a card at its real size.</summary>
public static class PngFiles
{
    private const double InchesPerMetre = 39.37007874015748;

    /// <summary>The image as PNG, with a <c>pHYs</c> chunk saying <paramref name="dpi"/>.</summary>
    public static byte[] Encode(SKImage image, double dpi)
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100) ?? throw new InvalidOperationException("The image can't be written as PNG.");
        return WithResolution(data.ToArray(), dpi);
    }

    /// <summary>
    /// A PNG with its resolution set: a <c>pHYs</c> chunk in pixels per metre right after the header, replacing any
    /// there was.
    /// </summary>
    public static byte[] WithResolution(byte[] png, double dpi)
    {
        ArgumentNullException.ThrowIfNull(png);
        const int Signature = 8;
        var chunks = new List<(string Type, byte[] Whole)>();
        var at = Signature;
        while (at + 12 <= png.Length)
        {
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(at));
            var type = System.Text.Encoding.ASCII.GetString(png, at + 4, 4);
            chunks.Add((type, png[at..(at + 12 + length)]));
            at += 12 + length;
        }

        if (chunks.Count == 0 || chunks[0].Type != "IHDR")
        {
            throw new FormatException("Not a PNG file.");
        }

        using var result = new MemoryStream(png.Length + 21);
        result.Write(png, 0, Signature);
        result.Write(chunks[0].Whole);
        result.Write(Chunk("pHYs", Resolution(dpi)));
        foreach (var chunk in chunks.Skip(1).Where(c => c.Type != "pHYs"))
        {
            result.Write(chunk.Whole);
        }

        return result.ToArray();
    }

    /// <summary>
    /// Plain numbers as a PNG of <paramref name="width"/> × <paramref name="height"/> pixels: one grey (<paramref name="channels"/> 1) or a red, green and
    /// blue (3) a pixel, row by row from the top. Nothing in the file says what colour they are, unless they are
    /// <paramref name="colours"/>, in sRGB: programs that manage colours would bend a map's numbers.
    /// </summary>
    public static byte[] Encode(byte[] samples, int width, int height, int channels, double dpi, bool colours = false) =>
        Encode(samples, width, height, channels, 1, dpi, colours);

    /// <summary>Greys of 16 bits as a PNG, for heights.</summary>
    public static byte[] Encode(ushort[] greys, int width, int height, double dpi)
    {
        ArgumentNullException.ThrowIfNull(greys);
        var bytes = new byte[greys.Length * 2];
        for (var i = 0; i < greys.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(i * 2), greys[i]);
        }

        return Encode(bytes, width, height, 1, 2, dpi, colours: false);
    }

    private static byte[] Encode(byte[] bytes, int width, int height, int channels, int depth, double dpi, bool colours)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        var (pixel, stride) = (channels * depth, width * channels * depth);
        ArgumentOutOfRangeException.ThrowIfNotEqual(bytes.Length, stride * height);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        var rows = new byte[(stride + 1) * height];
        Bands.For(width, height, (from, to) =>
        {
            Span<byte> tried = new byte[stride];
            var above = new byte[stride];
            for (var y = from; y < to; y++)
            {
                var row = bytes.AsSpan(y * stride, stride);
                var before = y > 0 ? bytes.AsSpan((y - 1) * stride, stride) : above;
                var target = rows.AsSpan(y * (stride + 1), stride + 1);
                var least = long.MaxValue;
                foreach (var filter in Filters)
                {
                    // The usual guess at what packs best: the smallest differences.
                    var sum = Filter(filter, row, before, pixel, tried);
                    if (sum < least)
                    {
                        least = sum;
                        target[0] = filter;
                        tried.CopyTo(target[1..]);
                    }
                }
            }
        });

        using var packed = new MemoryStream();
        using (var zip = new System.IO.Compression.ZLibStream(packed, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
        {
            zip.Write(rows);
        }

        var header = new byte[13];
        BinaryPrimitives.WriteInt32BigEndian(header, width);
        BinaryPrimitives.WriteInt32BigEndian(header.AsSpan(4), height);
        (header[8], header[9]) = ((byte)(depth * 8), (byte)(channels == 3 ? 2 : 0));
        using var file = new MemoryStream((int)packed.Length + 128);
        file.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        file.Write(Chunk("IHDR", header));
        if (colours)
        {
            file.Write(Chunk("sRGB", [0]));
        }

        file.Write(Chunk("pHYs", Resolution(dpi)));
        file.Write(Chunk("IDAT", packed.ToArray()));
        file.Write(Chunk("IEND", []));
        return file.ToArray();
    }

    // None, from the left, from above, and Paeth's.
    private static readonly byte[] Filters = [0, 1, 2, 4];

    private static long Filter(byte filter, ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, int pixel, Span<byte> result)
    {
        var sum = 0L;
        for (var i = 0; i < row.Length; i++)
        {
            var left = i >= pixel ? row[i - pixel] : 0;
            var guess = filter switch
            {
                0 => 0,
                1 => left,
                2 => above[i],
                _ => Paeth(left, above[i], i >= pixel ? above[i - pixel] : 0),
            };
            var difference = (byte)(row[i] - guess);
            result[i] = difference;
            sum += Math.Abs((sbyte)difference == sbyte.MinValue ? 128 : (sbyte)difference);
        }

        return sum;
    }

    private static int Paeth(int left, int above, int corner)
    {
        var guess = left + above - corner;
        var (a, b, c) = (Math.Abs(guess - left), Math.Abs(guess - above), Math.Abs(guess - corner));
        return a <= b && a <= c ? left : b <= c ? above : corner;
    }

    private static byte[] Resolution(double dpi)
    {
        var perMetre = (uint)Math.Round(dpi * InchesPerMetre);
        var body = new byte[9];
        BinaryPrimitives.WriteUInt32BigEndian(body, perMetre);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(4), perMetre);
        body[8] = 1; // the unit is the metre
        return body;
    }

    private static byte[] Chunk(string type, byte[] body)
    {
        var chunk = new byte[12 + body.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)body.Length);
        System.Text.Encoding.ASCII.GetBytes(type, chunk.AsSpan(4));
        body.CopyTo(chunk, 8);
        var crc = Crc32(chunk.AsSpan(4, 4 + body.Length));
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + body.Length), crc);
        return chunk;
    }

    // The CRC PNG chunks end with (ISO 3309, as zlib's crc32).
    private static readonly uint[] CrcTable = [.. Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++)
        {
            c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        }

        return c;
    })];

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc = CrcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return crc ^ 0xFFFFFFFFu;
    }
}
