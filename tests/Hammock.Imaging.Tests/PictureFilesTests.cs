using BitMiracle.LibTiff.Classic;
using Hammock.Model.Units;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.Imaging.Tests;

public sealed class PictureFilesTests : IDisposable
{
    private static readonly SKColor Red = new(255, 0, 0);
    private static readonly SKColor Blue = new(0, 0, 255);

    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void A_png_tells_its_size_and_resolution()
    {
        using var bitmap = TestPictures.Halves(Red, Blue, 120, 60);
        var path = Write("badge.png", TestPictures.PngAt(bitmap, 600));

        var info = PictureFiles.Inspect(path);

        Assert.Equal((120, 60), (info.PixelWidth, info.PixelHeight));
        Assert.Equal(600, info.PixelsPerInch, 0);
        Assert.True(info.StatesResolution);
        Assert.Equal(120.0 / 600 * 25.4, info.Width.Millimetres, 1);
    }

    [Fact]
    public void A_picture_that_states_no_resolution_is_taken_as_300_ppi()
    {
        using var bitmap = TestPictures.Halves(Red, Blue, 30, 30);
        var path = Write("plain.png", TestPictures.Encode(bitmap, SKEncodedImageFormat.Png));

        var info = PictureFiles.Inspect(path);

        Assert.Equal(300, info.PixelsPerInch);
        Assert.False(info.StatesResolution);
    }

    [Theory]
    [InlineData(1, 450, 450)]
    [InlineData(2, 100, 254)]
    [InlineData(0, 72, 300)] // units 0 is only an aspect ratio
    public void A_jpegs_jfif_header_gives_its_resolution(byte units, ushort density, double ppi)
    {
        using var bitmap = TestPictures.Halves(Red, Blue, 30, 30);
        var path = Write("photo.jpg", TestPictures.JpegWithJfif(bitmap, units, density));

        Assert.Equal(ppi, PictureFiles.Inspect(path).PixelsPerInch, 1);
    }

    [Fact]
    public void A_jpeg_without_jfif_takes_its_resolution_from_exif()
    {
        using var bitmap = TestPictures.Halves(Red, Blue, 30, 30);
        var path = Write("camera.jpg", TestPictures.JpegWithExif(bitmap, orientation: 1, ppi: 240));

        Assert.Equal(240, PictureFiles.Inspect(path).PixelsPerInch, 1);
    }

    [Fact]
    public void A_photo_is_turned_upright_as_the_camera_asks()
    {
        // Stored on its side: left half red, right half blue, with the camera's "turn a quarter clockwise to view".
        using var bitmap = TestPictures.Halves(Red, Blue, 40, 20);
        var path = Write("photo.jpg", TestPictures.JpegWithExif(bitmap, orientation: 6));

        var info = PictureFiles.Inspect(path);
        var read = PictureFiles.Read(path, maxSide: 1000);

        Assert.Equal((20, 40), (info.PixelWidth, info.PixelHeight));
        Assert.Equal((20, 40), (read.Image.Width, read.Image.Height));
        AssertNear(Red, Pixel(read.Image, 10, 5));
        AssertNear(Blue, Pixel(read.Image, 10, 35));
    }

    [Fact]
    public void A_big_picture_is_shrunk_and_still_prints_at_its_own_size()
    {
        using var bitmap = TestPictures.Halves(Red, Blue, 2000, 1000);
        var path = Write("big.png", TestPictures.PngAt(bitmap, 600));

        var read = PictureFiles.Read(path, maxSide: 500);

        Assert.Equal((500, 250), (read.Image.Width, read.Image.Height));
        Assert.Equal(150, read.PixelsPerInch, 0);
    }

    [Fact]
    public void A_small_picture_is_never_enlarged()
    {
        using var bitmap = TestPictures.Halves(Red, Blue, 40, 20);
        var path = Write("small.png", TestPictures.Encode(bitmap, SKEncodedImageFormat.Png));

        var read = PictureFiles.Read(path, maxSide: 4000);

        Assert.Equal((40, 20), (read.Image.Width, read.Image.Height));
        Assert.Equal(300, read.PixelsPerInch, 1);
    }

    [Theory]
    [InlineData("colours.png", SKEncodedImageFormat.Png)]
    [InlineData("colours.jpg", SKEncodedImageFormat.Jpeg)]
    [InlineData("colours.webp", SKEncodedImageFormat.Webp)]
    public void Pictures_skia_reads_keep_their_colours(string name, SKEncodedImageFormat format)
    {
        using var bitmap = TestPictures.Halves(Red, Blue, 40, 20);
        var path = Write(name, TestPictures.Encode(bitmap, format));

        var read = PictureFiles.Read(path, maxSide: 1000);

        AssertNear(Red, Pixel(read.Image, 5, 10));
        AssertNear(Blue, Pixel(read.Image, 35, 10));
    }

