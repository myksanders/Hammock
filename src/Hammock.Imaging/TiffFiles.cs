using BitMiracle.LibTiff.Classic;

namespace Hammock.Imaging;

/// <summary>
/// Reads TIFF files with LibTiff.NET: every compression TIFF writers use, at 1 to 16 bits, in grey, colour,
/// palette or CMYK (shown with the same simple formula as CMYK colours until colour management, ADR 0007).
/// The first picture in the file is read; others (thumbnails, pages) are left alone. LibTiff.NET's own RGBA
/// reader handles everything but CMYK, which it reads only at 8 bits; <see cref="Cmyk"/> reads that at 8 and 16.
/// </summary>
internal static class TiffFiles
{
    static TiffFiles()
    {
        // LibTiff.NET writes its complaints to the console; Hammock reports an unreadable file its own way.
        Tiff.SetErrorHandler(new Quiet());
    }

    /// <summary>The size and stated resolution (pixels per inch, or null).</summary>
    public static (int Width, int Height, double? PixelsPerInch) Inspect(string path)
    {
        using var tiff = Open(path);
        return (Field(tiff, TiffTag.IMAGEWIDTH), Field(tiff, TiffTag.IMAGELENGTH), Resolution(tiff));
    }

    /// <summary>The picture as premultiplied RGBA bytes, row by row from the top.</summary>
    public static (int Width, int Height, byte[] Rgba) Read(string path)
    {
        using var tiff = Open(path);
        var (width, height) = (Field(tiff, TiffTag.IMAGEWIDTH), Field(tiff, TiffTag.IMAGELENGTH));
        if ((Photometric?)tiff.GetField(TiffTag.PHOTOMETRIC)?[0].ToInt() == Photometric.SEPARATED)
        {
            return (width, height, Cmyk.Read(tiff, width, height));
        }

        var raster = new int[checked(width * height)];
        if (!tiff.RGBAImageOK(out _) || !tiff.ReadRGBAImageOriented(width, height, raster, Orientation.TOPLEFT, stopOnError: true))
        {
            throw new InvalidDataException("LibTiff.NET can't read this kind of TIFF.");
        }

        var rgba = new byte[raster.Length * 4];
        for (var i = 0; i < raster.Length; i++)
        {
            var p = raster[i];
            (rgba[4 * i], rgba[(4 * i) + 1], rgba[(4 * i) + 2], rgba[(4 * i) + 3]) =
                ((byte)Tiff.GetR(p), (byte)Tiff.GetG(p), (byte)Tiff.GetB(p), (byte)Tiff.GetA(p));
        }

        return (width, height, rgba);
    }

    /// <summary>Field value as an int, or a fallback when the file doesn't state it.</summary>
    private static int Optional(Tiff tiff, TiffTag tag, int fallback) =>
        tiff.GetFieldDefaulted(tag)?[0].ToInt() ?? fallback;

    private static Tiff Open(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException("No such file.", path);
        }

