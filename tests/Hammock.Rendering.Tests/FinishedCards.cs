using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Rendering.Tests;

/// <summary>Small cards of 20 × 30 mm with finishes, for the tests of cards for 3D (ADR 0063).</summary>
internal static class FinishedCards
{
    internal const double Dpi = 254; // ten pixels a millimetre

    internal static readonly PhysicalSize Size = new(Mm(20), Mm(30));
    internal static readonly RgbColour Red = new(0xC0, 0x30, 0x20);

    internal static Length Mm(decimal mm) => Length.Millimetre(mm);

    internal static ShapeOp Box(decimal x, decimal y, decimal width, decimal height, RgbColour colour, StepFinish? finish = null) =>
        new(Transform.At(Mm(x), Mm(y)), 1, new RectangleOutline(Mm(width), Mm(height), Length.Zero), new SolidPaint(colour), null) { Finish = finish };

    internal static readonly StepFinish Foil = new(StepFinish.OnLayer, null, null);
    internal static readonly StepFinish Gloss = new(null, StepFinish.OnLayer, null);

    // Rounded off over a millimetre each way.
    internal static readonly StepFinish Raised = new(null, null, new BlurEffect(new FillEffect(LayerPicture.Instance, RgbColour.White, 1), Mm(1)));

    internal static DisplayList Card(ProjectFinishes? stock, params DrawOp[] ops) =>
        new(Size, Mm(3), [Box(-3, -3, 26, 36, RgbColour.White), .. ops]) { Finishes = stock is null ? null : new CardFinishes(stock, GlobalLight.Default) };

    internal static CardMaps Maps(ProjectFinishes? stock, params DrawOp[] ops) => CardMaps.Draw(Card(stock, ops), Dpi, NoSources.Instance);

    internal static int At(CardMaps maps, double x, double y) => ((int)(y * 10) * maps.Width) + (int)(x * 10);

    internal static (byte R, byte G, byte B) Pixel(byte[] rgb, int at) => (rgb[at * 3], rgb[(at * 3) + 1], rgb[(at * 3) + 2]);
}
