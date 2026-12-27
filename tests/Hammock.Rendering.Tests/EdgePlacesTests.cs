using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

/// <summary>Points along an outline (ADR 0061), measured in points.</summary>
public sealed class EdgePlacesTests
{
    private static Length Pt(double points) => Length.Point((decimal)points);

    // 40 across and 20 down, its corner at (10, 10): 120 round.
    private static readonly DrawOp[] Box = [Rect(10, 10, 40, 20)];

    private static ShapeOp Rect(double x, double y, double width, double height) =>
        new(Transform.At(Pt(x), Pt(y)), 1, new RectangleOutline(Pt(width), Pt(height), Length.Zero), new SolidPaint(RgbColour.Black), null);

    private static ShapeOp Path(FillRule rule, params PathFigure[] figures) =>
        new(Transform.Identity, 1, new PathOutline(new PathGeometry([.. figures], rule)), new SolidPaint(RgbColour.Black), null);

    private static PathFigure Figure(bool closed, params (double X, double Y)[] corners) => new(
        new LengthPoint(Pt(corners[0].X), Pt(corners[0].Y)), [.. corners.Skip(1).Select(c => (PathSegment)new LineSegment(new LengthPoint(Pt(c.X), Pt(c.Y))))], closed);

    private static IReadOnlyList<LookPlace> Places(EdgePoints points, params DrawOp[] layer) => LookPlaces.Of(points, layer, NoSources.Instance).Places;

    private static EdgePoints Count(int count) => new(LayerShape.Instance, count, Length.Zero);

    private static EdgePoints Every(double spacing) => new(LayerShape.Instance, null, Pt(spacing));

    private static void Same((double X, double Y)[] expected, IReadOnlyList<LookPlace> places, int digits = 2) =>
        Assert.Equal(expected.Select(p => (Math.Round(p.X, digits), Math.Round(p.Y, digits))), places.Select(p => (Math.Round(p.X, digits) + 0.0, Math.Round(p.Y, digits) + 0.0)));

    [Fact]
    public void They_go_evenly_round_clockwise_from_the_top_middle_and_face_out()
    {
        var places = Places(Count(4), Box);

        // 30 apart: 20 to the corner and 10 down the side, and so on.
        Same([(30, 10), (50, 20), (30, 30), (10, 20)], places);
        Assert.Equal([0, -90, 180, 90], places.Select(p => Math.Round(p.Turn)).Select(t => t == -180 ? 180 : t));
        Assert.All(places, p => Assert.Equal(1, p.Size));
    }

    [Fact]
    public void Upright_ones_arent_turned() => Assert.All(Places(Count(7) with { Upright = true }, Box), p => Assert.Equal(0, p.Turn));

    [Fact]
    public void A_spacing_is_evened_out_so_that_no_gap_is_short()
    {
        // 120 round is eleven gaps of 11 and a short one: eleven of 10.9 instead.
        Assert.Equal(11, Places(Every(11), Box).Count);
        Assert.Equal(12, Places(Every(10), Box).Count);
        Assert.Single(Places(Every(1000), Box));
    }

    [Fact]
    public void Corners_can_each_have_one_facing_between_their_sides()
    {
        var places = Places(Count(6) with { OnCorners = true }, Box);

        // The long sides are cut in two, the short ones aren't.
        Same([(50, 10), (50, 30), (30, 30), (10, 30), (10, 10), (30, 10)], places);
        Assert.Equal(-45, places[0].Turn, 1);
        Assert.Equal(-135, places[1].Turn, 1);

        Same([(50, 10), (50, 20), (50, 30), (40, 30)], [.. Places(Every(10) with { OnCorners = true }, Box).Take(4)]);
        Same([(30, 10), (50, 30), (10, 30)], Places(Count(3) with { OnCorners = true }, Box)); // too few for the corners
    }

    [Fact]
    public void A_smooth_outline_has_no_corners()
    {
        var circle = new ShapeOp(Transform.Identity, 1, new EllipseOutline(Pt(40), Pt(40)), new SolidPaint(RgbColour.Black), null);

        Assert.Equal(Places(Count(8), circle), Places(Count(8) with { OnCorners = true }, circle));
        Assert.All(Places(Count(8), circle), p => Assert.Equal(20, Math.Sqrt(Math.Pow(p.X - 20, 2) + Math.Pow(p.Y - 20, 2)), 2));
    }

