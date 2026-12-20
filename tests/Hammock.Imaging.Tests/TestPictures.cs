using System.Buffers.Binary;
using BitMiracle.LibTiff.Classic;
using SkiaSharp;

namespace Hammock.Imaging.Tests;

/// <summary>
/// Invented pictures written at test time: PNG, JPEG and WebP by SkiaSharp (with the resolution and orientation
/// headers spliced in, as Photoshop and cameras write them), TIFF by LibTiff.NET, and PSD by a small writer that
/// follows Adobe's specification.
/// </summary>
internal static class TestPictures
{
    /// <summary>A picture whose left half is <paramref name="left"/> and right half <paramref name="right"/>.</summary>
    public static SKBitmap Halves(SKColor left, SKColor right, int width, int height)
    {
        var bitmap = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                bitmap.SetPixel(x, y, x < width / 2 ? left : right);
            }
        }

        return bitmap;
    }

    public static byte[] Encode(SKBitmap bitmap, SKEncodedImageFormat format)
    {
        using var data = bitmap.Encode(format, 100);
        return data.ToArray();
    }

    /// <summary>A PNG with a pHYs chunk saying <paramref name="ppi"/>, placed after IHDR as the standard asks.</summary>
    public static byte[] PngAt(SKBitmap bitmap, double ppi)
    {
        var png = Encode(bitmap, SKEncodedImageFormat.Png);
        var data = new byte[9];
        var perMetre = (uint)Math.Round(ppi / 0.0254);
        BinaryPrimitives.WriteUInt32BigEndian(data, perMetre);
        BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(4), perMetre);
        data[8] = 1;
        var afterHeader = 8 + 8 + 13 + 4;
        return [.. png[..afterHeader], .. Chunk("pHYs", data), .. png[afterHeader..]];
    }

    /// <summary>A JPEG whose JFIF header states <paramref name="density"/> in <paramref name="units"/> (1 inch, 2 cm).</summary>
    public static byte[] JpegWithJfif(SKBitmap bitmap, byte units, ushort density)
    {
        var jpeg = Encode(bitmap, SKEncodedImageFormat.Jpeg);
        var app0 = new byte[] { 0xFF, 0xE0, 0, 16, (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0, 1, 1, units, 0, 0, 0, 0, 0, 0 };
        BinaryPrimitives.WriteUInt16BigEndian(app0.AsSpan(12), density);
        BinaryPrimitives.WriteUInt16BigEndian(app0.AsSpan(14), density);
        return [.. jpeg[..2], .. app0, .. WithoutJfif(jpeg[2..])];
    }

    /// <summary>A JPEG with only EXIF data: an orientation and, if given, a resolution in pixels per inch.</summary>
    public static byte[] JpegWithExif(SKBitmap bitmap, ushort orientation, uint? ppi = null)
    {
        var jpeg = Encode(bitmap, SKEncodedImageFormat.Jpeg);

        // A little-endian TIFF: header, one directory of up to three entries, then the resolution's rational.
        var entries = ppi is null ? 1 : 3;
        var tiff = new byte[8 + 2 + (12 * entries) + 4 + 8];
        "II"u8.CopyTo(tiff);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(2), 42);
        BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(4), 8);
        BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(8), (ushort)entries);
        var rational = 8 + 2 + (12 * entries) + 4;
        void Entry(int index, ushort tag, ushort type, uint value)
        {
            var at = 10 + (index * 12);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(at), tag);
            BinaryPrimitives.WriteUInt16LittleEndian(tiff.AsSpan(at + 2), type);
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(at + 4), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(at + 8), value);
        }

        Entry(0, 0x0112, 3, orientation);
        if (ppi is { } resolution)
        {
            Entry(1, 0x011A, 5, (uint)rational);
            Entry(2, 0x0128, 3, 2);
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(rational), resolution);
            BinaryPrimitives.WriteUInt32LittleEndian(tiff.AsSpan(rational + 4), 1);
        }

        byte[] payload = [.. "Exif\0\0"u8, .. tiff];
        var app1 = new byte[4 + payload.Length];
        (app1[0], app1[1]) = (0xFF, 0xE1);
        BinaryPrimitives.WriteUInt16BigEndian(app1.AsSpan(2), (ushort)(payload.Length + 2));
        payload.CopyTo(app1, 4);
        return [.. jpeg[..2], .. app1, .. WithoutJfif(jpeg[2..])];
    }

    /// <summary>
    /// A TIFF of <paramref name="pixel"/> colours, in RGB or converted to CMYK, with unassociated transparency when
    /// asked, LZW-compressed, at 8 or 16 bits, in strips or 16-pixel tiles, with samples interleaved or in planes.
    /// </summary>
    public static void Tiff(
        string path,
        int width,
        int height,
        Func<int, int, SKColor> pixel,
        bool cmyk = false,
        bool alpha = false,
        (float PerUnit, ResUnit Unit)? resolution = null,
        int bits = 8,
        bool planar = false,
        bool tiled = false)
    {
        const int Tile = 16;
        using var tiff = BitMiracle.LibTiff.Classic.Tiff.Open(path, "w");
        var colours = cmyk ? 4 : 3;
        var samples = colours + (alpha ? 1 : 0);
        tiff.SetField(TiffTag.IMAGEWIDTH, width);
        tiff.SetField(TiffTag.IMAGELENGTH, height);
        tiff.SetField(TiffTag.BITSPERSAMPLE, bits);
        tiff.SetField(TiffTag.SAMPLESPERPIXEL, samples);
        tiff.SetField(TiffTag.PHOTOMETRIC, cmyk ? Photometric.SEPARATED : Photometric.RGB);
        tiff.SetField(TiffTag.PLANARCONFIG, planar ? PlanarConfig.SEPARATE : PlanarConfig.CONTIG);
        tiff.SetField(TiffTag.COMPRESSION, Compression.LZW);
        if (tiled)
        {
            tiff.SetField(TiffTag.TILEWIDTH, Tile);
            tiff.SetField(TiffTag.TILELENGTH, Tile);
        }
        else
        {
            tiff.SetField(TiffTag.ROWSPERSTRIP, height);
        }

        if (alpha)
        {
            tiff.SetField(TiffTag.EXTRASAMPLES, 1, new short[] { (short)ExtraSample.UNASSALPHA });
        }

        if (resolution is { } r)
        {
            tiff.SetField(TiffTag.XRESOLUTION, r.PerUnit);
            tiff.SetField(TiffTag.YRESOLUTION, r.PerUnit);
            tiff.SetField(TiffTag.RESOLUTIONUNIT, r.Unit);
        }

        // The samples of one pixel, 0 to 255.
        byte[] Samples(int x, int y)
        {
            var c = pixel(x, y);
            var values = new byte[samples];
            if (cmyk)
            {
                var k = 255 - Math.Max(c.Red, Math.Max(c.Green, c.Blue));
                byte Ink(byte v) => k == 255 ? (byte)0 : (byte)Math.Round((255.0 - v - k) * 255 / (255 - k));
                (values[0], values[1], values[2], values[3]) = (Ink(c.Red), Ink(c.Green), Ink(c.Blue), (byte)k);
            }
            else
            {
                (values[0], values[1], values[2]) = (c.Red, c.Green, c.Blue);
            }

            if (alpha)
            {
                values[colours] = c.Alpha;
            }

            return values;
        }

        // One row of `count` pixels from (x, y): every sample, or only `plane`; 16-bit values in the machine's order.
        byte[] Row(int x0, int y, int count, int plane)
        {
            var perPixel = plane >= 0 ? 1 : samples;
            var row = new byte[count * perPixel * bits / 8];
            for (var x = 0; x < count; x++)
            {
                var values = x0 + x < width && y < height ? Samples(x0 + x, y) : new byte[samples];
                for (var s = 0; s < perPixel; s++)
                {
                    var v = values[plane >= 0 ? plane : s];
                    var at = ((x * perPixel) + s) * bits / 8;
                    if (bits == 16)
                    {
                        BitConverter.TryWriteBytes(row.AsSpan(at), (ushort)(v * 257));
                    }
                    else
                    {
                        row[at] = v;
                    }
                }
            }

            return row;
        }

        for (var plane = planar ? 0 : -1; plane < (planar ? samples : 0); plane++)
        {
            if (tiled)
            {
                for (var ty = 0; ty < height; ty += Tile)
                {
                    for (var tx = 0; tx < width; tx += Tile)
                    {
                        var tile = Enumerable.Range(0, Tile).SelectMany(row => Row(tx, ty + row, Tile, plane)).ToArray();
                        tiff.WriteTile(tile, tx, ty, 0, (short)Math.Max(plane, 0));
                    }
                }
            }
            else
            {
                for (var y = 0; y < height; y++)
                {
                    tiff.WriteScanline(Row(0, y, width, plane), y, (short)Math.Max(plane, 0));
                }
            }
        }
    }

    /// <summary>
    /// A Photoshop file holding only a flattened picture, as Photoshop lays one out: header, colour mode data,
    /// image resources (with the resolution, when given), layer section and the picture's planes.
    /// </summary>
    public static byte[] Psd(PsdPicture picture)
    {
        using var file = new MemoryStream();
        void U16(int v) => file.Write([(byte)(v >> 8), (byte)v]);
        void U32(long v) => file.Write([(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v]);

        file.Write("8BPS"u8);
        U16(picture.Big ? 2 : 1);
        file.Write(new byte[6]);
        U16(picture.Planes.Count);
        U32(picture.Height);
        U32(picture.Width);
        U16(picture.Depth);
        U16(picture.Mode);

        U32(picture.Palette.Length);
        file.Write(picture.Palette);

        if (picture.PixelsPerInch is { } ppi)
        {
            U32(4 + 2 + 2 + 4 + 16);
            file.Write("8BIM"u8);
            U16(0x03ED);
            U16(0); // an empty name, padded to an even length
            U32(16);
            U32((long)(ppi * 65536));
            U16(1);
            U16(1);
            U32((long)(ppi * 65536));
            U16(1);
            U16(1);
        }
        else
        {
            U32(0);
        }

        // The layer section: no layers, but a negative count when the first extra channel is transparency.
        if (picture.Big)
        {
            U32(0);
            U32(10);
            U32(0);
            U32(2);
        }
        else
        {
            U32(6);
            U32(2);
        }

        U16(picture.Transparent ? -1 : 0);

        var rowBytes = picture.Depth == 1 ? (picture.Width + 7) / 8 : picture.Width * picture.Depth / 8;
        U16(picture.Packed ? 1 : 0);
        if (!picture.Packed)
        {
            foreach (var plane in picture.Planes)
            {
                file.Write(plane);
            }
        }
        else
        {
            var rows = picture.Planes.SelectMany(p => Enumerable.Range(0, picture.Height).Select(y => PackBits(p.AsSpan(y * rowBytes, rowBytes)))).ToList();
            foreach (var row in rows)
            {
                if (picture.Big)
                {
                    U32(row.Length);
                }
                else
                {
                    U16(row.Length);
                }
            }

            foreach (var row in rows)
            {
                file.Write(row);
            }
        }

        return file.ToArray();
    }

    private static byte[] PackBits(ReadOnlySpan<byte> row)
    {
        var packed = new List<byte>();
        var i = 0;
        while (i < row.Length)
        {
            var run = 1;
            while (i + run < row.Length && run < 128 && row[i + run] == row[i])
            {
                run++;
            }

            if (run > 1)
            {
                packed.Add((byte)(1 - run));
                packed.Add(row[i]);
                i += run;
                continue;
            }

            var start = i;
            while (i < row.Length && i - start < 128 && (i + 1 >= row.Length || row[i + 1] != row[i]))
            {
                i++;
            }

            packed.Add((byte)(i - start - 1));
            packed.AddRange(row[start..i]);
        }

        return [.. packed];
    }

    private static byte[] WithoutJfif(byte[] afterStart) =>
        afterStart[0] == 0xFF && afterStart[1] == 0xE0
            ? afterStart[(2 + BinaryPrimitives.ReadUInt16BigEndian(afterStart.AsSpan(2)))..]
            : afterStart;

    private static byte[] Chunk(string type, byte[] data)
    {
        var chunk = new byte[12 + data.Length];
        BinaryPrimitives.WriteUInt32BigEndian(chunk, (uint)data.Length);
        System.Text.Encoding.ASCII.GetBytes(type).CopyTo(chunk, 4);
        data.CopyTo(chunk, 8);
        BinaryPrimitives.WriteUInt32BigEndian(chunk.AsSpan(8 + data.Length), Crc32(chunk.AsSpan(4, 4 + data.Length)));
        return chunk;
    }

    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        var crc = 0xFFFFFFFFu;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return ~crc;
    }
}

/// <summary>What <see cref="TestPictures.Psd"/> writes: planes of rows, one per channel, in Photoshop's order.</summary>
internal sealed record PsdPicture(int Width, int Height, int Depth, int Mode, IReadOnlyList<byte[]> Planes)
{
    public double? PixelsPerInch { get; init; }

    public bool Transparent { get; init; }

    public bool Packed { get; init; } = true;

    public bool Big { get; init; }

    public byte[] Palette { get; init; } = [];

    /// <summary>An 8-bit RGB picture in one colour, with optional transparency (stored matted against white).</summary>
    public static PsdPicture Rgb(int width, int height, SKColor colour, byte? alpha = null)
    {
        byte Plane(byte c) => alpha is { } a ? (byte)Math.Round((c * a / 255.0) + (255 - a)) : c;
        var n = width * height;
        List<byte[]> planes = [Fill(n, Plane(colour.Red)), Fill(n, Plane(colour.Green)), Fill(n, Plane(colour.Blue))];
        if (alpha is { } value)
        {
            planes.Add(Fill(n, value));
        }

        return new PsdPicture(width, height, 8, 3, planes) { Transparent = alpha is not null };
    }

    public static byte[] Fill(int count, byte value) => Enumerable.Repeat(value, count).ToArray();
}
