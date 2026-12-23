using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

/// <summary>What each image and colour node does to pixels (Phase 5, step 4), drawn at 4 pixels a point.</summary>
public sealed class EffectNodeTests
{
    private const double Scale = 4;

    private static readonly Effect Layer = LayerPicture.Instance;

    private static Length Pt(decimal points) => Length.Point(points);

    // A 20 pt square at (10, 10), filled with a colour, in an area 40 pt square.
    private static ShapeOp Square(Colour colour, double opacity = 1) =>
        new(Transform.At(Pt(10), Pt(10)), opacity, new RectangleOutline(Pt(20), Pt(20), Length.Zero), new SolidPaint(colour), null);

    private static SKColor At(Effect effect, double x, double y, Colour? colour = null, double opacity = 1)
    {
        using var image = EffectRaster.Render(effect, [Square(colour ?? new RgbColour(200, 40, 40), opacity)], new RectD(0, 0, 40, 40), Scale, NoSources.Instance);
        using var bitmap = SKBitmap.FromImage(image);
        return bitmap.GetPixel((int)(x * Scale), (int)(y * Scale));
    }

    private static void Near(SKColor expected, SKColor actual, int within = 2)
    {
        Assert.True(Math.Abs(expected.Red - actual.Red) <= within && Math.Abs(expected.Green - actual.Green) <= within
            && Math.Abs(expected.Blue - actual.Blue) <= within && Math.Abs(expected.Alpha - actual.Alpha) <= within,
            $"Expected about {expected}, found {actual}.");
    }

    [Fact]
    public void The_distance_field_finds_the_nearest_pixel_of_the_set_as_a_brute_force_search_does()
    {
        var random = new Random(7);
        var (width, height) = (37, 23);
        var set = Enumerable.Range(0, width * height).Select(_ => random.NextDouble() < 0.03).ToArray();

        var (distance, nearest) = DistanceField.Of(set, width, height);

        for (var i = 0; i < set.Length; i++)
        {
            var (x, y) = (i % width, i / width);
            var best = Enumerable.Range(0, set.Length).Where(j => set[j]).Min(j => Math.Sqrt(Math.Pow((j % width) - x, 2) + Math.Pow((j / width) - y, 2)));
            Assert.Equal(best, distance[i], 4);
            Assert.True(set[nearest[i]]);
            Assert.Equal(best, Math.Sqrt(Math.Pow((nearest[i] % width) - x, 2) + Math.Pow((nearest[i] / width) - y, 2)), 4);
        }
    }

    [Fact]
    public void Grow_covers_as_far_as_its_amount_and_rounds_the_corners()
    {
        var grown = new GrowEffect(Layer, Pt(2));

        Assert.Equal(255, At(grown, 8.5, 20).Alpha); // 1.5 pt out from the left edge
        Assert.Equal(0, At(grown, 7.4, 20).Alpha); // 2.6 pt out
        Near(new SKColor(200, 40, 40), At(grown, 8.5, 20)); // in the colour it grew from
        Assert.Equal(0, At(grown, 8.4, 8.4).Alpha); // past the corner by 2.3 pt on the diagonal: rounded off
    }

    [Fact]
    public void Shrink_uncovers_as_far_as_its_amount()
    {
        var shrunk = new GrowEffect(Layer, Pt(-2));

        Assert.Equal(0, At(shrunk, 11.5, 20).Alpha); // 1.5 pt in
        Assert.Equal(255, At(shrunk, 12.6, 20).Alpha); // 2.6 pt in
    }

    [Fact]
    public void Distance_inside_is_black_at_the_edge_and_white_at_its_range()
    {
        var distance = new DistanceEffect(Layer, Pt(5), Outside: false);

        Assert.InRange(At(distance, 10.2, 20).Red, 0, 20);
        Assert.InRange(At(distance, 12.5, 20).Red, 110, 145);
        Assert.Equal(255, At(distance, 20, 20).Red);
        Assert.Equal(0, At(distance, 5, 20).Alpha);
    }

    [Fact]
    public void Distance_outside_fades_from_the_edge_to_clear_at_its_range()
    {
        var distance = new DistanceEffect(Layer, Pt(5), Outside: true);

        Assert.Equal(255, At(distance, 20, 20).Alpha);
        Assert.InRange(At(distance, 7.5, 20).Alpha, 110, 145);
        Assert.Equal(0, At(distance, 4, 20).Alpha);
    }

