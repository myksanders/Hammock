using Hammock.Model.Templates;

namespace Hammock.Evaluation;

/// <summary>
/// Where a picture goes in its box, in points from the box's top-left: filling it (cropped), fitting inside it
/// (whole), or placed by hand at its own size times a scale. Anything outside the box is clipped when drawn. The
/// screen, exported pictures and the effective resolution all use this, so they agree.
/// </summary>
public static class PicturePlacement
{
    /// <param name="pixelWidth">The picture's width in pixels, upright.</param>
    /// <param name="pixelHeight">The picture's height in pixels, upright.</param>
    /// <param name="ppi">The picture's own resolution, which sets its size when placed by hand.</param>
    public static RectD Place(double pixelWidth, double pixelHeight, double ppi, double boxWidth, double boxHeight, ImageFit fit, LengthPoint offset, double scale)
    {
        double w = pixelWidth, h = pixelHeight;
        switch (fit)
        {
            case ImageFit.Manual:
                var natural = 72 / ppi * scale;
                return new RectD(offset.X.Points, offset.Y.Points, w * natural, h * natural);
            case ImageFit.Fill:
            case ImageFit.Fit:
                var ratio = fit == ImageFit.Fill ? Math.Max(boxWidth / w, boxHeight / h) : Math.Min(boxWidth / w, boxHeight / h);
                var (pw, ph) = (w * ratio, h * ratio);
                return new RectD((boxWidth - pw) / 2, (boxHeight - ph) / 2, pw, ph);
            default:
                throw new NotSupportedException($"No placement for {fit}.");
        }
    }

    /// <summary>
    /// The resolution the picture prints at in its box: its pixels over the size it is printed at, in pixels per
    /// inch. <paramref name="printScale"/> is how much the box itself is scaled on the card (by its own and its
    /// groups' transforms).
    /// </summary>
    public static double EffectivePpi(double pixelWidth, RectD placed, double printScale = 1) =>
        placed.Width > 0 && printScale > 0 ? pixelWidth / (placed.Width * printScale / 72) : 0;

    /// <summary>
    /// The by-hand placement that puts the picture where <paramref name="placed"/> is: what a fill or fit becomes
    /// when the art is first moved or scaled by hand.
    /// </summary>
    public static (LengthPoint Offset, double Scale) AsManual(double pixelWidth, double ppi, RectD placed) =>
        (new LengthPoint(Model.Units.Length.From(placed.X, Model.Units.LengthUnit.Point), Model.Units.Length.From(placed.Y, Model.Units.LengthUnit.Point)),
            placed.Width / (pixelWidth * 72 / ppi));
}
