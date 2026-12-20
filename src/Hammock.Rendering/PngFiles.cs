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

        var perMetre = (uint)Math.Round(dpi * InchesPerMetre);
        var body = new byte[9];
        BinaryPrimitives.WriteUInt32BigEndian(body, perMetre);
        BinaryPrimitives.WriteUInt32BigEndian(body.AsSpan(4), perMetre);
        body[8] = 1; // the unit is the metre
        using var result = new MemoryStream(png.Length + 21);
        result.Write(png, 0, Signature);
        result.Write(chunks[0].Whole);
        result.Write(Chunk("pHYs", body));
        foreach (var chunk in chunks.Skip(1).Where(c => c.Type != "pHYs"))
        {
            result.Write(chunk.Whole);
        }

        return result.ToArray();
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
