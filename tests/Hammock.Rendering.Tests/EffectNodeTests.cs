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

    // How high the top edge of a wide box stands, in pixels, in each column well away from its corners: the coverage of
    // the column added up, from inside the box to past its edge. The box is turned a little about the middle of that edge,
    // at the middle of the picture. Upright, it is stood on its side as well, its top to the right.
    private static double[] EdgeHeights(Func<Effect, Effect> look, double turn, bool upright = false, double blur = 0)
    {
        LengthPoint P(int x, int y) => new(Pt(x), Pt(y));
        var box = new PathOutline(new PathGeometry(
            [new PathFigure(P(-35, 0), [new LineSegment(P(35, 0)), new LineSegment(P(35, 40)), new LineSegment(P(-35, 40))], true)]));
        var shape = new ShapeOp(new Transform(Pt(40.03m), Pt(40.02m), turn + (upright ? 90 : 0)), 1, box, new SolidPaint(RgbColour.Black), null);
        Effect input = blur > 0 ? new BlurEffect(Layer, Pt((decimal)blur)) : Layer;
        using var image = EffectRaster.Render(look(input), [shape], new RectD(0, 0, 80, 80), Scale, NoSources.Instance);
        using var bitmap = SKBitmap.FromImage(image);

        byte Coverage(int along, int up) => upright ? bitmap.GetPixel(up, along).Alpha : bitmap.GetPixel(along, 319 - up).Alpha;
        return [.. Enumerable.Range(100, 120).Select(along => Enumerable.Range(80, 160).Sum(up => Coverage(along, up) / 255.0))];
    }

    public static TheoryData<double, double, bool, double> SlantedEdges
    {
        get
        {
            var data = new TheoryData<double, double, bool, double>();
            foreach (var turn in new[] { 0.5, 1.4, 3 })
            {
                foreach (var amount in new[] { 0.05, 0.6, 3 })
                {
                    data.Add(turn, amount, false, 0);
                    data.Add(turn, amount, true, 0);
                }
            }

            data.Add(1.4, 2, false, 1); // a soft edge, as enlarged art has
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(SlantedEdges))]
    public void A_slightly_slanted_edge_grown_or_shrunk_stays_a_straight_line_without_jumps(double turn, double amount, bool upright, double blur)
    {
        var before = EdgeHeights(p => p, turn, upright, blur);
        foreach (var by in new[] { amount, -amount })
        {
            var after = EdgeHeights(p => new GrowEffect(p, Pt((decimal)by)), turn, upright, blur);

            // Everywhere along the edge, it has moved by the same: the amount.
            var moved = after.Zip(before, (a, b) => a - b).ToArray();
            var expected = by * Scale / Math.Cos(turn * Math.PI / 180);
            Assert.All(moved, m => Assert.InRange(m, expected - 0.15, expected + 0.15));

            // From one column to the next it rises or falls by the slant alone: no steps.
            var slant = Math.Tan(turn * Math.PI / 180);
            Assert.All(after.Skip(1).Zip(after, (b, a) => Math.Abs(b - a)), step => Assert.InRange(step, 0, slant + 0.05));
        }
    }

    [Fact]
    public void The_distance_from_a_slightly_slanted_edge_is_as_smooth_as_the_edge()
    {
        // 5 pt up from the edge the distance is a grey, which changes by the slant alone from one column to the next.
        const double Turn = 1.4;
        var shape = new ShapeOp(new Transform(Pt(5), Pt(30), Turn), 1, new RectangleOutline(Pt(70), Pt(40), Length.Zero), new SolidPaint(RgbColour.Black), null);
        using var image = EffectRaster.Render(new DistanceEffect(Layer, Pt(10), LookSide.Outside), [shape], new RectD(0, 0, 80, 80), Scale, NoSources.Instance);
        using var bitmap = SKBitmap.FromImage(image);
        var row = Enumerable.Range(100, 120).Select(x => (int)bitmap.GetPixel(x, 100).Alpha).ToArray();

        // The range is 40 pixels, 6.4 levels each: a jump of half a pixel would be 3.
        Assert.InRange(row[0], 40, 215);
        Assert.All(row.Skip(1).Zip(row, (b, a) => Math.Abs(b - a)), step => Assert.InRange(step, 0, 1));
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(-0.5)]
    [InlineData(2)]
    [InlineData(-2)]
    public void A_level_or_upright_edge_on_a_line_of_pixels_lands_exactly_its_amount_away(double amount)
    {
        // The square's edges are at 10 and 30 pt, on lines between pixels, and half a point is two pixels.
        using var image = EffectRaster.Render(new GrowEffect(Layer, Pt((decimal)amount)), [Square(RgbColour.Black)], new RectD(0, 0, 40, 40), Scale, NoSources.Instance);
        using var bitmap = SKBitmap.FromImage(image);
        var (near, far) = ((int)((10 - amount) * Scale), (int)((30 + amount) * Scale));
        for (var i = 0; i < 160; i++)
        {
            var expected = i >= near && i < far ? 255 : 0;
            Assert.Equal(expected, bitmap.GetPixel(i, 80).Alpha);
            Assert.Equal(expected, bitmap.GetPixel(80, i).Alpha);
        }
    }

    [Fact]
    public void Growing_or_shrinking_by_nothing_gives_the_picture_as_it_was()
    {
        var slanted = new ShapeOp(new Transform(Pt(12), Pt(8), 7), 0.8, new RectangleOutline(Pt(20), Pt(20), Length.Zero), new SolidPaint(new RgbColour(200, 40, 40)), null);
        using var plain = EffectRaster.Render(Layer, [slanted], new RectD(0, 0, 40, 40), Scale, NoSources.Instance);
        using var grown = EffectRaster.Render(new GrowEffect(Layer, Length.Zero), [slanted], new RectD(0, 0, 40, 40), Scale, NoSources.Instance);
        using var a = SKBitmap.FromImage(plain);
        using var b = SKBitmap.FromImage(grown);

        Assert.Equal(a.Pixels, b.Pixels);
    }

    [Fact]
    public void Grow_takes_the_colour_of_the_nearest_covered_pixel_not_of_a_faint_one_beside_it()
    {
        // Red on the left and blue on the right, with a row of faint green pixels along their top.
        static ShapeOp Box(decimal x, decimal y, decimal width, decimal height, Colour colour, double opacity = 1) =>
            new(Transform.At(Pt(x), Pt(y)), opacity, new RectangleOutline(Pt(width), Pt(height), Length.Zero), new SolidPaint(colour), null);
        DrawOp[] layer =
        [
            Box(5, 20, 15, 15, new RgbColour(255, 0, 0)), Box(20, 20, 15, 15, new RgbColour(0, 0, 255)),
            Box(5, 19.75m, 30, 0.25m, new RgbColour(0, 255, 0), 0.3),
        ];
        using var image = EffectRaster.Render(new GrowEffect(Layer, Pt(4)), layer, new RectD(0, 0, 40, 40), Scale, NoSources.Instance);
        using var bitmap = SKBitmap.FromImage(image);

        for (var y = 67; y < 80; y++)
        {
            Near(new SKColor(255, 0, 0), bitmap.GetPixel(40, y));
            Near(new SKColor(0, 0, 255), bitmap.GetPixel(120, y));
        }
    }

    [Fact]
    public void Distance_inside_is_black_at_the_edge_and_white_at_its_range()
    {
        var distance = new DistanceEffect(Layer, Pt(5), LookSide.Inside);

        Assert.InRange(At(distance, 10.2, 20).Red, 0, 20);
        Assert.InRange(At(distance, 12.5, 20).Red, 110, 145);
        Assert.Equal(255, At(distance, 20, 20).Red);
        Assert.Equal(0, At(distance, 5, 20).Alpha);
    }

    [Fact]
    public void Distance_outside_fades_from_the_edge_to_clear_at_its_range()
    {
        var distance = new DistanceEffect(Layer, Pt(5), LookSide.Outside);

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
    [InlineData(LookComposite.Onto, 0, 255, 255)]
    public void Composite_puts_two_pictures_together_by_where_each_covers(LookComposite mode, byte leftOnly, byte both, byte rightOnly)
    {
        var right = new FillEffect(new OffsetEffect(Layer, Pt(10), Length.Zero), RgbColour.Black, 1); // x 20–40
        var composite = new CompositeEffect(Layer, right, mode);

        Assert.Equal(leftOnly, At(composite, 15, 20).Alpha);
        Assert.Equal(both, At(composite, 25, 20).Alpha);
        Assert.Equal(rightOnly, At(composite, 35, 20).Alpha);
        if (mode is LookComposite.InFront or LookComposite.Onto)
        {
            Near(new SKColor(200, 40, 40), At(composite, 25, 20));
        }
        else if (mode == LookComposite.Behind)
        {
            Near(SKColors.Black, At(composite, 25, 20));
        }
    }

    [Fact]
    public void A_flat_picture_faces_straight_out_and_a_slope_tilts_its_normal_away_from_the_rise()
    {
        Near(new SKColor(128, 128, 255), At(new HeightNormalEffect(Layer, Pt(1)), 20, 20, RgbColour.White), within: 1);

        // Distance inside rises from the left edge towards the middle: the normal leans left there.
        var slope = new HeightNormalEffect(new DistanceEffect(Layer, Pt(8), LookSide.Inside), Pt(4));
        Assert.True(At(slope, 13, 20).Red < 100);
        Assert.True(At(slope, 20, 13).Green > 156); // and up near the top edge: an edge faces outwards
    }

    [Theory]
    [InlineData(30, 128)]
    [InlineData(90, 255)]
    [InlineData(0, 0)]
    public void A_flat_surface_is_as_bright_as_the_light_is_high(double altitude, byte expected)
    {
        var lit = new LightEffect(new HeightNormalEffect(Layer, Pt(1)), RgbColour.White, 120, altitude);
        Assert.InRange(At(lit, 20, 20, RgbColour.White).Red, expected - 3, expected + 3);
    }

    [Fact]
    public void Light_from_the_left_brightens_slopes_that_face_left_and_darkens_those_facing_right()
    {
        var lit = new LightEffect(new HeightNormalEffect(new DistanceEffect(Layer, Pt(8), LookSide.Inside), Pt(4)), RgbColour.White, 180, 30);
        Assert.True(At(lit, 13, 20).Red > At(lit, 27, 20).Red + 60);
    }

    [Fact]
    public void A_lights_highlights_and_shadows_are_only_where_it_is_lit_more_or_less_than_flat()
    {
        var normals = new HeightNormalEffect(new DistanceEffect(Layer, Pt(8), LookSide.Inside), Pt(4));
        var highlights = new LightEffect(normals, RgbColour.White, 180, 30, LightPart.Highlights);
        var shadows = new LightEffect(normals, RgbColour.Black, 180, 30, LightPart.Shadows);

        Assert.True(At(highlights, 13, 20).Alpha > 100); // The slope facing the light, on the left.
        Assert.True(At(highlights, 27, 20).Alpha < 10);
        Assert.True(At(shadows, 27, 20).Alpha > 100);
        Assert.True(At(shadows, 13, 20).Alpha < 10);
        Assert.True(At(highlights, 20, 20).Alpha < 10 && At(shadows, 20, 20).Alpha < 10); // The flat middle is neither.
    }

    [Fact]
    public void Distance_across_the_edge_rises_from_black_outside_through_grey_to_white_inside()
    {
        var across = new DistanceEffect(Layer, Pt(4), LookSide.Across);

        Assert.InRange(At(across, 3, 20).Red, 0, 3); // 7 pt outside: past the range.
        Assert.InRange(At(across, 9.9, 20).Red, 115, 135);
        Assert.InRange(At(across, 10.1, 20).Red, 120, 140);
        Assert.InRange(At(across, 20, 20).Red, 252, 255); // 10 pt inside.
        Assert.Equal(255, At(across, 3, 20).Alpha);
    }

    [Fact]
    public void A_solid_colour_covers_the_whole_area()
    {
        Near(new SKColor(0, 0, 255, 255), At(new SolidEffect(new RgbColour(0, 0, 255)), 1, 1));
        Near(new SKColor(0, 0, 255, 255), At(new SolidEffect(new RgbColour(0, 0, 255)), 39, 39));
    }

    [Fact]
    public void A_gradient_runs_across_the_layers_own_box_at_its_angle()
    {
        var across = new GradientEffect(RgbColour.Black, RgbColour.White, 0, LookGradient.Linear);
        Assert.InRange(At(across, 10.2, 20).Red, 0, 6); // The square's left edge: the start.
        Assert.InRange(At(across, 20, 20).Red, 120, 136);
        Assert.InRange(At(across, 29.8, 20).Red, 249, 255); // Its right edge: the end.
        Assert.InRange(At(across, 2, 20).Red, 0, 1); // Before the box, the start colour carries on.

        var up = new GradientEffect(RgbColour.Black, RgbColour.White, 90, LookGradient.Linear);
        Assert.True(At(up, 20, 11).Red > 235 && At(up, 20, 29).Red < 20); // 90°: from the bottom up.

        var round = new GradientEffect(RgbColour.Black, RgbColour.White, 0, LookGradient.Radial);
        Assert.True(At(round, 20, 20).Red < 5 && At(round, 10.5, 10.5).Red > 230); // From the middle out to the corners.
    }

    [Fact]
    public void Noise_lands_on_the_same_place_on_the_card_whatever_area_it_is_drawn_in()
    {
        var noise = new NoiseEffect(LookNoise.Value, Pt(3), 3, 12345);
        using var whole = EffectRaster.Render(noise, [], new RectD(0, 0, 40, 40), 4, NoSources.Instance);
        using var part = EffectRaster.Render(noise, [], new RectD(20, 20, 10, 10), 4, NoSources.Instance);
        using var a = SKBitmap.FromImage(whole);
        using var b = SKBitmap.FromImage(part);

        Near(a.GetPixel(100, 100), b.GetPixel(20, 20), within: 0);
        Near(a.GetPixel(119, 119), b.GetPixel(39, 39), within: 0);
    }

    [Fact]
    public void What_has_no_edge_blurs_and_moves_in_from_past_the_area_that_is_drawn()
    {
        var outside = new MaskEffect(new SolidEffect(RgbColour.Black), Layer, false, true);
        Effect[] effects = [new BlurEffect(outside, Pt(4)), new OffsetEffect(outside, Pt(3), Pt(5)), new OffsetEffect(new BlurEffect(outside, Pt(4)), Pt(-3), Pt(6))];
        foreach (var effect in effects)
        {
            // The square alone, and with plenty round it.
            using var part = EffectRaster.Render(effect, [Square(RgbColour.White)], new RectD(10, 10, 20, 20), Scale, NoSources.Instance);
            using var whole = EffectRaster.Render(effect, [Square(RgbColour.White)], new RectD(-10, -10, 60, 60), Scale, NoSources.Instance);
            using var a = SKBitmap.FromImage(part);
            using var b = SKBitmap.FromImage(whole);
            foreach (var (x, y) in new[] { (0, 0), (40, 0), (79, 79), (0, 40), (40, 40), (79, 0) })
            {
                Near(b.GetPixel(x + 80, y + 80), a.GetPixel(x, y));
            }
        }

        Assert.Equal(255, At(effects[1], 20, 14).Alpha);
    }

    [Theory]
    [InlineData(LookNoise.Value)]
    [InlineData(LookNoise.Cellular)]
    public void Noise_varies_across_the_card_and_with_its_seed(LookNoise kind)
    {
        var values = Enumerable.Range(0, 400).Select(i => Noise.At(new NoiseEffect(kind, Pt(1), 2, 7), i * 0.37, i * 0.11)).ToList();
        Assert.All(values, v => Assert.InRange(v, 0, 1));
        Assert.True(values.Max() - values.Min() > 0.5);
        Assert.NotEqual(Noise.At(new NoiseEffect(kind, Pt(1), 1, 7), 3.3, 4.4), Noise.At(new NoiseEffect(kind, Pt(1), 1, 8), 3.3, 4.4));
    }
}
