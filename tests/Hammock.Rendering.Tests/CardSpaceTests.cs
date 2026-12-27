using Hammock.Model.Templates;
using Hammock.Rendering.Space;
using Hammock.Tests.Shared;
using SkiaSharp;
using static Hammock.Rendering.Tests.FinishedCards;

namespace Hammock.Rendering.Tests;

/// <summary>A card drawn in 3D (ADR 0064), on the processor: a card of 20 × 30 mm, red in front and blue behind.</summary>
public sealed class CardSpaceTests
{
    private static readonly RgbColour Blue = new(0x20, 0x40, 0xC0);
    private static readonly SKSizeI Size = new(200, 300);
    private static readonly CardFace RedFront = CardFace.Of(Maps(null, Box(-3, -3, 26, 36, Red)));
    private static readonly CardFace BlueBack = CardFace.Of(Maps(null, Box(-3, -3, 26, 36, Blue)));

    [Fact]
    public void Facing_you_the_card_fills_most_of_the_picture_with_its_corners_cut_round_and_nothing_round_it()
    {
        using var picture = Draw(Body(), new CardPose(0, 0));
        var (left, top, right, bottom) = Around(picture);

        // Seven tenths of the height, and in the middle.
        Assert.InRange(bottom - top, 210, 220);
        Assert.InRange((bottom - top) / (double)(right - left), 1.48, 1.52);
        Assert.InRange(left + right, 198, 202);
        Assert.Equal(255, picture.GetPixel(100, 150).Alpha);
        Assert.Equal(0, picture.GetPixel(left, top).Alpha);
        Assert.True(picture.GetPixel(left + 20, top + 1).Alpha > 200);
        Assert.True(IsRed(picture.GetPixel(100, 150)));
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1.2, true)]
    [InlineData(1.9, false)]
    [InlineData(Math.PI, false)]
    [InlineData(2 * Math.PI, true)]
    [InlineData(-3, false)]
    public void Turned_past_its_edge_it_shows_its_back(double turn, bool front)
    {
        using var picture = Draw(Body(), new CardPose(turn, 0));
        Assert.Equal(front, IsRed(picture.GetPixel(100, 150)));
        Assert.Equal(!front, new CardPose(turn, 0).ShowsBack);
    }

    [Fact]
    public void The_back_reads_from_left_to_right_as_a_real_ones_does()
    {
        var back = CardFace.Of(Maps(null, Box(-3, -3, 26, 36, Blue), Box(-3, -3, 10, 36, Red)));
        using var picture = Draw(Body() with { Back = back }, new CardPose(Math.PI, 0));

        Assert.True(IsRed(picture.GetPixel(50, 150)));
        Assert.False(IsRed(picture.GetPixel(150, 150)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(Math.PI)]
    public void Tipped_down_the_side_that_shows_faces_down_whichever_it_is(double turn)
    {
        // What faces down has its top nearer to you, so the top is wider.
        using var picture = Draw(Body(), new CardPose(turn, 0.6));
        var (_, top, _, bottom) = Around(picture);

        Assert.True(Wide(picture, top + 25) > Wide(picture, bottom - 25) + 4);
    }

    [Fact]
    public void Turned_to_the_right_its_left_side_is_nearer()
    {
        using var picture = Draw(Body(), new CardPose(0.6, 0));
        var (left, _, right, _) = Around(picture);

        Assert.True(High(picture, left + 12) > High(picture, right - 12) + 4);
    }

    [Fact]
    public void Seen_from_the_edge_it_is_as_thick_as_the_card()
    {
        // 3 mm thick: a tenth of its height.
        using var picture = Draw(Body() with { Thickness = Mm(3) }, new CardPose((Math.PI / 2) - 0.002, 0));
        var (left, top, right, bottom) = Around(picture);

        Assert.InRange((right - left) / (double)(bottom - top), 0.08, 0.13);
    }

    [Fact]
    public void Its_shadow_falls_away_from_the_light_and_moves_with_it()
    {
        var pose = new CardPose(0, 0);
        using var fromLeft = Draw(Body(), pose, CardBackdrop.Shadow, new LightAngle(-0.7, 0.4));
        using var fromRight = Draw(Body(), pose, CardBackdrop.Shadow, new LightAngle(0.7, 0.4));

        // Beside the card, below its middle.
        Assert.True(fromLeft.GetPixel(182, 190).Alpha > fromLeft.GetPixel(18, 190).Alpha + 40);
        Assert.True(fromRight.GetPixel(18, 190).Alpha > fromRight.GetPixel(182, 190).Alpha + 40);
        Assert.Equal(0, fromLeft.GetPixel(182, 190).Red);
    }

    [Fact]
    public void Foil_changes_with_every_tilt_and_paper_hardly()
    {
        var foil = CardFace.Of(Maps(ProjectFinishes.Default with { Foil = FoilKind.Silver }, Box(-3, -3, 26, 36, RgbColour.White, Foil)));
        var paper = CardFace.Of(Maps(null, Box(-3, -3, 26, 36, RgbColour.White)));

        Assert.True(Range(foil) > 90, $"{Range(foil)}");
        Assert.True(Range(paper) < 30, $"{Range(paper)}");

        static int Range(CardFace face)
        {
            List<int> seen = [];
            for (var turn = -0.3; turn <= 0.3; turn += 0.1)
            {
                using var picture = Draw(new CardBody(FinishedCards.Size, Mm(3), Mm(0.3m), face, face), new CardPose(turn, 0));
                seen.Add(picture.GetPixel(100, 150).Green);
            }

            return seen.Max() - seen.Min();
        }
    }

    [Fact]
    public void Holographic_foil_breaks_the_light_into_colours_and_plain_foil_doesnt()
    {
        Assert.True(Colourful(FoilKind.Holographic) > 60, $"{Colourful(FoilKind.Holographic)}");
        Assert.True(Colourful(FoilKind.Silver) < 20, $"{Colourful(FoilKind.Silver)}");

        static double Colourful(FoilKind kind)
        {
            var face = CardFace.Of(Maps(ProjectFinishes.Default with { Foil = kind, Pattern = FoilPattern.Cracked }, Box(-3, -3, 26, 36, RgbColour.White, Foil)));
            using var picture = Draw(new CardBody(FinishedCards.Size, Mm(3), Mm(0.3m), face, face), new CardPose(0.2, 0.1));
            return Enumerable.Range(60, 180).Select(y => picture.GetPixel(100, y)).Average(p => Math.Max(p.Red, Math.Max(p.Green, p.Blue)) - Math.Min(p.Red, Math.Min(p.Green, p.Blue)));
        }
    }

    [Fact]
    public void Something_raised_catches_the_light_on_the_side_towards_it()
    {
        var raised = CardFace.Of(Maps(ProjectFinishes.Default with { Height = Mm(1.5m) }, Box(-3, -3, 26, 36, new RgbColour(0x80, 0x80, 0x80)), Box(5, 5, 10, 20, new RgbColour(0x80, 0x80, 0x80), Raised)));
        using var picture = Draw(new CardBody(FinishedCards.Size, Mm(3), Mm(0.3m), raised, raised), new CardPose(0, 0), light: new LightAngle(-0.9, 0));

        // The middle of the left and the right edge of what is raised, 5 and 15 mm across the card.
        Assert.True(picture.GetPixel(65, 150).Green > picture.GetPixel(135, 150).Green + 12);
    }

    [Fact]
    public void The_hollow_between_two_raised_things_is_darker_than_open_paper()
    {
        var grey = new RgbColour(0x80, 0x80, 0x80);
        var raised = CardFace.Of(Maps(ProjectFinishes.Default with { Height = Mm(0.6m) }, Box(-3, -3, 26, 36, grey), Box(4, 5, 5.5m, 20, grey, Raised), Box(10.5m, 5, 5.5m, 20, grey, Raised)));
        using var picture = Draw(new CardBody(FinishedCards.Size, Mm(3), Mm(0.3m), raised, raised), new CardPose(0, 0), light: new LightAngle(0, 0));

        // Halfway between the two, and well away from them, 1.5 mm across the card.
        Assert.True(picture.GetPixel(100, 150).Green < picture.GetPixel(40, 150).Green - 4);
    }

    [Fact]
    public void Zooming_keeps_the_card_in_shape_and_a_shift_moves_it()
    {
        using var small = Draw(Body(), new CardPose(0, 0), zoom: 0.5);
        var (left, top, right, bottom) = Around(small);
        Assert.InRange(bottom - top, 104, 111);

        var view = new CardView(default, 0.5, CardLighting.Studio, CardView.LightOf(CardLighting.Studio), CardBackdrop.None) { Shift = (0.1, -0.1) };
        using var moved = Picture(CardPictures.Draw(view, Size, Body(), cancel: TestContext.Current.CancellationToken));
        Assert.Equal((left + 30, top - 30, right + 30, bottom - 30), Around(moved));
    }

    [Theory]
    [InlineData(CardLighting.Studio, -0.42, 0.12)]
    [InlineData(CardLighting.Window, 0.3, -0.2)]
    [InlineData(CardLighting.Lamp, -0.3, 0.25)]
    public void A_card_with_every_finish_looks_as_approved(CardLighting lighting, double turn, double tip)
    {
        var stock = ProjectFinishes.Default with { Foil = lighting == CardLighting.Studio ? FoilKind.Gold : FoilKind.Holographic, Pattern = lighting == CardLighting.Lamp ? FoilPattern.Cracked : FoilPattern.Rays, Height = Mm(0.6m) };
        var front = CardFace.Of(Maps(stock, Box(-3, -3, 26, 36, new RgbColour(0x1C, 0x28, 0x44)), Box(2, 2, 16, 12, RgbColour.White, Foil), Box(2, 16, 7, 12, Red, Gloss), Box(11, 16, 7, 12, new RgbColour(0xE8, 0xDC, 0xC0), Raised)));
        var view = new CardView(new CardPose(turn, tip), 1, lighting, CardView.LightOf(lighting));
        using var picture = SKImage.FromPixelCopy(new SKImageInfo(280, 360, SKColorType.Rgba8888, SKAlphaType.Premul), CardPictures.Draw(view, new SKSizeI(280, 360), new CardBody(FinishedCards.Size, Mm(2), Mm(0.4m), front, BlueBack), cancel: TestContext.Current.CancellationToken));

        GoldenImage.Check($"space-{lighting.ToString().ToLowerInvariant()}", picture);
    }

    private static CardBody Body() => new(FinishedCards.Size, Mm(3), Mm(0.3m), RedFront, BlueBack);

    private static SKBitmap Draw(CardBody card, CardPose pose, CardBackdrop backdrop = CardBackdrop.None, LightAngle? light = null, double zoom = 1) =>
        Picture(CardPictures.Draw(new CardView(pose, zoom, CardLighting.Studio, light ?? CardView.LightOf(CardLighting.Studio), backdrop), Size, card, finer: 1, cancel: TestContext.Current.CancellationToken));

    private static SKBitmap Picture(byte[] pixels)
    {
        using var image = SKImage.FromPixelCopy(new SKImageInfo(Size.Width, Size.Height, SKColorType.Rgba8888, SKAlphaType.Premul), pixels);
        return SKBitmap.FromImage(image);
    }

    private static bool IsRed(SKColor c) => c.Red > c.Blue + 40;

    private static (int Left, int Top, int Right, int Bottom) Around(SKBitmap picture)
    {
        var there = (from y in Enumerable.Range(0, picture.Height) from x in Enumerable.Range(0, picture.Width) where picture.GetPixel(x, y).Alpha > 127 select (x, y)).ToList();
        return (there.Min(p => p.x), there.Min(p => p.y), there.Max(p => p.x) + 1, there.Max(p => p.y) + 1);
    }

    private static int Wide(SKBitmap picture, int y) => Enumerable.Range(0, picture.Width).Count(x => picture.GetPixel(x, y).Alpha > 127);

    private static int High(SKBitmap picture, int x) => Enumerable.Range(0, picture.Height).Count(y => picture.GetPixel(x, y).Alpha > 127);
}
