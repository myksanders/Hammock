using Hammock.Tests.Shared;
using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

public sealed class RendererTests
{
    private static readonly SKRect Box = SKRect.Create(100, 50);

    [Fact]
    public void Text_is_drawn_as_the_outlines_it_was_laid_out_into_in_its_colour()
    {
        // A "glyph" that is a 20 pt square, 10 pt into a frame placed at (20, 30).
        var pt = (double v) => Length.From(v, LengthUnit.Point);
        var square = new PathGeometry([new PathFigure(new LengthPoint(pt(10), pt(10)), [
            new LineSegment(new LengthPoint(pt(30), pt(10))),
            new LineSegment(new LengthPoint(pt(30), pt(30))),
            new LineSegment(new LengthPoint(pt(10), pt(30))),
        ], true)]);
        var style = TextStyle.Default with { Colour = new RgbColour(255, 0, 0) };
        var text = TextOp.Of(Transform.At(pt(20), pt(30)), RichText.Of("x"), style, pt(100), pt(50));
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Zero, [text]);

        using var image = SkiaRenderer.Render(list, 72, withBleed: false, new OneText(square));
        using var bitmap = SKBitmap.FromImage(image);

        Assert.Equal(SKColors.Red, bitmap.GetPixel(40, 50));
        Assert.Equal(SKColors.White, bitmap.GetPixel(25, 35));
    }

    [Theory]
    [InlineData(0.5, 25, 64)] // halfway: a straight blend, a quarter of the way along is a quarter of the way
    [InlineData(0.25, 25, 128)] // a midpoint at a quarter: half and half there
    [InlineData(0.75, 75, 128)]
    public void A_gradients_midpoint_is_where_its_two_colours_are_half_and_half(double midpoint, int x, int red)
    {
        var pt = (double v) => Length.From(v, LengthUnit.Point);
        var gradient = new LinearGradient(new LengthPoint(pt(0), pt(0)), new LengthPoint(pt(100), pt(0)),
            [new GradientStop(0, new RgbColour(0, 0, 0)) { Midpoint = midpoint }, new GradientStop(1, new RgbColour(255, 0, 0))]);
        var shape = new ShapeOp(Transform.Identity, 1, new RectangleOutline(pt(100), pt(10), Length.Zero), gradient, null);
        var list = new DisplayList(new PhysicalSize(pt(100), pt(10)), Length.Zero, [shape]);

        using var image = SkiaRenderer.Render(list, 72, withBleed: false, NoSources.Instance);
        using var bitmap = SKBitmap.FromImage(image);

        Assert.InRange(bitmap.GetPixel(x, 5).Red, red - 6, red + 6);
    }

    [Fact]
    public void Srgb_passes_through_and_opacity_becomes_alpha()
    {
        var colour = ScreenColours.ToSrgb(new RgbColour(255, 0, 51), 0.5);

        Assert.Equal(new SKColorF(1, 0, 0.2f, 0.5f), colour);
    }

    [Fact]
    public void Adobe_rgb_keeps_white_black_and_grey_and_its_green_lies_outside_srgb()
    {
        Assert.Equal(new SKColorF(1, 1, 1, 1), Rounded(ScreenColours.ToSrgb(new RgbColour(255, 255, 255, RgbSpace.AdobeRgb))));
        Assert.Equal(new SKColorF(0, 0, 0, 1), Rounded(ScreenColours.ToSrgb(new RgbColour(0, 0, 0, RgbSpace.AdobeRgb))));
        var grey = ScreenColours.ToSrgb(new RgbColour(128, 128, 128, RgbSpace.AdobeRgb));
        Assert.Equal(grey.Red, grey.Green, 3);
        Assert.Equal(grey.Green, grey.Blue, 3);

        // Adobe RGB's pure green is greener than sRGB can show: it clips to full green with no red.
        var green = ScreenColours.ToSrgb(new RgbColour(0, 255, 0, RgbSpace.AdobeRgb));
        Assert.Equal((0f, 1f), (green.Red, green.Green));
    }

    [Fact]
    public void Cmyk_is_shown_with_the_simple_formula_until_colour_management_arrives()
    {
        Assert.Equal(new SKColorF(1, 1, 1, 1), ScreenColours.ToSrgb(new CmykColour(0, 0, 0, 0)));
        Assert.Equal(new SKColorF(0, 0, 0, 1), ScreenColours.ToSrgb(new CmykColour(0, 0, 0, 100)));
        Assert.Equal(new SKColorF(0, 1, 1, 1), ScreenColours.ToSrgb(new CmykColour(100, 0, 0, 0)));
    }

    [Fact]
    public void Fill_covers_the_box_and_fit_shows_the_whole_picture_centred()
    {
        using var wide = Blank(200, 50);

        Assert.Equal(SKRect.Create(-50, 0, 200, 50), Pictures.Place(wide, 72, Box, ImageFit.Fill, default, 1));
        Assert.Equal(SKRect.Create(0, 12.5f, 100, 25), Pictures.Place(wide, 72, Box, ImageFit.Fit, default, 1));
    }

    [Fact]
    public void Placed_by_hand_a_picture_takes_its_size_from_its_resolution_and_scale()
    {
        using var image = Blank(300, 150);

        // 300 pixels at 300 ppi is one inch, 72 points; at scale 2, 144.
        var place = Pictures.Place(image, 300, Box, ImageFit.Manual, LengthPoint.Mm(-10, 0), 2);

        Assert.Equal(-Length.Millimetre(10).Points, place.Left, 4);
        Assert.Equal(144, place.Width, 4);
        Assert.Equal(72, place.Height, 4);
    }

    [Fact]
    public void An_image_is_sized_from_the_trim_and_bleed_at_the_resolution_asked()
    {
        var list = new DisplayList(PhysicalSize.Cards.Poker, Length.Millimetre(3), []);

        using var trimmed = SkiaRenderer.Render(list, 300, withBleed: false, NoSources.Instance);
        using var bled = SkiaRenderer.Render(list, 300, withBleed: true, NoSources.Instance);

        Assert.Equal((745, 1040), (trimmed.Width, trimmed.Height)); // 63 × 88 mm at 300 dpi is 744.1 × 1039.4: rounded up
        Assert.Equal((815, 1111), (bled.Width, bled.Height));
    }

    [Fact]
    public void Rendering_the_same_list_twice_gives_the_same_pixels()
    {
        using var sources = new ReferenceCards.Sources();
        var list = CardEvaluator.Evaluate(ReferenceCards.Shapes(), ReferenceCards.Card("Unit", 1));

        using var first = SkiaRenderer.Render(list, 100, true, sources);
        using var second = SkiaRenderer.Render(list, 100, true, sources);

        Assert.Equal(Pixels(first), Pixels(second));
    }

    [Fact]
    public void A_changed_card_fails_its_golden_image_and_leaves_the_pictures_to_compare()
    {
        using var sources = new ReferenceCards.Sources();
        var template = ReferenceCards.Variants();
        var changed = template.UpdateLayer(template.Layers[2].Id, l => l with { Transform = l.Transform with { X = l.Transform.X - Length.Millimetre(8) } });
        using var image = SkiaRenderer.Render(CardEvaluator.Evaluate(changed, ReferenceCards.Card("Unit", 1)), 150, true, sources);
        var output = Path.Combine(Path.GetTempPath(), "hammock-golden-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.ThrowsAny<Exception>(() => GoldenImage.Check("variants-unit", image, output, mayApprove: false));
            Assert.Equal(
                ["variants-unit.approved.png", "variants-unit.diff.png", "variants-unit.new.png"],
                Directory.GetFiles(output).Select(Path.GetFileName).Order());
        }
        finally
        {
            Directory.Delete(output, recursive: true);
        }
    }

    private static SKColorF Rounded(SKColorF c) =>
        new(MathF.Round(c.Red, 4), MathF.Round(c.Green, 4), MathF.Round(c.Blue, 4), c.Alpha);

    private static SKImage Blank(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        return SKImage.FromBitmap(bitmap);
    }

    private static byte[] Pixels(SKImage image)
    {
        using var bitmap = SKBitmap.FromImage(image);
        return bitmap.Bytes;
    }

    private sealed class OneText(PathGeometry glyphs) : IRenderSources
    {
        public SourceImage? Asset(string asset) => null;

        public SourceImage? Art(Hammock.Model.CardId card) => null;

        public LaidOutText? Text(TextOp text) => new([new InkedOutline(glyphs, text.Paragraphs[0].Style.Colour)], 1, false, false);
    }
}
