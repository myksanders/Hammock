using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.Imaging.Tests;

public sealed class ShrunkPicturesTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private string Cache => _temp.Sub("cache");

    private string Art(string name, SKColor colour, int width = 800, int height = 400, double ppi = 400)
    {
        using var bitmap = TestPictures.Halves(colour, colour, width, height);
        var path = _temp.Sub(name);
        File.WriteAllBytes(path, TestPictures.PngAt(bitmap, ppi));
        return path;
    }

    [Fact]
    public void Art_is_shrunk_once_and_then_read_from_the_copy_with_its_resolution()
    {
        var path = Art("dragon.png", SKColors.Red);
        var shrunk = new ShrunkPictures(Cache);

        var first = shrunk.Read(path, 200);
        Assert.Equal((200, 100), (first.Image.Width, first.Image.Height));
        Assert.Equal(100, first.PixelsPerInch, 2); // 800 px at 400 ppi is 2 in; 200 px over 2 in
        Assert.Single(Directory.GetFiles(Cache, "*.png"));

        var again = new ShrunkPictures(Cache).Read(path, 200);
        Assert.Equal((200, 100, 100.0), (again.Image.Width, again.Image.Height, Math.Round(again.PixelsPerInch, 2)));
        Assert.Single(Directory.GetFiles(Cache, "*.png"));
    }

    [Fact]
    public void A_changed_original_is_read_afresh_not_from_the_old_copy()
    {
        var path = Art("dragon.png", SKColors.Red);
        var shrunk = new ShrunkPictures(Cache);
        shrunk.Read(path, 64);

        Art("dragon.png", SKColors.Blue, 600, 600);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(5));
        var redrawn = shrunk.Read(path, 64);

        using var pixels = SKBitmap.FromImage(redrawn.Image);
        Assert.Equal(SKColors.Blue, pixels.GetPixel(10, 10));
        Assert.Equal(2, Directory.GetFiles(Cache, "*.png").Length);
    }

    [Fact]
    public void Copies_used_longest_ago_go_when_the_cache_is_full()
    {
        var shrunk = new ShrunkPictures(Cache, limit: 1);

        shrunk.Read(Art("a.png", SKColors.Red), 64);
        shrunk.Read(Art("b.png", SKColors.Green), 64);

        Assert.True(Directory.GetFiles(Cache, "*.png").Length <= 1);
    }
}
