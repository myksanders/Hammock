using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

/// <summary>Points that aren't on an edge, points that differ, and what is put on them (ADR 0061), measured in points.</summary>
public sealed class LookPlacesTests
{
    private static Length Pt(double points) => Length.Point((decimal)points);

    // 40 across and 20 down, its corner at (10, 10) and its middle at (30, 20).
    private static readonly DrawOp[] Box =
        [new ShapeOp(Transform.At(Pt(10), Pt(10)), 1, new RectangleOutline(Pt(40), Pt(20), Length.Zero), new SolidPaint(RgbColour.Black), null)];

    // 40 across, open.
    private static readonly DrawOp Line = new ShapeOp(Transform.Identity, 1, new PathOutline(new PathGeometry(
        [new PathFigure(new LengthPoint(Pt(0), Pt(5)), [new LineSegment(new LengthPoint(Pt(40), Pt(5)))], false)], FillRule.NonZero)), null, null);

    private static IReadOnlyList<LookPlace> Places(LookPoints points) => LookPlaces.Of(points, Box, NoSources.Instance).Places;

    private static SKPath Path(LookShape shape) => LookShapes.Path(shape, Box, NoSources.Instance);

    private static void Same((double X, double Y)[] expected, IReadOnlyList<LookPlace> places) =>
        Assert.Equal(expected, places.Select(p => (Math.Round(p.X, 2) + 0.0, Math.Round(p.Y, 2) + 0.0)));

    private static CirclePoints Circle(int count, double sweep = 360) => new(count, Pt(10), 90, sweep, false);

    private static ScatterPoints Scatter(int count, double apart = 0, uint seed = 7) => new(LayerShape.Instance, count, Pt(apart), seed);

    // --- Round a circle ---

    [Fact]
    public void Round_a_circle_they_go_clockwise_from_the_top_and_face_out()
    {
        var places = Places(Circle(4));
        Same([(30, 10), (40, 20), (30, 30), (20, 20)], places);
        Assert.Equal([0, 90, 180, 90], places.Select(p => Math.Abs(Math.Round(p.Turn))));
        Assert.All(Places(Circle(5) with { Upright = true }), p => Assert.Equal(0, p.Turn));
    }

    [Fact]
    public void Part_of_a_circle_has_one_at_each_end_and_a_single_one_in_its_middle()
    {
        Same([(30, 10), (37.07, 12.93), (40, 20)], Places(Circle(3, 90)));
        Same([(37.07, 12.93)], Places(Circle(1, 90)));
        Same([(30, 10)], Places(Circle(1)));
        Same([(30, 10), (20, 20)], Places(Circle(2, -90)));
    }

    // --- In a grid ---

    [Fact]
    public void A_grid_shares_out_the_layer_or_keeps_its_distance_about_the_middle()
    {
        Same([(20, 15), (40, 15), (20, 25), (40, 25)], Places(new GridPoints(2, 2, null, false)));
        Same([(27, 17), (33, 17), (27, 23), (33, 23)], Places(new GridPoints(2, 2, Pt(6), false)));
    }

    [Fact]
    public void Shifted_rows_are_half_a_step_from_each_other_and_stay_about_the_middle() =>
        Same([(25.5, 17), (31.5, 17), (28.5, 23), (34.5, 23)], Places(new GridPoints(2, 2, Pt(6), true)));

    [Fact]
    public void A_grid_of_more_than_the_most_stops_there()
    {
        var (places, isCut) = LookPlaces.Of(new GridPoints(100, 50, null, false), Box, NoSources.Instance);
        Assert.Equal(LookPoints.Most, places.Count);
        Assert.True(isCut);
    }

    // --- Strewn ---

    [Fact]
    public void Strewn_ones_lie_inside_the_shape_and_not_in_its_holes()
    {
        var ring = new OutlineShape(new OffsetShape(LayerShape.Instance, Pt(-4)), Pt(4));
        using var path = Path(ring);
        var places = Places(new ScatterPoints(ring, 300, Length.Zero, 3));
        Assert.Equal(300, places.Count);
        using var near = LookShapes.Path(new OutlineShape(new OffsetShape(LayerShape.Instance, Pt(-4)), Pt(4.1)), Box, NoSources.Instance);
        Assert.All(places, p => Assert.True(near.Contains((float)p.X, (float)p.Y), $"({p.X}, {p.Y}) is outside"));
    }

