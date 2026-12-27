using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

/// <summary>What the nodes of the materials batch do to pixels: patterns, warps, transforms, streaks, pictures and colour rows.</summary>
public sealed class MaterialNodeTests
{
    private static readonly Effect Layer = LayerPicture.Instance;

    private static readonly RectD Card = new(0, 0, 40, 40);

    private static Length Pt(decimal points) => Length.Point(points);

    // A black 20 pt square at (10, 10).
    private static readonly DrawOp Square = new ShapeOp(Transform.At(Pt(10), Pt(10)), 1, new RectangleOutline(Pt(20), Pt(20), Length.Zero), new SolidPaint(RgbColour.Black), null);

    private static SKBitmap Draw(Effect effect, double scale = 4, RectD? area = null, IRenderSources? sources = null)
    {
        using var image = EffectRaster.Render(effect, [Square], area ?? Card, scale, sources ?? NoSources.Instance);
        return SKBitmap.FromImage(image);
    }

    private static double Average(SKBitmap picture, SKRectI? within = null)
    {
        var r = within ?? new SKRectI(0, 0, picture.Width, picture.Height);
        var sum = 0.0;
        for (var y = r.Top; y < r.Bottom; y++)
        {
            for (var x = r.Left; x < r.Right; x++)
            {
                sum += picture.GetPixel(x, y).Green;
            }
        }

        return sum / 255 / r.Width / r.Height;
    }

    // Every effect of the batch, over something that shows it.
    private static readonly Dictionary<string, Effect> Batch = new()
    {
        ["pattern"] = new PatternEffect(LookPattern.Dots, Pt(3), 20, 0.4, false),
        ["halftone"] = new PatternEffect(LookPattern.Dots, Pt(3), 20, 1, false) { Tone = new BlurEffect(Layer, Pt(6)) },
        ["rays"] = new PatternEffect(LookPattern.Rays, Pt(3), 20, 0.4, true),
        ["fibres"] = new NoiseEffect(LookNoise.Fibres, Pt(12), 2, 5),
        ["scratches"] = new NoiseEffect(LookNoise.Scratches, Pt(12), 2, 5),
        ["stretched"] = new NoiseEffect(LookNoise.Value, Pt(1), 3, 5) { Stretch = 20, Angle = 30 },
        ["gradient"] = new GradientEffect(RgbColour.Black, RgbColour.White, 30, LookGradient.Around) { Repeat = 3 },
        ["warp"] = new WarpEffect(Layer, new NoiseEffect(LookNoise.Value, Pt(4), 1, 5), Pt(4), LookWarp.BothWays, 0),
        ["warped noise"] = new WarpEffect(new NoiseEffect(LookNoise.Cellular, Pt(6), 1, 5), new NoiseEffect(LookNoise.Value, Pt(8), 1, 5), Pt(4), LookWarp.AlongAngle, 40),
        ["transform"] = new TransformEffect(new PatternEffect(LookPattern.Checks, Pt(5), 0, 0.5, false), 2, 1, 0, true, false, LookPivot.Middle),
        ["streak"] = new StreakBlurEffect(new NoiseEffect(LookNoise.Cellular, Pt(4), 1, 5), Pt(12), LookStreak.AlongAngle, 30),
        ["around"] = new StreakBlurEffect(new NoiseEffect(LookNoise.Cellular, Pt(4), 1, 5), Pt(20), LookStreak.AroundMiddle, 0),
        ["out"] = new StreakBlurEffect(new NoiseEffect(LookNoise.Cellular, Pt(4), 1, 5), Pt(20), LookStreak.OutFromMiddle, 0),
    };

    public static TheoryData<string> Names => [.. Batch.Keys];

    // Print draws only what shows, and the canvas only what is in view: neither may change the picture.
    [Theory]
    [MemberData(nameof(Names))]
    public void A_part_drawn_alone_is_the_same_as_in_the_whole(string name)
    {
        using var whole = Draw(Batch[name]);
        using var part = Draw(Batch[name], area: new RectD(15, 5, 20, 15));

        for (var y = 0; y < part.Height; y += 3)
        {
            for (var x = 0; x < part.Width; x += 3)
            {
                var (a, b) = (whole.GetPixel(x + 60, y + 20), part.GetPixel(x, y));
                Assert.True(Math.Abs(a.Green - b.Green) <= 6 && Math.Abs(a.Alpha - b.Alpha) <= 6, $"At ({x}, {y}): {a} in the whole, {b} alone.");
            }
        }
    }

    // Seen from afar, the screen's picture and print's are one: neither is lighter, and nothing appears or goes.
    [Theory]
    [MemberData(nameof(Names))]
    public void Screen_and_print_agree(string name)
    {
        using var screen = Draw(Batch[name], 1);
        using var print = Draw(Batch[name], 8);

        for (var y = 0; y < 4; y++)
        {
            for (var x = 0; x < 4; x++)
            {
                var (small, large) = (Average(screen, SKRectI.Create(x * 10, y * 10, 10, 10)), Average(print, SKRectI.Create(x * 80, y * 80, 80, 80)));
                Assert.True(Math.Abs(small - large) < 0.08, $"Tenth ({x}, {y}) of the card is {small:0.00} on screen and {large:0.00} in print.");
            }
        }
    }

