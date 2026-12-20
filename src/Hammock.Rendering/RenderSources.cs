using Hammock.Evaluation;
using Hammock.Model;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>A decoded picture and its resolution, which sets its natural size on the card.</summary>
public sealed record SourceImage(SKImage Image, double PixelsPerInch = SourceImage.DefaultPixelsPerInch)
{
    /// <summary>Print resolution, assumed when a file doesn't say.</summary>
    public const double DefaultPixelsPerInch = 300;
}

/// <summary>
/// Where the pictures and fonts a display list needs come from. Rendering never reads files itself: the caller
/// decides how pictures are found, decoded and cached (steps 6 and 7), and lays text out (<c>Hammock.Text</c>).
/// </summary>
public interface IRenderSources
{
    /// <summary>The text frame laid out into glyph outlines, or null when there is nothing to lay it out with.</summary>
    LaidOutText? Text(TextOp text);

    /// <summary>The project picture at <paramref name="asset"/>, or null when it can't be found.</summary>
    SourceImage? Asset(string asset);

    /// <summary>The art linked to <paramref name="card"/>, or null when it has none or it can't be found.</summary>
    SourceImage? Art(CardId card);
}

/// <summary>Sources with no pictures at all: every picture draws as a placeholder.</summary>
public sealed class NoSources : IRenderSources
{
    public static NoSources Instance { get; } = new();

    public SourceImage? Asset(string asset) => null;

    public SourceImage? Art(CardId card) => null;

    public LaidOutText? Text(TextOp text) => null;
}