    [Fact]
    public void Asking_for_more_leaves_the_ones_there_were()
    {
        Assert.Equal(Places(Scatter(20)), Places(Scatter(50)).Take(20));
        Assert.Equal(Places(Scatter(20, 3)), Places(Scatter(25, 3)).Take(20));
        Assert.NotEqual(Places(Scatter(20)), Places(Scatter(20, seed: 8)));
    }

    [Fact]
    public void They_stay_as_far_apart_as_asked_and_stop_when_no_more_fit()
    {
        var places = Places(Scatter(500, 5));
        Assert.InRange(places.Count, 25, 48); // 40 × 20 holds 46 circles 5 across, packed by hand
        for (var i = 0; i < places.Count; i++)
        {
            Assert.All(places.Take(i), p => Assert.True(Math.Sqrt(Math.Pow(p.X - places[i].X, 2) + Math.Pow(p.Y - places[i].Y, 2)) >= 5));
        }
    }

    [Fact]
    public void They_spread_rather_than_clump()
    {
        // By lot alone, fifty would leave some nearly on each other.
        var places = Places(Scatter(50));
        var nearest = places.Select(p => places.Where(q => q != p).Min(q => Math.Sqrt(Math.Pow(p.X - q.X, 2) + Math.Pow(p.Y - q.Y, 2)))).Min();
        Assert.True(nearest > 1.2, $"two are {nearest:0.00} apart");
    }

    // --- Varied ---

    private static VariedPoints Vary(LookVary how, FromTo? size = null, FromTo? turn = null, FromTo? move = null, uint seed = 1) =>
        new(Circle(5), how, size ?? new(1, 1), turn ?? new(0, 0), move ?? new(0, 0), seed);

    [Fact]
    public void In_order_they_go_from_the_first_value_to_the_last()
    {
        Assert.Equal([0.5, 0.75, 1, 1.25, 1.5], Places(Vary(LookVary.InOrder, size: new(0.5, 1.5))).Select(p => p.Size));
        var turns = Places(Vary(LookVary.InOrder, turn: new(0, 40))).Zip(Places(Circle(5)), (a, b) => Math.Round(a.Turn - b.Turn, 6));
        Assert.Equal([0, 10, 20, 30, 40], turns);
    }

    [Fact]
    public void They_move_the_way_they_face()
    {
        var places = Places(Vary(LookVary.InOrder, move: new(5, 5)));
        Same([.. Places(Circle(5) with { Radius = Pt(15) }).Select(p => (Math.Round(p.X, 2), Math.Round(p.Y, 2)))], places);
    }

    [Fact]
    public void By_chance_each_has_its_own_between_the_two()
    {
        var places = Places(Vary(LookVary.ByChance, size: new(2, 3), move: new(0, 4)));
        Assert.All(places, p => Assert.InRange(p.Size, 2, 3));
        Assert.Equal(5, places.Select(p => p.Size).Distinct().Count());
        Assert.All(places.Zip(Places(Circle(5))), p => Assert.InRange(Math.Sqrt(Math.Pow(p.First.X - p.Second.X, 2) + Math.Pow(p.First.Y - p.Second.Y, 2)), 0, 4));
    }

    [Fact]
    public void By_a_picture_light_and_dark_decide_and_nothing_counts_as_dark()
    {
        // White to the right of the middle; clear to its left.
        var half = new OffsetEffect(new FillEffect(LayerPicture.Instance, RgbColour.White, 1), Pt(20), Length.Zero);
        var places = Places(new VariedPoints(new GridPoints(2, 1, null, false), LookVary.ByBrightness, new(0.5, 2), new(0, 0), new(0, 0), 0) { By = half });
        Assert.Equal([0.5, 2], places.Select(p => Math.Round(p.Size, 9)));
        var none = Places(Vary(LookVary.ByBrightness, size: new(0.5, 2)));
        Assert.All(none, p => Assert.Equal(0.5, p.Size));
    }

    // --- Where things may lie ---

    private static readonly MadeShape Drop = new(LookMade.Drop, Pt(6), 5, 0.5);

    public static TheoryData<string> Kinds => ["edge", "circle", "arc", "grid", "apart", "strewn", "varied", "moved", "rough", "cut", "dashed", "turned", "nested"];