    public static TheoryData<LookPattern> Kinds => [.. Enum.GetValues<LookPattern>()];

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_patterns_marks_cover_as_much_as_its_thickness_says(LookPattern kind)
    {
        foreach (var share in new[] { 0, 0.1, 0.5, 0.75, 1 })
        {
            // Whole cells, so nothing is counted in part: the average, over marks and gaps.
            using var picture = Draw(new PatternEffect(kind, Pt(4), 0, share, false), 10, new RectD(0, 0, 40, 4 * Math.Sqrt(3) * (kind == LookPattern.Hexagons ? 5 : 40 / 4 / Math.Sqrt(3))));

            // Rays have no cells to count, and a weave leaves a line where threads pass under each other.
            Assert.Equal(share, Average(picture), kind is LookPattern.Rays or LookPattern.Weave ? 0.08 : 0.02);
        }
    }

    [Theory]
    [MemberData(nameof(Kinds))]
    public void A_pattern_finer_than_the_pixels_is_an_even_grey(LookPattern kind)
    {
        if (kind == LookPattern.Rays)
        {
            return; // Its marks are as fine only near the middle.
        }

        using var picture = Draw(new PatternEffect(kind, Pt(0.25m), 30, 0.3, false), 4);
        Assert.Equal(picture.GetPixel(10, 10).Green, picture.GetPixel(77, 93).Green);
        Assert.Equal(0.3, Average(picture), 0.03);
    }

    [Fact]
    public void Halftone_dots_grow_where_the_tone_is_light()
    {
        var tone = new GradientEffect(RgbColour.Black, RgbColour.White, 0, LookGradient.Linear);
        using var picture = Draw(new PatternEffect(LookPattern.Dots, Pt(2), 45, 1, false) { Tone = tone }, 8);

        Assert.Equal(0.125, Average(picture, SKRectI.Create(80, 80, 40, 160)), 0.03);
        Assert.Equal(0.875, Average(picture, SKRectI.Create(200, 80, 40, 160)), 0.03);
    }

    [Fact]
    public void Warping_by_middle_grey_or_by_nothing_moves_nothing()
    {
        using var still = Draw(Layer);
        foreach (var by in new Effect[] { new SolidEffect(new RgbColour(128, 128, 128)), EmptyPicture.Instance })
        {
            using var warped = Draw(new WarpEffect(Layer, by, Pt(3), LookWarp.BothWays, 0));
            Assert.Equal(still.GetPixel(41, 80).Alpha, warped.GetPixel(41, 80).Alpha);
            Assert.InRange(warped.GetPixel(39, 80).Alpha, 0, 6); // 128 of 255 is a hair past the middle.
        }
    }

    [Fact]
    public void White_warps_along_the_angle_and_black_against_it()
    {
        using var right = Draw(new WarpEffect(Layer, new SolidEffect(RgbColour.White), Pt(5), LookWarp.AlongAngle, 0));
        using var up = Draw(new WarpEffect(Layer, new SolidEffect(RgbColour.White), Pt(5), LookWarp.AlongAngle, 90));
        using var left = Draw(new WarpEffect(Layer, new SolidEffect(RgbColour.Black), Pt(5), LookWarp.AlongAngle, 0));

        Assert.True(right.GetPixel(50, 80).Alpha == 0 && right.GetPixel(130, 80).Alpha == 255);
        Assert.True(up.GetPixel(80, 30).Alpha == 255 && up.GetPixel(80, 110).Alpha == 0);
        Assert.True(left.GetPixel(30, 80).Alpha == 255 && left.GetPixel(110, 80).Alpha == 0);
    }

    [Fact]
    public void A_transform_scales_turns_and_mirrors_about_its_point()
    {
        using var half = Draw(new TransformEffect(Layer, 0.5, 0.5, 0, false, false, LookPivot.Middle));
        Assert.True(half.GetPixel(80, 80).Alpha == 255 && half.GetPixel(57, 80).Alpha == 0 && half.GetPixel(62, 80).Alpha == 255);

        using var corner = Draw(new TransformEffect(Layer, 0.5, 0.25, 0, false, false, LookPivot.TopLeft));
        Assert.True(corner.GetPixel(42, 42).Alpha == 255 && corner.GetPixel(42, 62).Alpha == 0 && corner.GetPixel(82, 42).Alpha == 0);

        using var turned = Draw(new TransformEffect(Layer, 1, 1, 45, false, false, LookPivot.Middle));
        Assert.True(turned.GetPixel(80, 26).Alpha == 255 && turned.GetPixel(42, 42).Alpha == 0); // Its corner is on top.

        var across = new GradientEffect(RgbColour.Black, RgbColour.White, 0, LookGradient.Linear);
        using var mirrored = Draw(new TransformEffect(across, 1, 1, 0, true, false, LookPivot.Middle));
        Assert.True(mirrored.GetPixel(44, 80).Green > 240 && mirrored.GetPixel(115, 80).Green < 15);
    }

