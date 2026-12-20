using Hammock.Evaluation;

namespace Hammock.Services.Art;

/// <summary>
/// The effective resolution of card art: how many of its pixels fall on each inch of the printed card, once it is
/// filled, fitted or scaled into its frame. Art below <see cref="WarnBelow"/> may print soft.
/// </summary>
public static class ArtResolution
{
    /// <summary>
    /// Below this, art is flagged as too low for print. 300 ppi is the usual target for card printing; a little
    /// below it still prints well, while under 250 softness starts to show.
    /// </summary>
    public const double WarnBelow = 250;

    /// <summary>The effective resolution of art of the given pixel size and resolution in <paramref name="placed"/>'s frame.</summary>
    public static double Effective(PlacedArt placed, double pixelWidth, double pixelHeight, double pixelsPerInch)
    {
        ArgumentNullException.ThrowIfNull(placed);
        var art = placed.Art;
        var box = PicturePlacement.Place(pixelWidth, pixelHeight, pixelsPerInch, art.Width.Points, art.Height.Points, art.Fit, art.Offset, art.Scale);
        var scale = Math.Sqrt(Math.Abs(placed.Placement.Determinant));
        return PicturePlacement.EffectivePpi(pixelWidth, box, scale);
    }

    /// <summary>Whether art at <paramref name="ppi"/> may print soft.</summary>
    public static bool IsLow(double ppi) => ppi > 0 && ppi < WarnBelow;
}