    [Fact]
    public void A_tiff_reads_with_its_colours_transparency_and_resolution()
    {
        var path = _folder.Sub("emblem.tif");
        TestPictures.Tiff(path, 40, 20, (x, _) => x < 20 ? Red : new SKColor(0, 0, 255, 0), alpha: true, resolution: (100, ResUnit.CENTIMETER));

        var info = PictureFiles.Inspect(path);
        var read = PictureFiles.Read(path, maxSide: 1000);

        Assert.Equal((40, 20), (info.PixelWidth, info.PixelHeight));
        Assert.Equal(254, info.PixelsPerInch, 1);
        AssertNear(Red, Pixel(read.Image, 5, 10));
        Assert.Equal(0, Pixel(read.Image, 35, 10).Alpha);
    }

    [Theory]
    [InlineData(false, 8, false, false)]
    [InlineData(false, 16, false, false)]
    [InlineData(true, 8, true, false)]
    [InlineData(true, 16, false, true)]
    [InlineData(true, 16, true, true)]
    public void Colour_and_cmyk_tiffs_read_at_either_depth_in_strips_or_tiles(bool cmyk, int bits, bool planar, bool tiled)
    {
        // 40 × 20 crosses tile edges (16-pixel tiles); the right half is see-through blue.
        var path = _folder.Sub("art.tif");
        TestPictures.Tiff(path, 40, 20, (x, _) => x < 20 ? Red : new SKColor(0, 0, 255, 128), cmyk, alpha: true, bits: bits, planar: planar, tiled: tiled);

        var read = PictureFiles.Read(path, maxSide: 1000);

        Assert.Equal((40, 20), (read.Image.Width, read.Image.Height));
        AssertNear(Red, Pixel(read.Image, 5, 18));
        AssertNear(new SKColor(0, 0, 255, 128), Pixel(read.Image, 35, 18));
    }

