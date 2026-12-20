using System.Buffers.Binary;
using Hammock.Rendering;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

public sealed class PngFilesTests
{
    [Fact]
    public void An_exported_PNG_says_its_resolution_and_still_opens()
    {
        using var surface = SKSurface.Create(new SKImageInfo(10, 6));
        surface.Canvas.Clear(SKColors.Red);
        using var image = surface.Snapshot();

        var png = PngFiles.Encode(image, 300);

        var phys = IndexOf(png, "pHYs"u8);
        Assert.Equal(37, phys); // right after the 8-byte signature and the 25-byte header chunk
        Assert.Equal(11811u, BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(phys + 4))); // 300 per inch in per metre
        Assert.Equal(1, png[phys + 12]);
        using var decoded = SKBitmap.Decode(png);
        Assert.Equal((10, 6), (decoded.Width, decoded.Height));
        Assert.Equal(SKColors.Red, decoded.GetPixel(3, 3));
    }

    [Fact]
    public void Setting_the_resolution_again_replaces_it()
    {
        using var surface = SKSurface.Create(new SKImageInfo(4, 4));
        using var image = surface.Snapshot();

        var png = PngFiles.WithResolution(PngFiles.Encode(image, 300), 600);

        Assert.Equal(IndexOf(png, "pHYs"u8), LastIndexOf(png, "pHYs"u8));
        Assert.Equal(23622u, BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(IndexOf(png, "pHYs"u8) + 4)));
    }

    [Fact]
    public void Chunks_get_the_CRC_PNG_readers_check()
    {
        using var surface = SKSurface.Create(new SKImageInfo(4, 4));
        using var image = surface.Snapshot();
        var png = PngFiles.Encode(image, 72);
        var phys = IndexOf(png, "pHYs"u8);

        // zlib's crc32 of the chunk's type and body, worked out independently.
        Assert.Equal(Crc(png.AsSpan(phys, 13)), BinaryPrimitives.ReadUInt32BigEndian(png.AsSpan(phys + 13)));
    }

    private static uint Crc(ReadOnlySpan<byte> bytes)
    {
        var crc = uint.MaxValue;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc >> 1) ^ (0xEDB88320u & (0u - (crc & 1)));
            }
        }

        return ~crc;
    }

    private static int IndexOf(byte[] data, ReadOnlySpan<byte> what) => data.AsSpan().IndexOf(what);

    private static int LastIndexOf(byte[] data, ReadOnlySpan<byte> what) => data.AsSpan().LastIndexOf(what);
}
