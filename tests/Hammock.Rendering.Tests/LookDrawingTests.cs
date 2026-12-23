using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

/// <summary>How looks are drawn on screen (ADR 0047): node by node, at the canvas's own pixels, and kept between redraws.</summary>
public sealed class LookDrawingTests
{
    private static Length Mm(decimal mm) => Length.Millimetre(mm);

    private static readonly ShapeOp Panel = new(Transform.At(Mm(6), Mm(8)), 1, new RectangleOutline(Mm(51), Mm(22), Mm(2)),
        new SolidPaint(RgbColour.White), Stroke.Solid(new RgbColour(0x1B, 0x2A, 0x49), Mm(0.4m)));

    private static DisplayList Card(DrawOp op) => new(PhysicalSize.Cards.Poker, Mm(3), [op]);

    private static readonly Effect Unchanged = new BlendEffect(EmptyPicture.Instance, LayerPicture.Instance, LookBlend.Normal, 1);

    // The most any channel of any pixel differs, 0–255.
    private static int Worst(SKImage a, SKImage b)
    {
        using var x = SKBitmap.FromImage(a);
        using var y = SKBitmap.FromImage(b);
        var worst = 0;
        for (var row = 0; row < x.Height; row++)
        {
            for (var col = 0; col < x.Width; col++)
            {
                var (p, q) = (x.GetPixel(col, row), y.GetPixel(col, row));
                worst = Math.Max(worst, Math.Max(Math.Abs(p.Red - q.Red), Math.Max(Math.Abs(p.Green - q.Green), Math.Abs(p.Blue - q.Blue))));
            }
        }

        return worst;
    }

    private static int Differing(SKImage a, SKImage b)
    {
        using var x = SKBitmap.FromImage(a);
        using var y = SKBitmap.FromImage(b);
        return Enumerable.Range(0, x.Height).Sum(row => Enumerable.Range(0, x.Width).Count(col => x.GetPixel(col, row) != y.GetPixel(col, row)));
    }

    [Theory]
    [InlineData(150)]
    [InlineData(97.3)]
    public void A_layer_through_a_look_that_changes_nothing_draws_as_without_one_pixel_for_pixel(double dpi)
    {
        using var plain = SkiaRenderer.Render(Card(Panel), dpi, withBleed: true, NoSources.Instance);
        using var looked = SkiaRenderer.Render(Card(new EffectOp(Transform.Identity, 1, [Panel], Unchanged)), dpi, withBleed: true, NoSources.Instance);

        // Edge pixels may round differently by one level, drawn into a picture and then copied; nothing more.
        Assert.True(Worst(plain, looked) <= 1);
    }

    [Fact]
    public void A_kept_look_is_drawn_once_and_found_on_the_next_redraw()
    {
        var kept = new LookPictures();
        var sources = new KeptLooks(kept);
        var look = Card(new EffectOp(Transform.Identity, 1, [Panel], new BlurEffect(LayerPicture.Instance, Mm(1))));

        using var first = SkiaRenderer.Render(look, 150, withBleed: true, sources);
        using var second = SkiaRenderer.Render(look, 150, withBleed: true, sources);
        using var other = SkiaRenderer.Render(look with { Ops = [new EffectOp(Transform.Identity, 1, [Panel], new BlurEffect(LayerPicture.Instance, Mm(2)))] }, 150, withBleed: true, sources);

        Assert.Equal(2, kept.Drawn);
        Assert.Equal(0, Differing(first, second));
        Assert.NotEqual(0, Differing(first, other));
    }

    private sealed class KeptLooks(LookPictures kept) : IRenderSources
    {
        public LookPictures Looks => kept;

        public LaidOutText? Text(TextOp text) => null;

        public SourceImage? Asset(string asset) => null;

        public SourceImage? Art(Hammock.Model.CardId card) => null;
    }
}
