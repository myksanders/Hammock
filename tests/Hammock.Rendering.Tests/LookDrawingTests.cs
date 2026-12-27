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

    private static readonly RectD Area = new(0, 0, 200, 120);

    private static BlurEffect Blurred(decimal mm) => new BlurEffect(LayerPicture.Instance, Mm(mm));

    [Fact]
    public void A_kept_look_dropped_while_it_is_drawn_stays_whole_until_the_drawing_lets_it_go()
    {
        // Room for one picture: each new one drops the one before.
        using var kept = new LookPictures(maxBytes: 1);
        var sources = new KeptLooks(kept);
        var drawing = kept.Get(Blurred(1), [Panel], Area, 1, sources);
        using (kept.Get(Blurred(2), [Panel], Area, 1, sources))
        {
            Assert.Equal(1, kept.Count);
        }

        // Dropped, but still being drawn: whole, and its pixels readable.
        Assert.NotEqual(IntPtr.Zero, drawing.Image.Handle);
        using (var pixels = SKBitmap.FromImage(drawing.Image))
        {
            Assert.Equal(200, pixels.Width);
        }

        // Freed as the drawing lets go, not left to the garbage collector.
        drawing.Dispose();
        Assert.Equal(IntPtr.Zero, drawing.Image.Handle);
    }

    [Fact]
    public void A_kept_look_nobody_is_drawing_is_freed_as_soon_as_it_is_dropped()
    {
        using var kept = new LookPictures(maxBytes: 1);
        var sources = new KeptLooks(kept);
        var first = kept.Get(Blurred(1), [Panel], Area, 1, sources);
        first.Dispose();
        Assert.NotEqual(IntPtr.Zero, first.Image.Handle);

        using (kept.Get(Blurred(2), [Panel], Area, 1, sources))
        {
            Assert.Equal(IntPtr.Zero, first.Image.Handle);
        }
    }

    [Fact]
    public void Closing_the_kept_looks_frees_them_and_keeps_no_more_while_drawings_finish()
    {
        var kept = new LookPictures();
        var sources = new KeptLooks(kept);
        var idle = kept.Get(Blurred(1), [Panel], Area, 1, sources);
        idle.Dispose();
        var drawing = kept.Get(Blurred(2), [Panel], Area, 1, sources);

        kept.Dispose();
        Assert.Equal(0, kept.Count);
        Assert.Equal(IntPtr.Zero, idle.Image.Handle);
        Assert.NotEqual(IntPtr.Zero, drawing.Image.Handle);
        drawing.Dispose();
        Assert.Equal(IntPtr.Zero, drawing.Image.Handle);

        // A drawing after closing still gets its picture, which isn't kept.
        var late = kept.Get(Blurred(3), [Panel], Area, 1, sources);
        Assert.Equal(0, kept.Count);
        late.Dispose();
        Assert.Equal(IntPtr.Zero, late.Image.Handle);
    }

    [Fact]
    public void A_kept_look_is_drawn_again_once_a_picture_it_uses_has_been_read()
    {
        using var kept = new LookPictures();
        using var sources = new ReferenceCards.Sources();
        var look = Card(new EffectOp(Transform.Identity, 1, [Panel], new AssetEffect("icons/gem.png", new PictureLay(LookFit.Tile, Mm(5), 0, Length.Zero, Length.Zero))));

        using var before = SkiaRenderer.Render(look, 150, withBleed: true, new KeptLooks(kept));
        using var after = SkiaRenderer.Render(look, 150, withBleed: true, new KeptLooks(kept) { Pictures = sources });
        using var again = SkiaRenderer.Render(look, 150, withBleed: true, new KeptLooks(kept) { Pictures = sources });

        Assert.Equal(2, kept.Drawn);
        Assert.NotEqual(0, Differing(before, after));
        Assert.Equal(0, Differing(after, again));
    }

    private sealed class KeptLooks(LookPictures kept) : IRenderSources
    {
        public ReferenceCards.Sources? Pictures { get; init; }

        public LookPictures Looks => kept;

        public LaidOutText? Text(TextOp text) => null;

        public SourceImage? Asset(string asset) => Pictures?.Asset(asset);

        public SourceImage? Art(Hammock.Model.CardId card) => null;
    }
}