    [Fact]
    public void Invert_turns_colours_over_and_keeps_coverage_even_where_it_is_half()
    {
        Near(new SKColor(55, 215, 215, 255), At(new InvertEffect(Layer), 20, 20));
        Near(new SKColor(55, 215, 215, 128), At(new InvertEffect(Layer), 20, 20, opacity: 0.5));
    }

    [Fact]
    public void Levels_left_as_they_are_change_nothing_even_where_coverage_is_half()
    {
        Near(new SKColor(200, 40, 40, 128), At(new LevelsEffect(Layer, 0, 1, 1), 20, 20, opacity: 0.5));
        Near(new SKColor(255, 0, 0), At(new LevelsEffect(Layer, 40 / 255.0, 200 / 255.0, 1), 20, 20));
    }

    [Fact]
    public void Threshold_makes_each_point_black_or_white_by_its_brightness()
    {
        Near(SKColors.Black, At(new ThresholdEffect(Layer, 0.5), 20, 20)); // a dark red
        Near(SKColors.White, At(new ThresholdEffect(Layer, 0.5), 20, 20, RgbColour.White));
    }

    [Fact]
    public void Curves_lift_the_tones_they_name_and_leave_black_and_white_alone()
    {
        var grey = new RgbColour(128, 128, 128);
        Assert.True(At(new CurvesEffect(Layer, 0, 1, 0), 20, 20, grey).Red > 180);
        Assert.True(At(new CurvesEffect(Layer, 0, -1, 0), 20, 20, grey).Red < 80);
        Near(SKColors.White, At(new CurvesEffect(Layer, 1, 1, 1), 20, 20, RgbColour.White));
        Near(SKColors.Black, At(new CurvesEffect(Layer, 1, 1, 1), 20, 20, RgbColour.Black));
    }

    [Fact]
    public void Hue_turns_colours_round_the_wheel_and_saturation_drains_them()
    {
        var red = new RgbColour(255, 0, 0);
        Near(new SKColor(0, 255, 255), At(new HueSaturationEffect(Layer, 180, 0, 0), 20, 20, red));
        Near(new SKColor(128, 128, 128), At(new HueSaturationEffect(Layer, 0, -1, 0), 20, 20, red), within: 3);
        Near(SKColors.White, At(new HueSaturationEffect(Layer, 0, 0, 1), 20, 20, red));
    }

    [Fact]
    public void A_gradient_map_puts_darks_lights_and_middles_on_its_colours()
    {
        var map = new GradientMapEffect(Layer, new RgbColour(0, 0, 255), new RgbColour(255, 0, 0), new RgbColour(255, 255, 0));

        Near(new SKColor(0, 0, 255), At(map, 20, 20, RgbColour.Black));
        Near(new SKColor(255, 255, 0), At(map, 20, 20, RgbColour.White));
        Near(new SKColor(255, 0, 0), At(map, 20, 20, new RgbColour(128, 128, 128)), within: 4);
    }

    [Fact]
    public void A_mask_keeps_the_picture_where_the_mask_covers_or_where_it_does_not()
    {
        var right = new OffsetEffect(Layer, Pt(10), Length.Zero); // covers x 20–40

        Assert.Equal(0, At(new MaskEffect(Layer, right, false, false), 15, 20).Alpha);
        Assert.Equal(255, At(new MaskEffect(Layer, right, false, false), 25, 20).Alpha);
        Assert.Equal(255, At(new MaskEffect(Layer, right, false, true), 15, 20).Alpha);
        Assert.Equal(0, At(new MaskEffect(Layer, right, false, true), 25, 20).Alpha);
    }

    [Theory]
    [InlineData(LookComposite.InFront, 255, 255, 255)]
    [InlineData(LookComposite.Behind, 255, 255, 255)]
    [InlineData(LookComposite.Inside, 0, 255, 0)]
    [InlineData(LookComposite.Outside, 255, 0, 0)]
    public void Composite_puts_two_pictures_together_by_where_each_covers(LookComposite mode, byte leftOnly, byte both, byte rightOnly)
    {
        var right = new FillEffect(new OffsetEffect(Layer, Pt(10), Length.Zero), RgbColour.Black, 1); // x 20–40
        var composite = new CompositeEffect(Layer, right, mode);

        Assert.Equal(leftOnly, At(composite, 15, 20).Alpha);
        Assert.Equal(both, At(composite, 25, 20).Alpha);
        Assert.Equal(rightOnly, At(composite, 35, 20).Alpha);
        if (mode == LookComposite.InFront)
        {
            Near(new SKColor(200, 40, 40), At(composite, 25, 20));
        }
        else if (mode == LookComposite.Behind)
        {
            Near(SKColors.Black, At(composite, 25, 20));
        }
    }
}