        return Tiff.Open(path, "r") ?? throw new InvalidDataException("Not a TIFF file.");
    }

    private static int Field(Tiff tiff, TiffTag tag)
    {
        var value = tiff.GetField(tag)?[0].ToInt() ?? 0;
        return value > 0 ? value : throw new InvalidDataException($"The TIFF has no {tag}.");
    }

    private static double? Resolution(Tiff tiff)
    {
        var x = tiff.GetField(TiffTag.XRESOLUTION)?[0].ToFloat();
        var unit = (ResUnit?)tiff.GetField(TiffTag.RESOLUTIONUNIT)?[0].ToInt() ?? ResUnit.INCH;
        return x is > 0 and { } ppu
            ? unit switch
            {
                ResUnit.INCH => ppu,
                ResUnit.CENTIMETER => ppu * 2.54,
                _ => null,
            }
            : null;
    }

    /// <summary>
    /// CMYK pictures (ink coverage, 0 is none), with an optional transparency channel, in strips or tiles, with
    /// samples interleaved or in planes.
    /// </summary>
    private static class Cmyk
    {
        public static byte[] Read(Tiff tiff, int width, int height)
        {
            var bits = Optional(tiff, TiffTag.BITSPERSAMPLE, 1);
            var samples = Optional(tiff, TiffTag.SAMPLESPERPIXEL, 1);
            if (Optional(tiff, TiffTag.INKSET, (int)InkSet.CMYK) != (int)InkSet.CMYK || samples < 4 || bits is not (8 or 16))
            {
                throw new InvalidDataException("Only 8- and 16-bit CMYK TIFFs are read.");
            }

            var extra = tiff.GetField(TiffTag.EXTRASAMPLES);
            var alphaKind = extra is { Length: > 1 } && samples > 4 ? (ExtraSample)extra[1].ToShortArray()[0] : ExtraSample.UNSPECIFIED;
            var hasAlpha = alphaKind is ExtraSample.ASSOCALPHA or ExtraSample.UNASSALPHA;
            var planar = (PlanarConfig)Optional(tiff, TiffTag.PLANARCONFIG, (int)PlanarConfig.CONTIG) == PlanarConfig.SEPARATE;

            // One plane of 16-bit values per channel read (C, M, Y, K and maybe alpha), however the file stores them.
            var channels = hasAlpha ? 5 : 4;
            var planes = new ushort[channels][];
            for (var c = 0; c < channels; c++)
            {
                planes[c] = new ushort[checked(width * height)];
            }

            if (tiff.IsTiled())
            {
                ReadTiles(tiff, width, height, bits, samples, planar, planes);
            }
            else
            {
                ReadStrips(tiff, width, height, bits, samples, planar, planes);
            }

            var rgba = new byte[planes[0].Length * 4];
            for (var i = 0; i < planes[0].Length; i++)
            {
                // The simple formula of ScreenColours, in premultiplied form when there is transparency.
                // Associated transparency means the inks were already multiplied by it: undo that first.
                var a = hasAlpha ? planes[4][i] / 65535.0 : 1;
                var unmultiply = alphaKind == ExtraSample.ASSOCALPHA && a > 0 ? 1 / a : 1;
                double Ink(ushort v) => Math.Clamp(v / 65535.0 * unmultiply, 0, 1);
                var k = 1 - Ink(planes[3][i]);
                byte Channel(ushort v) => (byte)Math.Round((1 - Ink(v)) * k * a * 255);
                (rgba[4 * i], rgba[(4 * i) + 1], rgba[(4 * i) + 2], rgba[(4 * i) + 3]) =
                    (Channel(planes[0][i]), Channel(planes[1][i]), Channel(planes[2][i]), (byte)Math.Round(a * 255));
            }

            return rgba;
        }

        private static void ReadStrips(Tiff tiff, int width, int height, int bits, int samples, bool planar, ushort[][] planes)
        {
            var line = new byte[tiff.ScanlineSize()];
            for (var c = 0; c < (planar ? planes.Length : 1); c++)
            {
                for (var y = 0; y < height; y++)
                {
                    if (!tiff.ReadScanline(line, y, (short)c))
                    {
                        throw new InvalidDataException("The TIFF is cut short.");
                    }

                    Unpack(line, 0, width, bits, planar ? 1 : samples, planar ? c : -1, planes, y * width);
                }
            }
        }

        private static void ReadTiles(Tiff tiff, int width, int height, int bits, int samples, bool planar, ushort[][] planes)
        {
            var tileWidth = Optional(tiff, TiffTag.TILEWIDTH, 0);
            var tileHeight = Optional(tiff, TiffTag.TILELENGTH, 0);
            if (tileWidth <= 0 || tileHeight <= 0)
            {
                throw new InvalidDataException("The TIFF's tiles have no size.");
            }

            var tile = new byte[tiff.TileSize()];
            var rowBytes = tiff.TileRowSize();
            var tilePlanes = new ushort[planes.Length][];
            for (var c = 0; c < planes.Length; c++)
            {
                tilePlanes[c] = new ushort[tileWidth];
            }

            for (var c = 0; c < (planar ? planes.Length : 1); c++)
            {
                for (var ty = 0; ty < height; ty += tileHeight)
                {
                    for (var tx = 0; tx < width; tx += tileWidth)
                    {
                        if (tiff.ReadTile(tile, 0, tx, ty, 0, (short)c) < 0)
                        {
                            throw new InvalidDataException("The TIFF is cut short.");
                        }

                        for (var row = 0; row < tileHeight && ty + row < height; row++)
                        {
                            Unpack(tile, row * rowBytes, tileWidth, bits, planar ? 1 : samples, planar ? c : -1, tilePlanes, 0);
                            var count = Math.Min(tileWidth, width - tx);
                            for (var p = 0; p < planes.Length; p++)
                            {
                                if (!planar || p == c)
                                {
                                    Array.Copy(tilePlanes[p], 0, planes[p], ((ty + row) * width) + tx, count);
                                }
                            }
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Spreads one row of samples into the planes as 16-bit values. With <paramref name="onlyPlane"/> set the row
        /// holds that one channel; otherwise <paramref name="stride"/> samples per pixel, the first ones C, M, Y, K
        /// and (when wanted) alpha.
        /// </summary>
        private static void Unpack(byte[] row, int start, int count, int bits, int stride, int onlyPlane, ushort[][] planes, int at)
        {
            var bytes = bits / 8;
            for (var x = 0; x < count; x++)
            {
                for (var s = 0; s < (onlyPlane >= 0 ? 1 : planes.Length); s++)
                {
                    var offset = start + (((x * stride) + s) * bytes);
                    if (offset + bytes > row.Length)
                    {
                        return;
                    }

                    // LibTiff.NET hands samples over in the machine's byte order.
                    var value = bits == 16 ? BitConverter.ToUInt16(row, offset) : (ushort)(row[offset] * 257);
                    planes[onlyPlane >= 0 ? onlyPlane : s][at + x] = value;
                }
            }
        }
    }

    private sealed class Quiet : TiffErrorHandler
    {
        public override void ErrorHandler(Tiff tif, string method, string format, params object[] args)
        {
        }

        public override void ErrorHandlerExt(Tiff tif, object clientData, string method, string format, params object[] args)
        {
        }

        public override void WarningHandler(Tiff tif, string method, string format, params object[] args)
        {
        }

        public override void WarningHandlerExt(Tiff tif, object clientData, string method, string format, params object[] args)
        {
        }
    }
}
