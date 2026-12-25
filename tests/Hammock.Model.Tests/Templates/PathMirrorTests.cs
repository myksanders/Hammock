using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Templates;

public sealed class PathMirrorTests
{
    private static LengthPoint P(decimal x, decimal y) => LengthPoint.Mm(x, y);

    private static LineSegment To(decimal x, decimal y) => new(P(x, y));

    private static PathMirror LeftRight(decimal x) => new(Length.Millimetre(x), null);

    private static PathGeometry Path(params ReadOnlySpan<PathFigure> figures) => new([.. figures]);

    [Fact]
    public void A_half_ending_on_the_axis_at_both_ends_makes_one_closed_shape()
    {
        var gem = LeftRight(10).Whole(Path(new PathFigure(P(10, 0), [To(4, 5), To(10, 12)], false)));

        var figure = Assert.Single(gem.Figures);
        Assert.True(figure.Closed);
        Assert.Equal(P(10, 0), figure.Start);
        Assert.Equal([To(4, 5), To(10, 12), To(16, 5)], figure.Segments);
    }

    [Fact]
    public void Curves_come_back_with_their_handles_reflected()
    {
        var half = new PathFigure(P(10, 0), [new CubicSegment(P(5, 0), P(2, 3), P(2, 6)), new CubicSegment(P(2, 9), P(5, 12), P(10, 12))], false);

        var figure = Assert.Single(LeftRight(10).Whole(Path(half)).Figures);

        Assert.Equal(
            [.. half.Segments, new CubicSegment(P(15, 12), P(18, 9), P(18, 6)), new CubicSegment(P(18, 3), P(15, 0), P(10, 0))],
            figure.Segments);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_half_with_one_end_on_the_axis_carries_on_to_the_other_side_and_stays_open(bool startsThere)
    {
        var half = startsThere ? new PathFigure(P(10, 0), [To(4, 5)], false) : new PathFigure(P(4, 5), [To(10, 0)], false);

        var figure = Assert.Single(LeftRight(10).Whole(Path(half)).Figures);

        Assert.False(figure.Closed);
        Assert.Equal(startsThere ? new PathFigure(P(16, 5), [To(10, 0), To(4, 5)], false) : new PathFigure(P(4, 5), [To(10, 0), To(16, 5)], false), figure);
    }

    [Fact]
    public void A_shape_away_from_the_axis_gets_a_twin_drawn_the_same_way_round()
    {
        var wing = new PathFigure(P(0, 0), [To(4, 0), To(4, 6)], true);

        var figures = LeftRight(10).Whole(Path(wing)).Figures;

        Assert.Equal(2, figures.Count);
        Assert.Equal(wing, figures[0]);
        Assert.True(figures[1].Closed);
        Assert.Equal(Math.Sign(Area(figures[0])), Math.Sign(Area(figures[1])));
    }

    [Fact]
    public void A_straight_side_along_the_axis_disappears_into_the_shape()
    {
        var door = new PathFigure(P(4, 0), [To(10, 0), To(10, 8), To(4, 8)], true);

        var figure = Assert.Single(LeftRight(10).Whole(Path(door)).Figures);

        Assert.True(figure.Closed);
        Assert.Equal(new HashSet<LengthPoint> { P(4, 0), P(10, 0), P(10, 8), P(4, 8), P(16, 0), P(16, 8) }, [figure.Start, .. figure.Segments.Select(s => s.To)]);
    }

    [Fact]
    public void A_quarter_with_an_end_on_each_axis_makes_a_whole_frame()
    {
        var frame = new PathMirror(Length.Millimetre(20), Length.Millimetre(30)).Whole(Path(new PathFigure(P(20, 0), [To(2, 0), To(0, 2), To(0, 30)], false)));

        var figure = Assert.Single(frame.Figures);
        Assert.True(figure.Closed);
        HashSet<LengthPoint> corners = [figure.Start, .. figure.Segments.Select(s => s.To)];
        Assert.Superset(new HashSet<LengthPoint> { P(2, 0), P(38, 0), P(40, 2), P(40, 58), P(38, 60), P(2, 60), P(0, 58), P(0, 2) }, corners);
    }

    [Fact]
    public void Ends_a_hair_off_the_axis_still_meet_on_it()
    {
        var almost = new LengthPoint(Length.FromEmu(Length.Millimetre(10).Emu - 40), Length.Zero);

        var figure = Assert.Single(LeftRight(10).Whole(Path(new PathFigure(almost, [To(4, 5), To(10, 12)], false))).Figures);

        Assert.True(figure.Closed);
        Assert.Equal(P(10, 0), figure.Start);
    }

    private static double Area(PathFigure figure)
    {
        LengthPoint[] p = [figure.Start, .. figure.Segments.Select(s => s.To)];
        return Enumerable.Range(0, p.Length).Sum(i => (p[i].X.Points * p[(i + 1) % p.Length].Y.Points) - (p[(i + 1) % p.Length].X.Points * p[i].Y.Points));
    }
}
