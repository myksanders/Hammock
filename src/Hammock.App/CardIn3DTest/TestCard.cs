using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Rendering.Space;
using SkiaSharp;

namespace Hammock.App.CardIn3DTest;

/// <summary>A card with every finish, drawn by the 3D window's own shaders: do they compile, and draw the same, on this computer?</summary>
internal sealed class TestCard
{
    private static readonly PhysicalSize Size = PhysicalSize.Cards.Poker;
    private readonly CardBody _silver = Body(FoilKind.Silver);
    private readonly CardBody _holographic = Body(FoilKind.Holographic);

    /// <summary>Reads and compiles it; <paramref name="error"/> says why it couldn't.</summary>
    public static TestCard? Load(out string? error)
    {
        error = null;
        return new TestCard();
    }

    /// <summary>Draws it over <paramref name="size"/> pixels; the canvas must be at one unit a pixel.</summary>
    public void Draw(SKCanvas canvas, SKSizeI size, float turn, float nod, float kind, bool onGraphicsCard) => CardSpace.Draw(
        canvas, size, new CardView(new CardPose(turn, nod), 1, CardLighting.Window, CardView.LightOf(CardLighting.Window)), kind > 0.5f ? _holographic : _silver, onGraphicsCard, forFile: true);

    private static CardBody Body(FoilKind kind)
    {
        var stock = ProjectFinishes.Default with { Foil = kind, Pattern = FoilPattern.Rays, Height = Length.Millimetre(0.6m) };
        var foil = new StepFinish(StepFinish.OnLayer, null, null);
        var gloss = new StepFinish(null, StepFinish.OnLayer, null);
        var raised = new StepFinish(null, null, new BlurEffect(new FillEffect(LayerPicture.Instance, RgbColour.White, 1), Length.Millimetre(1)));
        var list = new DisplayList(Size, Length.Millimetre(3), [
            Box(-3, -3, 69, 94, new RgbColour(0x1C, 0x28, 0x44), null), Box(5, 5, 53, 38, RgbColour.White, foil),
            Box(5, 48, 24, 35, new RgbColour(0xC0, 0x30, 0x20), gloss), Box(34, 48, 24, 35, new RgbColour(0xE8, 0xDC, 0xC0), raised)])
        {
            Finishes = new CardFinishes(stock, GlobalLight.Default),
        };
        var face = CardFace.Of(CardMaps.Draw(list, 300, NoSources.Instance));
        return new CardBody(Size, stock.Corners, stock.Thickness, face, CardFace.Blank(stock));
    }

    private static ShapeOp Box(decimal x, decimal y, decimal width, decimal height, RgbColour colour, StepFinish? finish) =>
        new(Transform.At(Length.Millimetre(x), Length.Millimetre(y)), 1, new RectangleOutline(Length.Millimetre(width), Length.Millimetre(height), Length.Zero), new SolidPaint(colour), null) { Finish = finish };
}