    private static LookShape Shape(string kind) => kind switch
    {
        "edge" => new CopiesShape(Drop, new EdgePoints(LayerShape.Instance, 9, Length.Zero) { Inset = Pt(-2) }),
        "circle" => new CopiesShape(Drop, Circle(7)),
        "arc" => new CopiesShape(Drop, Circle(4, 100)),
        "grid" => new CopiesShape(Drop, new GridPoints(4, 3, null, true)),
        "apart" => new CopiesShape(Drop, new GridPoints(4, 3, Pt(9), true)),
        "strewn" => new CopiesShape(Drop, Scatter(30)),
        "varied" => new CopiesShape(Drop, new VariedPoints(Scatter(30), LookVary.ByChance, new(0.5, 3), new(0, 360), new(-2, 6), 5)),
        "moved" => new CopiesShape(new TransformShape(Drop, 1, 2, 30, false, true, Pt(5), Pt(-3)), Circle(6)),
        "rough" => new RoughShape(LayerShape.Instance, Pt(3), Pt(5), false, 4),
        "cut" => new RoughShape(LayerShape.Instance, Pt(3), Pt(5), true, 4),
        "dashed" => new DashShape(LayerShape.Instance, Pt(4), Pt(2), Pt(3), true),
        "turned" => new TransformShape(LayerShape.Instance, 0.5, 2, 30, true, false, Pt(7), Pt(-3)),
        _ => new CopiesShape(new CopiesShape(new MadeShape(LookMade.Leaf, Pt(3), 5, 0.5), Circle(5)), Circle(3)),
    };

    [Theory]
    [MemberData(nameof(Kinds))]
    public void What_a_shape_takes_up_is_measured_before_it_is_drawn(string kind)
    {
        using var path = Path(Shape(kind));
        var (drawn, box) = (path.TightBounds, ShapeMeasure.Box(Shape(kind), new LayerBoxes(new RectD(10, 10, 40, 20))));
        Assert.NotNull(box);
        Assert.True(drawn.Width > 0);
        const double hair = 0.02;
        Assert.True(
            drawn.Left >= box.Value.X - hair && drawn.Top >= box.Value.Y - hair && drawn.Right <= box.Value.Right + hair && drawn.Bottom <= box.Value.Bottom + hair,
            $"drawn {drawn}, measured {box}");
    }

    [Fact]
    public void Copying_a_small_picture_doesnt_carry_the_layers_empty_box_along()
    {
        var boxes = new LayerBoxes(new RectD(10, 10, 40, 20));
        var small = new ShapeFillEffect(new MadeShape(LookMade.Circle, Pt(4), 5, 0.5), RgbColour.Black, 1);
        Assert.Equal(new RectD(28, 18, 4, 4), EffectMeasure.Held(small, boxes));
        Assert.Equal(new RectD(25, 15, 10, 10), EffectMeasure.Held(new BlurEffect(small, Pt(2)), boxes));
        Assert.Equal(new RectD(33, 18, 4, 4), EffectMeasure.Held(new OffsetEffect(small, Pt(5), Length.Zero), boxes));
        Assert.Equal(new RectD(10, 10, 40, 20), EffectMeasure.Held(new BlendEffect(LayerPicture.Instance, small, LookBlend.Normal, 1), boxes));

        // So four copies ten from the middle keep within twelve or so, though the layer is 40 wide.
        var (left, top, _, _) = EffectMeasure.Reach(new PictureCopiesEffect(small, Circle(4)), boxes);
        Assert.Equal(0, left);
        Assert.InRange(top, 2, 3);
    }

    // --- Shapes along the way ---

    [Fact]
    public void Transforming_turns_about_the_middle_and_then_moves()
    {
        using var path = Path(new TransformShape(LayerShape.Instance, 1, 1, 90, false, false, Pt(100), Length.Zero));
        var b = path.TightBounds;
        Assert.Equal((120, 0, 140, 40), (Math.Round(b.Left, 2), Math.Round(b.Top, 2), Math.Round(b.Right, 2), Math.Round(b.Bottom, 2)));
    }

    [Fact]
    public void A_whole_number_of_dashes_goes_round_with_one_about_the_top_middle()
    {
        // 120 round, 6.7 for a dash and its gap: eighteen, each made a hair shorter.
        using var path = Path(new DashShape(LayerShape.Instance, Pt(4), Pt(2.7), Pt(1), false));
        Assert.Equal(18, Track.Of(path).Count);
        Assert.True(path.Contains(30, 10));
        Assert.True(path.Contains(28.2f, 10));
        Assert.False(path.Contains(27.2f, 10));
    }

