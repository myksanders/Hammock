using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

/// <summary>The outlines shape nodes make (Phase 5, step 4), measured in points.</summary>
public sealed class LookShapeTests
{
    // Against a square layer 20 pt across, its corner at (10, 10).
    private static (double Left, double Top, double Right, double Bottom) Reach(Effect effect) =>
        EffectMeasure.Reach(effect, new LayerBoxes(new RectD(10, 10, 20, 20)));

    private static Length Pt(decimal points) => Length.Point(points);

    // A 20 pt square at (10, 10).
    private static readonly DrawOp[] Square =
        [new ShapeOp(Transform.At(Pt(10), Pt(10)), 1, new RectangleOutline(Pt(20), Pt(20), Length.Zero), new SolidPaint(RgbColour.Black), null)];

    private static SKPath Of(LookShape shape, IReadOnlyList<DrawOp>? layer = null) => LookShapes.Path(shape, layer ?? Square, NoSources.Instance);

    private static void Bounds(SKPath path, float left, float top, float right, float bottom)
    {
        var b = path.TightBounds;
        Assert.Equal(left, b.Left, 2);
        Assert.Equal(top, b.Top, 2);
        Assert.Equal(right, b.Right, 2);
        Assert.Equal(bottom, b.Bottom, 2);
    }

    [Fact]
    public void The_layers_shape_is_its_outline_where_it_is_placed()
    {
        using var path = Of(LayerShape.Instance);
        Bounds(path, 10, 10, 30, 30);
        Assert.True(path.Contains(20, 20));
    }

    [Fact]
    public void An_offset_moves_the_outline_out_with_round_corners_or_in_with_sharp_ones()
    {
        using var grown = Of(new OffsetShape(LayerShape.Instance, Pt(3)));
        Bounds(grown, 7, 7, 33, 33);
        Assert.True(grown.Contains(8, 20));
        Assert.False(grown.Contains(7.5f, 7.5f)); // the corner is rounded: 3.5 pt from the square's corner

        using var shrunk = Of(new OffsetShape(LayerShape.Instance, Pt(-3)));
        Bounds(shrunk, 13, 13, 27, 27);
        Assert.True(shrunk.Contains(13.2f, 13.2f));
    }

    [Fact]
    public void Round_corners_cut_off_each_corner_and_keep_the_sides()
    {
        using var round = Of(new RoundShape(LayerShape.Instance, Pt(5)));
        Bounds(round, 10, 10, 30, 30);
        Assert.False(round.Contains(10.5f, 10.5f));
        Assert.True(round.Contains(10.5f, 20));
    }

    [Theory]
    [InlineData(LookCombine.Union, true, true, true)]
    [InlineData(LookCombine.Subtract, true, false, false)]
    [InlineData(LookCombine.Intersect, false, true, false)]
    public void Combining_keeps_where_either_the_first_alone_or_both_cover(LookCombine mode, bool firstOnly, bool both, bool secondOnly)
    {
        // The second is a band 10 pt wide along the square's edge: the square's middle is the first's alone.
        var second = new OutlineShape(LayerShape.Instance, Pt(10));
        using var combined = Of(new CombineShape(LayerShape.Instance, second, mode));

        Assert.Equal(firstOnly, combined.Contains(20, 20));
        Assert.Equal(both, combined.Contains(12, 20));
        Assert.Equal(secondOnly, combined.Contains(33, 20));
    }

    [Fact]
    public void An_outline_is_a_band_as_wide_as_asked_centred_on_the_edge()
    {
        using var band = Of(new OutlineShape(LayerShape.Instance, Pt(4)));
        Bounds(band, 8, 8, 32, 32);
        Assert.True(band.Contains(11.5f, 20));
        Assert.False(band.Contains(20, 20));
    }

    [Fact]
    public void A_filled_shape_draws_its_outline_in_its_colour()
    {
        var fill = new ShapeFillEffect(new OffsetShape(LayerShape.Instance, Pt(3)), new RgbColour(0, 0, 255), 0.5);
        using var image = EffectRaster.Render(fill, Square, new RectD(0, 0, 40, 40), 4, NoSources.Instance);
        using var bitmap = SKBitmap.FromImage(image);

        var inside = bitmap.GetPixel(8 * 4, 20 * 4);
        Assert.Equal(255, inside.Blue);
        Assert.InRange(inside.Alpha, 126, 129);
        Assert.Equal(0, bitmap.GetPixel(5 * 4, 20 * 4).Alpha);
    }

    [Fact]
    public void A_filled_shape_reaches_as_far_as_its_outline_grows()
    {
        Assert.Equal((3.0, 3.0, 3.0, 3.0), Reach(new ShapeFillEffect(new OffsetShape(LayerShape.Instance, Pt(3)), RgbColour.Black, 1)));
        Assert.Equal((1.0, 1.0, 1.0, 1.0), Reach(new ShapeFillEffect(new OutlineShape(LayerShape.Instance, Pt(2)), RgbColour.Black, 1)));
        Assert.Equal(default, Reach(new ShapeFillEffect(new OffsetShape(LayerShape.Instance, Pt(-3)), RgbColour.Black, 1)));
    }
}
