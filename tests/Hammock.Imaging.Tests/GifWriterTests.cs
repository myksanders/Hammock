using SkiaSharp;

namespace Hammock.Imaging.Tests;

/// <summary>The GIFs Hammock writes (ADR 0064), read back by Skia.</summary>
public sealed class GifWriterTests
{
    [Fact]
    public void It_goes_round_for_ever_at_its_own_speed()
    {
        using var gif = Read(Write(20, 10, 4, Plain(20, 10, 200, 0, 0), Plain(20, 10, 0, 200, 0), Plain(20, 10, 0, 0, 200)));

        Assert.Equal((20, 10, 3), (gif.Info.Width, gif.Info.Height, gif.FrameCount));
        Assert.Equal(-1, gif.RepetitionCount);
        Assert.All(gif.FrameInfo, f => Assert.Equal(40, f.Duration));
        Assert.True(Frame(gif, 1)[(20 * 5 * 4) + 1] > 190);
        Assert.True(Frame(gif, 2)[(20 * 5 * 4) + 2] > 190);
    }

    [Fact]
    public void Every_frame_looks_like_its_picture()
    {
        const int Width = 160, Height = 120;
        byte[][] pictures = [.. Enumerable.Range(0, 5).Select(i => Moving(Width, Height, i * 12))];
        using var gif = Read(Write(Width, Height, 5, pictures));
        for (var i = 0; i < pictures.Length; i++)
        {
            // From a little way off, as dots of two colours are meant to be seen.
            var (off, most) = Difference(Soft(pictures[i], Width, Height), Soft(Frame(gif, i), Width, Height));
            Assert.True(off < 2.5, $"frame {i} is off by {off:0.00} on average");
            Assert.True(most < 40, $"frame {i} is off by {most} somewhere");
        }
    }

    [Fact]
    public void What_doesnt_change_is_not_written_again_and_stays_exactly_as_it_was()
    {
        const int Width = 200, Height = 150;
        var still = Moving(Width, Height, 0);
        var moved = (byte[])still.Clone();
        for (var y = 50; y < 70; y++)
        {
            for (var x = 60; x < 90; x++)
            {
                (moved[((y * Width) + x) * 4], moved[(((y * Width) + x) * 4) + 1]) = (255, 0);
            }
        }

        // A shade nobody sees counts as no change.
        for (var i = 0; i < moved.Length; i += 40)
        {
            moved[i] = (byte)Math.Min(moved[i] + 1, 255);
        }

        var once = Write(Width, Height, 5, still);
        var file = Write(Width, Height, 5, still, moved, still, still);
        Assert.True(file.Length < once.Length * 1.2, $"{file.Length} for four, {once.Length} for one");
        using var gif = Read(file);
        Assert.Equal(4, gif.FrameCount);
        var (first, second) = (Frame(gif, 0), Frame(gif, 1));
        for (var i = 0; i < first.Length; i++)
        {
            var (x, y) = (i / 4 % Width, i / 4 / Width);
            if (x is < 60 or >= 90 || y is < 50 or >= 70)
            {
                Assert.Equal(first[i], second[i]);
            }
        }

        Assert.True(second[(((60 * Width) + 75) * 4) + 1] < 10);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(3, 500)]
    [InlineData(700, 500)]
    public void Pictures_of_every_size_come_back_whole(int width, int height)
    {
        // Noise fills the packer's table many times over.
        var random = new Random(5);
        var noise = new byte[width * height * 4];
        for (var i = 0; i < noise.Length; i++)
        {
            noise[i] = i % 4 == 3 ? (byte)255 : (byte)(random.Next(4) * 85);
        }

        using var gif = Read(Write(width, height, 2, noise));
        var (off, most) = Difference(noise, Frame(gif, 0));
        Assert.True(most <= 4, $"{off} on average, {most} at most");
    }

    [Fact]
    public void A_wrong_size_is_refused_and_an_unfinished_one_can_be_left()
    {
        using var file = new MemoryStream();
        using var gif = new GifWriter(file, 10, 10, 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => gif.Add(new byte[10]));
        gif.Add(new byte[400]);
    }

    private static byte[] Write(int width, int height, int hundredths, params byte[][] pictures)
    {
        using var file = new MemoryStream();
        using (var gif = new GifWriter(file, width, height, hundredths))
        {
            foreach (var picture in pictures)
            {
                gif.Add(picture);
            }

            gif.Finish();
        }

        return file.ToArray();
    }

    private static SKCodec Read(byte[] gif)
    {
        using var data = SKData.CreateCopy(gif);
        return SKCodec.Create(data) ?? throw new InvalidOperationException("Not a GIF.");
    }

    private static byte[] Frame(SKCodec gif, int index)
    {
        var info = new SKImageInfo(gif.Info.Width, gif.Info.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        Assert.Equal(SKCodecResult.Success, gif.GetPixels(info, bitmap.GetPixels(), new SKCodecOptions(index)));
        return bitmap.Bytes;
    }

    private static byte[] Plain(int width, int height, byte r, byte g, byte b) => [.. Enumerable.Repeat((byte[])[r, g, b, 255], width * height).SelectMany(p => p)];

    // A soft background with a bright, colourful bar going across it.
    private static byte[] Moving(int width, int height, int at)
    {
        var pixels = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var i = ((y * width) + x) * 4;
                var bar = x >= at + 20 && x < at + 50;
                (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = bar
                    ? ((byte)(255 - (y * 2)), (byte)(y * 2), (byte)((x - at) * 5), (byte)255)
                    : ((byte)(40 + (x / 5)), (byte)(50 + (y / 5)), (byte)(70 + ((x + y) / 8)), (byte)255);
            }
        }

        return pixels;
    }

    // The mean of five pixels each way.
    private static byte[] Soft(byte[] pixels, int width, int height)
    {
        var soft = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            var (x, y, sum, count) = (i / 4 % width, i / 4 / width, 0, 0);
            for (var v = Math.Max(0, y - 2); v < Math.Min(height, y + 3); v++)
            {
                for (var u = Math.Max(0, x - 2); u < Math.Min(width, x + 3); u++)
                {
                    sum += pixels[(((v * width) + u) * 4) + (i % 4)];
                    count++;
                }
            }

            soft[i] = (byte)(sum / count);
        }

        return soft;
    }

    private static (double Average, int Most) Difference(byte[] a, byte[] b)
    {
        Assert.Equal(a.Length, b.Length);
        var differences = a.Zip(b).Select(p => Math.Abs(p.First - p.Second)).ToList();
        return (differences.Average(), differences.Max());
    }
}
