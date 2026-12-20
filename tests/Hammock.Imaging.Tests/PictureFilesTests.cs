using Hammock.Model.Units;
using Hammock.Tests.Shared;
using ImageMagick;
using SkiaSharp;

namespace Hammock.Imaging.Tests;

public sealed class PictureFilesTests : IDisposable
{
    private readonly TempFolder _folder = new();

    public void Dispose() => _folder.Dispose();

    [Fact]
    public void A_picture_tells_its_size_and_resolution()
    {
        var path = Write("badge.png", Solid(MagickColors.Red, 120, 60, ppi: 600));

        var info = PictureFiles.Inspect(path);

        Assert.Equal((120, 60), (info.PixelWidth, info.PixelHeight));
        Assert.Equal(600, info.PixelsPerInch, 0);
        Assert.True(info.StatesResolution);
        Assert.False(info.IsCmyk);
        Assert.Equal(120.0 / 600 * 25.4, info.Width.Millimetres, 2);
    }

    [Fact]
    public void A_picture_that_states_no_resolution_is_taken_as_300_ppi()
    {
        var path = Write("plain.png", Solid(MagickColors.Red, 30, 30, ppi: null));

        var info = PictureFiles.Inspect(path);

        Assert.Equal(300, info.PixelsPerInch);
        Assert.False(info.StatesResolution);
    }

    [Fact]
    public void A_resolution_in_pixels_per_centimetre_is_turned_into_inches()
    {
        using var image = Solid(MagickColors.Red, 30, 30, ppi: null);
        image.Density = new Density(100, 100, DensityUnit.PixelsPerCentimeter);
        var path = Write("metric.tif", image);

        Assert.Equal(254, PictureFiles.Inspect(path).PixelsPerInch, 1);
    }

    [Fact]
    public void A_big_picture_is_shrunk_and_still_prints_at_its_own_size()
    {
        var path = Write("big.png", Solid(MagickColors.Red, 2000, 1000, ppi: 600));

        var read = PictureFiles.Read(path, maxSide: 500);

        Assert.Equal((500, 250), (read.Image.Width, read.Image.Height));
        Assert.Equal(150, read.PixelsPerInch, 1);
    }

    [Fact]
    public void A_small_picture_is_never_enlarged()
    {
        var path = Write("small.png", Solid(MagickColors.Red, 40, 20, ppi: 300));

        var read = PictureFiles.Read(path, maxSide: 4000);

        Assert.Equal((40, 20), (read.Image.Width, read.Image.Height));
        Assert.Equal(300, read.PixelsPerInch, 1);
    }

    [Theory]
    [InlineData("colours.png")]
    [InlineData("colours.jpg")]
    [InlineData("colours.webp")]
    [InlineData("colours.tif")]
    public void Each_kind_of_picture_reads_with_its_colours(string name)
    {
        var path = Write(name, Halves(MagickColors.Red, MagickColors.Blue, 40, 20));

        var read = PictureFiles.Read(path, maxSide: 1000);

        AssertNear(SKColors.Red, Pixel(read.Image, 5, 10));
        AssertNear(SKColors.Blue, Pixel(read.Image, 35, 10));
    }

    [Fact]
    public void A_photo_is_turned_upright_as_the_camera_asks()
    {
        // Stored on its side: left half red, right half blue, with the camera's "turn a quarter clockwise to view".
        using var image = Halves(MagickColors.Red, MagickColors.Blue, 40, 20);
        image.Orientation = Orientation.RightTop;
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, (ushort)6);
        image.SetProfile(exif);
        var path = Write("photo.jpg", image);

        var info = PictureFiles.Inspect(path);
        var read = PictureFiles.Read(path, maxSide: 1000);

        Assert.Equal((20, 40), (info.PixelWidth, info.PixelHeight));
        Assert.Equal((20, 40), (read.Image.Width, read.Image.Height));
        AssertNear(SKColors.Red, Pixel(read.Image, 10, 5));
        AssertNear(SKColors.Blue, Pixel(read.Image, 10, 35));
    }

    [Theory]
    [InlineData("print.tif")]
    [InlineData("print.jpg")]
    public void A_cmyk_picture_is_shown_in_screen_colours(string name)
    {
        using var image = new MagickImage(new MagickColor(0, Quantum.Max, Quantum.Max, 0, Quantum.Max), 20, 20);
        var path = Write(name, image);

        var info = PictureFiles.Inspect(path);
        var red = Pixel(PictureFiles.Read(path, maxSide: 100).Image, 10, 10);

        Assert.True(info.IsCmyk);
        Assert.True(red is { Red: > 200, Green: < 90, Blue: < 90 }, $"Got {red}");
    }

    [Fact]
    public void A_photoshop_file_reads_as_its_flattened_image()
    {
        // Photoshop saves the flattened picture first and the layers after it.
        using var layers = new MagickImageCollection
        {
            Solid(MagickColors.Lime, 30, 20, ppi: 300),
            Solid(MagickColors.Red, 30, 20, ppi: 300),
            Solid(MagickColors.Blue, 30, 20, ppi: 300),
        };
        var path = _folder.Sub("frame.psd");
        layers.Write(path, MagickFormat.Psd);

        var info = PictureFiles.Inspect(path);
        var read = PictureFiles.Read(path, maxSide: 100);

        Assert.Equal((30, 20), (info.PixelWidth, info.PixelHeight));
        AssertNear(SKColors.Lime, Pixel(read.Image, 15, 10));
    }

    [Fact]
    public void Transparency_is_kept()
    {
        var path = Write("glass.png", Solid(MagickColors.Transparent, 10, 10, ppi: 300));

        Assert.Equal(0, Pixel(PictureFiles.Read(path, maxSide: 100).Image, 5, 5).Alpha);
    }

    [Theory]
    [InlineData("broken.png")]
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
    public void A_missing_file_says_it_cannot_be_read()
    {
        var path = _folder.Sub("gone.png");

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

    private string Write(string name, MagickImage image)
    {
        var path = _folder.Sub(name);
        image.Write(path);
        return path;
    }

    private static MagickImage Solid(MagickColor colour, uint width, uint height, double? ppi)
    {
        var image = new MagickImage(colour, width, height);
        if (ppi is { } value)
        {
            image.Density = new Density(value, value, DensityUnit.PixelsPerInch);
        }

        return image;
    }

    private static MagickImage Halves(MagickColor left, MagickColor right, uint width, uint height)
    {
        var image = new MagickImage(left, width, height);
        using var half = new MagickImage(right, width / 2, height);
        image.Composite(half, (int)(width / 2), 0, CompositeOperator.Copy);
        return image;
    }

    private static SKColor Pixel(SKImage image, int x, int y)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb()));
        Assert.True(image.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0));
        return bitmap.GetPixel(x, y);
    }

    private static void AssertNear(SKColor expected, SKColor actual)
    {
        const int tolerance = 12;
        var near = Math.Abs(expected.Red - actual.Red) <= tolerance
            && Math.Abs(expected.Green - actual.Green) <= tolerance
            && Math.Abs(expected.Blue - actual.Blue) <= tolerance
            && Math.Abs(expected.Alpha - actual.Alpha) <= tolerance;
        Assert.True(near, $"Expected about {expected}, got {actual}");
    }
}
