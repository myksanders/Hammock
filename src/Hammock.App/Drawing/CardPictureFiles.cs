using System.Globalization;
using Hammock.Imaging;
using Hammock.Rendering.Space;
using SkiaSharp;

namespace Hammock.App.Drawing;

/// <summary>Writes pictures of a card in 3D (ADR 0064): one, a looping GIF, or a folder of pictures for a video program.</summary>
internal static class CardPictureFiles
{
    // How many pictures are drawn, packed and written at once.
    private const int AtOnce = 6;

    /// <summary>One PNG.</summary>
    public static async Task WritePictureAsync(string path, CardView view, SKSizeI size, CardBody card, ICardPainter3D painter, CancellationToken cancel)
    {
        var pixels = await painter.DrawAsync(view, size, card, cancel);
        await WriteAsync(path, temporary => WritePng(temporary, pixels, size), cancel);
    }

    /// <summary>A GIF of <paramref name="views"/> that goes round for ever, each shown for <paramref name="hundredths"/> of a second.</summary>
    public static async Task WriteGifAsync(string path, IReadOnlyList<CardView> views, int hundredths, SKSizeI size, CardBody card, ICardPainter3D painter, IProgress<int> progress, CancellationToken cancel)
    {
        await WriteAsync(path, async temporary =>
        {
            await using var file = File.Create(temporary);
            using var gif = new GifWriter(file, size.Width, size.Height, hundredths);
            var drawing = new Queue<Task<byte[]>>();
            try
            {
                for (var i = 0; i < views.Count; i++)
                {
                    while (drawing.Count < AtOnce && i + drawing.Count < views.Count)
                    {
                        drawing.Enqueue(painter.DrawAsync(views[i + drawing.Count], size, card, cancel));
                    }

                    var pixels = await drawing.Dequeue();
                    await Task.Run(() => gif.Add(pixels), cancel);
                    progress.Report(i + 1);
                }

                await Task.Run(gif.Finish, cancel);
            }
            finally
            {
                await Task.WhenAll(drawing).ContinueWith(_ => { }, TaskScheduler.Default);
            }
        }, cancel);
    }

    /// <summary>A PNG for each of <paramref name="views"/>, numbered from 1, in <paramref name="folder"/>.</summary>
    public static async Task WritePicturesAsync(string folder, string name, IReadOnlyList<CardView> views, SKSizeI size, CardBody card, ICardPainter3D painter, IProgress<int> progress, CancellationToken cancel)
    {
        Directory.CreateDirectory(folder);
        var writing = new List<Task>();
        var done = 0;
        try
        {
            for (var i = 0; i < views.Count; i++)
            {
                if (writing.Count >= AtOnce)
                {
                    var written = await Task.WhenAny(writing);
                    writing.Remove(written);
                    await written;
                    progress.Report(++done);
                }

                writing.Add(WritePictureAsync(Path.Combine(folder, $"{name}_{(i + 1).ToString("0000", CultureInfo.InvariantCulture)}.png"), views[i], size, card, painter, cancel));
            }

            foreach (var picture in writing)
            {
                await picture;
                progress.Report(++done);
            }
        }
        finally
        {
            await Task.WhenAll(writing).ContinueWith(_ => { }, TaskScheduler.Default);
        }
    }

    private static void WritePng(string path, byte[] pixels, SKSizeI size)
    {
        using var colours = SKColorSpace.CreateSrgb();
        using var picture = SKImage.FromPixelCopy(new SKImageInfo(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Premul, colours), pixels);
        using var png = picture.Encode(SKEncodedImageFormat.Png, 100) ?? throw new IOException();
        using var file = File.Create(path);
        png.SaveTo(file);
    }

    private static Task WriteAsync(string path, Action<string> write, CancellationToken cancel) => WriteAsync(path, temporary => Task.Run(() => write(temporary), cancel), cancel);

    // Beside its place first, so that stopping half way leaves neither half a file nor one less than there was.
    private static async Task WriteAsync(string path, Func<string, Task> write, CancellationToken cancel)
    {
        var temporary = path + ".part";
        try
        {
            await write(temporary);
            cancel.ThrowIfCancellationRequested();
            File.Move(temporary, path, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