    [Fact]
    public void An_inset_moves_them_in_and_keeps_them_even()
    {
        // 36 by 16 inside: 104 round, 13 apart.
        Same([(30, 12), (43, 12), (48, 20), (43, 28), (30, 28)], [.. Places(Count(8) with { Inset = Pt(2) }, Box).Take(5)]);

        Assert.All(Places(Count(9) with { Inset = Pt(-3) }, Box), p => Assert.True(p.X < 7.01 || p.X > 52.99 || p.Y < 7.01 || p.Y > 32.99 || (p.X is < 10 or > 50 && p.Y is < 10 or > 30)));
    }

    [Fact]
    public void Pieces_share_a_count_by_length_and_holes_face_in()
    {
        // A square with a square hole: 160 round and 80 round.
        var frame = Path(FillRule.EvenOdd, Figure(true, (0, 0), (40, 0), (40, 40), (0, 40)), Figure(true, (10, 10), (30, 10), (30, 30), (10, 30)));
        var places = Places(Count(12), frame);

        Assert.Equal(12, places.Count);
        var inner = places.Where(p => p.X is >= 9.9 and <= 30.1 && p.Y is >= 9.9 and <= 30.1).ToList();
        Assert.Equal(4, inner.Count);
        Same([(20, 10), (30, 20), (20, 30), (10, 20)], inner);
        Assert.Equal(180, Math.Abs(inner[0].Turn), 1); // into the hole, down from its top edge
    }

    [Fact]
    public void It_doesnt_matter_which_way_or_from_where_an_outline_is_drawn()
    {
        var one = Path(FillRule.NonZero, Figure(true, (0, 0), (40, 0), (40, 40), (0, 40)));
        var other = Path(FillRule.NonZero, Figure(true, (40, 40), (40, 0), (0, 0), (0, 40)));

        Same([.. Places(Count(7), one).Select(p => (p.X, p.Y))], Places(Count(7), other));
        Assert.Equal(Places(Count(7), one).Select(p => p.Turn), Places(Count(7), other).Select(p => p.Turn), (a, b) => Math.Abs(a - b) < 0.01);
    }

    [Fact]
    public void An_open_line_has_one_at_each_end_facing_up_from_left_to_right()
    {
        var line = Path(FillRule.NonZero, Figure(false, (0, 0), (30, 0), (30, 30)));

        var places = Places(Count(3), line);
        Same([(0, 0), (30, 0), (30, 30)], places);
        Assert.Equal(0, places[0].Turn, 2);
        Assert.Equal(-90, places[2].Turn, 2);

        Same([(30, 0)], Places(Count(1), line)); // halfway
        Same([(0, 2), (15, 2)], [.. Places(Count(5) with { Inset = Pt(2) }, line).Take(2)]);
        Same([(7.5, 0), (22.5, 0), (30, 7.5), (30, 22.5)], Places(Count(5) with { Shift = 0.5 }, line)); // the last would be past the end
    }

    [Fact]
    public void There_are_never_more_than_the_most()
    {
        var (places, isCut) = LookPlaces.Of(Every(0.01), Box, NoSources.Instance);
        Assert.Equal(LookPoints.Most, places.Count);
        Assert.True(isCut);
        Assert.Empty(Places(Count(0), Box));
    }

    [Fact]
    public void Copies_land_with_the_layers_middle_on_each_point_turned_as_it_is()
    {
        var mark = new MadeShape(LookMade.Rectangle, Pt(4), 0, 0.5); // 4 across and 2 down
        using var path = LookShapes.Path(new CopiesShape(mark, Count(4)), Box, NoSources.Instance);

        Assert.True(path.Contains(31.9f, 10.9f)); // flat on the top
        Assert.False(path.Contains(31.9f, 11.1f));
        Assert.True(path.Contains(50.9f, 21.9f)); // on its end at the side
        Assert.False(path.Contains(51.1f, 20));
        Assert.False(path.Contains(30, 20));
    }

    [Fact]
    public void Copies_that_overlap_are_one_shape_and_keep_their_holes()
    {
        // A frame about (20, 20), its hole drawn the same way round as its edge. One copy is about (20, 0), the other about (20, 10).
        var frame = Path(FillRule.EvenOdd, Figure(true, (0, 0), (40, 0), (40, 40), (0, 40)), Figure(true, (10, 10), (30, 10), (30, 30), (10, 30)));
        using var path = LookShapes.Path(new CopiesShape(LayerShape.Instance, Count(2) with { Upright = true }), [frame], NoSources.Instance);

        Assert.Equal(SKPathFillType.Winding, path.FillType);
        Assert.True(path.Contains(20, -15)); // the first's side
        Assert.True(path.Contains(20, -5)); // the first's hole, but the second's side
        Assert.False(path.Contains(20, 5)); // a hole in both
        Assert.True(path.Contains(5, 5)); // a side of both
    }
}
