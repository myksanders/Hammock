using Hammock.Model.Units;

namespace Hammock.Imaging;

/// <summary>
/// What a picture file holds, read from its header without decoding it: its size in pixels and the resolution it
/// is meant to print at, which together give its natural size on the card.
/// </summary>
/// <param name="PixelWidth">Width in pixels, after any rotation the file asks for.</param>
/// <param name="PixelHeight">Height in pixels, after any rotation the file asks for.</param>
/// <param name="PixelsPerInch">The resolution the file states, or 300 when it states none.</param>
/// <param name="StatesResolution">Whether the file states a resolution at all.</param>
/// <param name="IsCmyk">Whether the pixels are stored as CMYK (shown on screen converted to RGB).</param>
public sealed record PictureInfo(int PixelWidth, int PixelHeight, double PixelsPerInch, bool StatesResolution, bool IsCmyk)
{
    /// <summary>The width the picture prints at when placed at its own resolution.</summary>
    public Length Width => Length.From(PixelWidth / PixelsPerInch, LengthUnit.Inch);

    /// <summary>The height the picture prints at when placed at its own resolution.</summary>
    public Length Height => Length.From(PixelHeight / PixelsPerInch, LengthUnit.Inch);
}

/// <summary>A picture file that can't be read: missing, damaged, or not a picture Hammock knows.</summary>
public sealed class UnreadablePictureException(string path, string reason, Exception? inner = null)
    : Exception($"Can't read the picture {path}: {reason}", inner)
{
    public string Path { get; } = path;
}