    [Fact]
    public void A_cmyk_tiff_is_shown_in_screen_colours()
    {
        var path = _folder.Sub("print.tif");
        TestPictures.Tiff(path, 20, 20, (_, _) => Red, cmyk: true);

        AssertNear(Red, Pixel(PictureFiles.Read(path, maxSide: 100).Image, 10, 10));
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public void A_photoshop_file_reads_as_its_flattened_picture(bool packed, bool big)
    {
        var picture = PsdPicture.Rgb(30, 20, new SKColor(0x20, 0xA0, 0x60)) with { PixelsPerInch = 600, Packed = packed, Big = big };
        var path = Write("frame.psd", TestPictures.Psd(picture));

        var info = PictureFiles.Inspect(path);
        var read = PictureFiles.Read(path, maxSide: 100);

        Assert.Equal((30, 20), (info.PixelWidth, info.PixelHeight));
        Assert.Equal(600, info.PixelsPerInch, 3);
        AssertNear(new SKColor(0x20, 0xA0, 0x60), Pixel(read.Image, 15, 10));
    }

    [Fact]
    public void A_see_through_photoshop_file_keeps_its_transparency_without_the_white_matte()
    {
        var path = Write("glow.psd", TestPictures.Psd(PsdPicture.Rgb(10, 10, new SKColor(0, 0, 200), alpha: (byte)128)));

        var pixel = Pixel(PictureFiles.Read(path, maxSide: 100).Image, 5, 5);

        Assert.Equal(128, pixel.Alpha);
        AssertNear(new SKColor(0, 0, 200, 128), pixel);
    }

    [Fact]
    public void An_extra_channel_that_is_not_transparency_is_ignored()
    {
        // A saved selection is an extra channel too, but the layer section doesn't call it transparency.
        var picture = PsdPicture.Rgb(10, 10, Red);
        var path = Write("selection.psd", TestPictures.Psd(picture with { Planes = [.. picture.Planes, PsdPicture.Fill(100, 0)] }));

        AssertNear(Red, Pixel(PictureFiles.Read(path, maxSide: 100).Image, 5, 5));
    }

    [Fact]
    public void A_cmyk_photoshop_file_is_shown_in_screen_colours()
    {
        // Photoshop stores ink inverted: 255 is none. Magenta and yellow in full make red.
        var n = 100;
        var picture = new PsdPicture(10, 10, 8, 4, [PsdPicture.Fill(n, 255), PsdPicture.Fill(n, 0), PsdPicture.Fill(n, 0), PsdPicture.Fill(n, 255)]);
        var path = Write("print.psd", TestPictures.Psd(picture));

        AssertNear(Red, Pixel(PictureFiles.Read(path, maxSide: 100).Image, 5, 5));
    }

    [Fact]
    public void Grey_indexed_and_bitmap_photoshop_files_are_read()
    {
        // 16-bit grey keeps its high byte.
        var grey = new PsdPicture(4, 1, 16, 1, [[0x80, 0x00, 0x80, 0xFF, 0x80, 0x00, 0x80, 0x00]]);
        var palette = new byte[768];
        (palette[7], palette[256 + 7], palette[512 + 7]) = (10, 20, 30);
        var indexed = new PsdPicture(2, 1, 8, 2, [[7, 7]]) { Palette = palette };
        var bitmap = new PsdPicture(8, 1, 1, 0, [[0b1000_0000]]);

        AssertNear(new SKColor(0x80, 0x80, 0x80), Pixel(PictureFiles.Read(Write("grey.psd", TestPictures.Psd(grey)), 100).Image, 0, 0));
        AssertNear(new SKColor(10, 20, 30), Pixel(PictureFiles.Read(Write("indexed.psd", TestPictures.Psd(indexed)), 100).Image, 1, 0));
        var bits = PictureFiles.Read(Write("bitmap.psd", TestPictures.Psd(bitmap)), 100).Image;
        AssertNear(SKColors.Black, Pixel(bits, 0, 0));
        AssertNear(SKColors.White, Pixel(bits, 1, 0));
    }

    [Fact]
    public void Transparency_is_kept()
    {
        using var bitmap = TestPictures.Halves(SKColors.Transparent, Red, 10, 10);
        var path = Write("glass.png", TestPictures.Encode(bitmap, SKEncodedImageFormat.Png));

        Assert.Equal(0, Pixel(PictureFiles.Read(path, maxSide: 100).Image, 2, 5).Alpha);
    }

    [Theory]
    [InlineData("broken.png")]
    [InlineData("broken.jpg")]
    [InlineData("broken.tif")]
    [InlineData("broken.psd")]
    public void A_damaged_file_says_it_cannot_be_read(string name)
    {
        var path = _folder.Sub(name);
        File.WriteAllText(path, "this is not a picture");

        Assert.Throws<UnreadablePictureException>(() => PictureFiles.Inspect(path));
        Assert.Throws<UnreadablePictureException>(() => PictureFiles.Read(path, maxSide: 100));
    }

    [Fact]
    public void A_photoshop_file_cut_short_says_it_cannot_be_read()
    {
        var whole = TestPictures.Psd(PsdPicture.Rgb(30, 20, Red));
        var path = Write("cut.psd", whole[..(whole.Length - 40)]);

        Assert.Throws<UnreadablePictureException>(() => PictureFiles.Read(path, maxSide: 100));
    }

    [Theory]
    [InlineData("gone.png")]
    [InlineData("gone.tif")]
    [InlineData("gone.psd")]
    public void A_missing_file_says_it_cannot_be_read(string name)
    {
        var path = _folder.Sub(name);

        var error = Assert.Throws<UnreadablePictureException>(() => PictureFiles.Read(path, maxSide: 100));
        Assert.Equal(path, error.Path);
    }

    [Theory]
    [InlineData("drawing.svg")]
    [InlineData("notes.txt")]
    [InlineData("no-extension")]
    public void Only_the_kinds_of_picture_it_knows_are_read(string name)
    {
        var path = _folder.Sub(name);
        File.WriteAllText(path, "<svg/>");

        Assert.False(PictureFiles.CanRead(path));
        Assert.Throws<UnreadablePictureException>(() => PictureFiles.Inspect(path));
    }

    [Fact]
    public void The_kinds_it_reads_are_listed_in_lower_case_with_their_dot()
    {
        Assert.All(PictureFiles.Extensions, e => Assert.Matches("^\\.[a-z]+$", e));
        Assert.Contains(".psd", PictureFiles.Extensions);
        Assert.True(PictureFiles.CanRead("FRAME.PSD"));
    }

    private string Write(string name, byte[] bytes)
    {
        var path = _folder.Sub(name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static SKColor Pixel(SKImage image, int x, int y)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb()));
        Assert.True(image.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0));
        return bitmap.GetPixel(x, y);
    }

    private static void AssertNear(SKColor expected, SKColor actual)
    {
        const int Tolerance = 12;
        var near = Math.Abs(expected.Red - actual.Red) <= Tolerance
            && Math.Abs(expected.Green - actual.Green) <= Tolerance
            && Math.Abs(expected.Blue - actual.Blue) <= Tolerance
            && Math.Abs(expected.Alpha - actual.Alpha) <= Tolerance;
        Assert.True(near, $"Expected about {expected}, got {actual}");
    }
}