    [Fact]
    public void Along_an_open_line_the_first_and_last_dash_are_at_its_ends()
    {
        using var path = LookShapes.Path(new DashShape(LayerShape.Instance, Pt(4), Pt(4), Pt(2), false), [Line], NoSources.Instance);
        var b = path.TightBounds;
        Assert.Equal((0, 4, 40, 6), (Math.Round(b.Left, 2), Math.Round(b.Top, 2), Math.Round(b.Right, 2), Math.Round(b.Bottom, 2)));
        Assert.Equal(6, Track.Of(path).Count); // 6 dashes and 5 gaps: 44, made to fit 40
    }

    /// <summary>The Dashes effect comes with an Inset for frames, which mustn't make a route on a map vanish.</summary>
    [Fact]
    public void Moving_the_outline_in_leaves_an_open_line_where_it_is()
    {
        using var plain = LookShapes.Path(new DashShape(LayerShape.Instance, Pt(4), Pt(4), Pt(2), false), [Line], NoSources.Instance);
        using var moved = LookShapes.Path(new DashShape(new OffsetShape(LayerShape.Instance, Pt(-3)), Pt(4), Pt(4), Pt(2), false), [Line], NoSources.Instance);
        Assert.Equal(plain.ToSvgPathData(), moved.ToSvgPathData());
        Assert.False(plain.IsEmpty);
    }

    [Fact]
    public void Roughening_strays_no_further_than_asked_and_keeps_holes()
    {
        var ring = new OutlineShape(LayerShape.Instance, Pt(6));
        using var path = Path(new RoughShape(ring, Pt(1), Pt(4), false, 9));
        Assert.False(path.Contains(30, 20));
        Assert.True(path.Contains(10, 20));
        using var whole = Path(new RoughShape(LayerShape.Instance, Pt(1), Pt(4), false, 9));
        var b = whole.TightBounds;
        Assert.InRange(b.Left, 9, 11);
        Assert.InRange(b.Right, 49, 51);
        Assert.NotEqual(10, b.Left, 0.001);
    }

    [Fact]
    public void A_tip_torn_off_leaves_no_speck()
    {
        for (var seed = 0u; seed < 40; seed++)
        {
            using var path = Path(new RoughShape(new MadeShape(LookMade.Star, Pt(60), 5, 0.4), Pt(2), Pt(6), false, seed));
            using var simple = path.Simplify();
            Assert.Single(Track.Of(simple), t => Math.Abs(Area(t)) > 0.02);
        }
    }

    private static double Area(Track track) => track.Lines().Sum(l => (l.From.X * l.To.Y) - (l.To.X * l.From.Y)) / 2;

    // --- Colours ---

    private static FillCopiesEffect Filled(LookColouring way, params RgbColour[] colours) =>
        new(Drop, Circle(4), [.. colours.Select((c, i) => new PlacedColour(colours.Length < 2 ? 0 : i / (colours.Length - 1.0), c))], way, 1, 5);

    [Fact]
    public void Copies_take_the_colours_in_turn_by_chance_or_blended()
    {
        var (red, blue) = (new RgbColour(200, 0, 0), new RgbColour(0, 0, 200));
        Assert.Equal([red, blue, red, blue], Enumerable.Range(0, 4).Select(i => Filled(LookColouring.InTurn, red, blue).ColourOf(i, 4)));
        Assert.Equal([red, new RgbColour(100, 0, 100), blue], Enumerable.Range(0, 3).Select(i => Filled(LookColouring.Blended, red, blue).ColourOf(i, 3)));
        var chance = Enumerable.Range(0, 100).Select(i => Filled(LookColouring.ByChance, red, blue).ColourOf(i, 100)).ToList();
        Assert.InRange(chance.Count(c => c == red), 35, 65);
        Assert.Equal(chance.Take(20), Enumerable.Range(0, 20).Select(i => Filled(LookColouring.ByChance, red, blue).ColourOf(i, 20)));
    }

    [Fact]
    public void See_through_copies_cover_each_other_before_they_fade()
    {
        var both = new FillCopiesEffect(LayerShape.Instance, Circle(2) with { Radius = Pt(1), Upright = true }, [new PlacedColour(0, new RgbColour(0, 0, 0))], LookColouring.InTurn, 0.5, 0);
        using var image = EffectRaster.Render(both, Box, new RectD(0, 0, 60, 40), 1, NoSources.Instance);
        using var pixels = SKBitmap.FromImage(image);
        Assert.Equal(128, pixels.GetPixel(30, 20).Alpha, 2.0);
    }
}