    [Fact]
    public void A_streak_blur_fades_along_its_way_and_not_across_it()
    {
        using var along = Draw(new StreakBlurEffect(Layer, Pt(8), LookStreak.AlongAngle, 0));
        Assert.InRange(along.GetPixel(40, 80).Alpha, 120, 136); // At the edge, half of it is the square.
        Assert.True(along.GetPixel(20, 80).Alpha == 0 && along.GetPixel(60, 80).Alpha >= 254);
        Assert.True(along.GetPixel(80, 38).Alpha == 0 && along.GetPixel(80, 42).Alpha >= 254);

        using var around = Draw(new StreakBlurEffect(Layer, Pt(8), LookStreak.AroundMiddle, 0));
        Assert.True(around.GetPixel(80, 80).Alpha >= 254); // The middle doesn't move,
        Assert.InRange(around.GetPixel(42, 42).Alpha, 1, 120); // while the corners go round.

        using var out_ = Draw(new StreakBlurEffect(Layer, Pt(8), LookStreak.OutFromMiddle, 0));
        Assert.InRange(out_.GetPixel(40, 80).Alpha, 110, 145);
        Assert.InRange(out_.GetPixel(80, 34).Alpha, 1, 120);
    }

    [Fact]
    public void A_picture_file_or_art_covers_the_layers_box_and_a_missing_one_gives_nothing()
    {
        using var sources = new ReferenceCards.Sources();
        PictureLay Lay(LookFit fit) => new(fit, Pt(10), 0, Length.Zero, Length.Zero);
        using var tiles = Draw(new AssetEffect("icons/gem.png", Lay(LookFit.Tile)), sources: sources);
        using var art = Draw(new ArtEffect(CardId.New(), Lay(LookFit.Stretch)), sources: sources);
        using var missing = Draw(new AssetEffect("nowhere.png", Lay(LookFit.Tile)), sources: sources);

        // A gem every 10 pt from the card's corner, with see-through corners.
        Assert.True(tiles.GetPixel(20, 20) == tiles.GetPixel(100, 140) && tiles.GetPixel(20, 20).Alpha == 255 && tiles.GetPixel(41, 41).Alpha == 0);
        Assert.True(art.GetPixel(80, 92).Red > 240); // The sun, in the lower middle of the art.
        Assert.Equal(0, missing.GetPixel(80, 80).Alpha);
    }

    [Fact]
    public void A_gradient_runs_through_its_colours_as_often_as_it_repeats()
    {
        var red = new RgbColour(255, 0, 0);
        var row = new GradientEffect(RgbColour.Black, RgbColour.Black, 0, LookGradient.Linear) { Between = [new PlacedColour(0.5, red)] };
        using var once = Draw(row);
        using var twice = Draw(row with { Repeat = 2 });
        using var shifted = Draw(row with { Shift = 0.5 });

        Assert.True(once.GetPixel(80, 80).Red > 245 && once.GetPixel(41, 80).Red < 15 && once.GetPixel(10, 80).Red == 0);
        Assert.True(twice.GetPixel(60, 80).Red > 240 && twice.GetPixel(80, 80).Red < 15 && twice.GetPixel(100, 80).Red > 240);
        Assert.True(shifted.GetPixel(80, 80).Red < 15 && shifted.GetPixel(41, 80).Red > 240);
    }

    [Fact]
    public void A_gradient_map_with_more_colours_leaves_the_midtones_out_and_repeats_over_the_tones()
    {
        var tones = new GradientEffect(RgbColour.Black, RgbColour.White, 0, LookGradient.Linear);
        var map = new GradientMapEffect(tones, RgbColour.White, new RgbColour(1, 2, 3), RgbColour.White) { Between = [new PlacedColour(0.5, new RgbColour(0, 0, 255))] };
        using var once = Draw(map);
        using var repeated = Draw(map with { Repeat = 2 });

        Assert.True(once.GetPixel(80, 80) is { Red: < 12, Blue: 255 });
        Assert.True(repeated.GetPixel(60, 80).Red < 20 && repeated.GetPixel(80, 80).Red > 230 && repeated.GetPixel(100, 80).Red < 20);
    }

    [Fact]
    public void Plain_gradients_are_the_same_by_either_road()
    {
        foreach (var style in new[] { LookGradient.Linear, LookGradient.Radial })
        {
            var plain = new GradientEffect(RgbColour.Black, RgbColour.White, 30, style);
            using var skia = Draw(plain);
            using var ours = Draw(plain with { Between = [new PlacedColour(0.5, new RgbColour(128, 128, 128))] });
            for (var at = 0; at < 160; at += 7)
            {
                Assert.InRange(skia.GetPixel(at, 159 - (at / 2)).Green - ours.GetPixel(at, 159 - (at / 2)).Green, -3, 3);
            }
        }
    }
}
