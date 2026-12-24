using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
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

    /// <summary>
    /// How colours look on screen while soft-proofing (View > Proof Colours), or null for the plain screen colours of
    /// <see cref="ScreenColours"/>. Sources that proof give their pictures proofed too.
    /// </summary>
    IColourProof? Proof => null;

    /// <summary>
    /// While soft-proofing, what proofing layers that blend takes (ADR 0051): the same sources in the design's own colours,
    /// and the profile's inks. Null proofs colour by colour only.
    /// </summary>
    (IRenderSources Plain, IInks Inks)? InkProof => null;

    /// <summary>Drawn looks kept between redraws (ADR 0047), or null to draw each look every time.</summary>
    LookPictures? Looks => null;

    /// <summary>
    /// For a canvas someone is working on: looks that take long show a stand-in at once and are drawn in the background
    /// (ADR 0050). Null draws every look in full before going on, as exports, print and thumbnails need.
    /// </summary>
    LiveLooks.Pass? Live => null;
}

/// <summary>Colours as they will print, shown on screen: soft-proofing through a print profile (Phase 4, step 7).</summary>
public interface IColourProof
{
    /// <summary><paramref name="colour"/> as it will print, in sRGB, with <paramref name="opacity"/> as alpha.</summary>
    SKColorF Show(Colour colour, double opacity = 1);
}

/// <summary>Sources with no pictures at all: every picture draws as a placeholder.</summary>
public sealed class NoSources : IRenderSources
{
    public static NoSources Instance { get; } = new();

    public SourceImage? Asset(string asset) => null;

    public SourceImage? Art(CardId card) => null;

    public LaidOutText? Text(TextOp text) => null;
}
