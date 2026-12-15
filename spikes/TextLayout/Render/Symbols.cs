using SkiaSharp;
using Svg.Skia;

namespace Hammock.Spikes.TextLayout.Render;

/// <summary>Named inline graphics loaded from SVG files (vector all the way to the PDF).</summary>
public sealed class SymbolLibrary : IDisposable
{
    private readonly Dictionary<string, (SKSvg Svg, SKPicture Picture)> _symbols = new(StringComparer.Ordinal);

    public SymbolLibrary(string folder)
    {
        foreach (var file in Directory.GetFiles(folder, "*.svg"))
        {
            var svg = new SKSvg();
            var picture = svg.Load(file) ?? throw new InvalidOperationException($"Cannot load {file}");
            _symbols[Path.GetFileNameWithoutExtension(file)] = (svg, picture);
        }
    }

    public ISet<string> Ids => _symbols.Keys.ToHashSet();

    public void Draw(SKCanvas canvas, string id, SKRect rect)
    {
        var picture = _symbols[id].Picture;
        var bounds = picture.CullRect;
        canvas.Save();
        canvas.Translate(rect.Left, rect.Top);
        canvas.Scale(rect.Width / bounds.Width, rect.Height / bounds.Height);
        canvas.Translate(-bounds.Left, -bounds.Top);
        canvas.DrawPicture(picture);
        canvas.Restore();
    }

    public void Dispose()
    {
        foreach (var (svg, picture) in _symbols.Values)
        {
            picture.Dispose();
            svg.Dispose();
        }
    }
}
