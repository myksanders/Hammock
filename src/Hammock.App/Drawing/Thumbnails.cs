using Avalonia.Media.Imaging;
using Hammock.Rendering;
using SkiaSharp;

namespace Hammock.App.Drawing;

/// <summary>
/// The project's pictures drawn small, for choosing among them. A picture not read yet has none until the cache says it is.
/// Used from the UI thread.
/// </summary>
internal sealed class Thumbnails(PictureCache pictures)
{
    private const int Side = 96;

    private readonly Dictionary<string, (SourceImage Source, Bitmap Small)> _made = [];

    public Bitmap? Of(string asset)
    {
        if (pictures.Get(asset, Side) is not { } source)
        {
            return null;
        }

        if (_made.TryGetValue(asset, out var made) && ReferenceEquals(made.Source, source))
        {
            return made.Small;
        }

        var scale = Math.Min(1.0, (double)Side / Math.Max(source.Image.Width, source.Image.Height));
        var info = new SKImageInfo(Math.Max(1, (int)(source.Image.Width * scale)), Math.Max(1, (int)(source.Image.Height * scale)), SKColorType.Rgba8888, SKAlphaType.Premul);
        using var surface = SKSurface.Create(info);
        if (surface is null)
        {
            return null;
        }

        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawImage(source.Image, new SKRect(0, 0, info.Width, info.Height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = data.AsStream();
        var small = new Bitmap(stream);
        _made[asset] = (source, small);
        return small;
    }
}
