using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.Services.Tests.Design;

public sealed class PathEditsTests
{
    private static PointD P(double x, double y) => new(x, y);

    private static Anchor C(double x, double y) => Anchor.Corner(P(x, y));

    private static (Template Template, LayerId Id) WithPath(IReadOnlyList<Anchor> anchors, bool closed)
    {
        var layer = PathEdits.NewPath("Path", anchors, closed, null, null);
        return (Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(layer), layer.Id);
    }

    private static IReadOnlyList<Anchor> AnchorsOf(Template t, LayerId id) => PathEdits.Anchors(((PathLayer)t.FindLayer(id)!).Path)[0].Anchors;

    private static void Near(PointD expected, PointD actual) => Assert.True(
        Math.Abs(expected.X - actual.X) < 0.01 && Math.Abs(expected.Y - actual.Y) < 0.01, $"Expected {expected}, got {actual}.");

    [Fact]
    public void Anchors_without_handles_make_straight_lines_and_with_handles_curves()
    {
        var path = PathEdits.ToPath([new AnchorFigure([C(0, 0), new Anchor(P(10, 0), P(5, -5), P(15, 5)), C(20, 0)], Closed: false)]);

        var segments = path.Figures[0].Segments;
        Assert.IsType<CubicSegment>(segments[0]);
        Assert.IsType<CubicSegment>(segments[1]);
        Assert.Single(PathEdits.ToPath([new AnchorFigure([C(0, 0), C(10, 0)], false)]).Figures[0].Segments.OfType<LineSegment>());
    }

    [Fact]
    public void A_closed_curve_goes_to_anchors_and_back_unchanged()
    {
        var figure = new AnchorFigure([new Anchor(P(0, 0), P(-5, 5), P(5, -5)), C(20, 0), new Anchor(P(10, 20), P(15, 20), P(5, 20))], Closed: true);

        var round = PathEdits.Anchors(PathEdits.ToPath([figure]));

        Assert.True(round[0].Closed);
        Assert.Equal(3, round[0].Anchors.Count);
        for (var i = 0; i < 3; i++)
        {
            Near(figure.Anchors[i].At, round[0].Anchors[i].At);
            Near(figure.Anchors[i].In, round[0].Anchors[i].In);
            Near(figure.Anchors[i].Out, round[0].Anchors[i].Out);
        }
    }

    [Fact]
    public void A_new_path_sits_at_the_top_left_of_its_anchors()
    {
        var (t, id) = WithPath([C(30, 40), C(50, 40), C(40, 60)], closed: true);

        Assert.Equal(new RectD(30, 40, 20, 20), LayerGeometry.CardBounds(t, id));
        Near(P(0, 0), AnchorsOf(t, id)[0].At);
    }

    [Fact]
    public void Moving_an_anchor_carries_its_handles()
    {
        var (t, id) = WithPath([C(0, 0), new Anchor(P(10, 0), P(5, 0), P(15, 0)), C(20, 10)], closed: false);

        var moved = PathEdits.MoveAnchor(t, new AnchorRef(id, 0, 1), AnchorPart.Point, P(10, 5));

        var a = AnchorsOf(moved, id)[1];
        Near(P(10, 5), a.At);
        Near(P(5, 5), a.In);
        Near(P(15, 5), a.Out);
    }

    [Fact]
    public void Moving_a_smooth_handle_turns_the_other_and_alt_moves_it_alone()
    {
        var (t, id) = WithPath([C(0, 0), new Anchor(P(10, 0), P(5, 0), P(20, 0)), C(20, 10)], closed: false);
        var anchor = new AnchorRef(id, 0, 1);

        var turned = AnchorsOf(PathEdits.MoveAnchor(t, anchor, AnchorPart.Out, P(10, 10)), id)[1];
        Near(P(10, -5), turned.In); // opposite, keeping its length of 5

        var alone = AnchorsOf(PathEdits.MoveAnchor(t, anchor, AnchorPart.Out, P(10, 10), independent: true), id)[1];
        Near(P(5, 0), alone.In);
    }

    [Fact]
    public void Adding_an_anchor_to_a_curve_keeps_its_shape()
    {
        var (t, id) = WithPath([new Anchor(P(0, 0), P(0, 0), P(0, 20)), new Anchor(P(40, 0), P(40, 20), P(40, 0))], closed: false);
        var before = AnchorsOf(t, id);
        var middle = PathEdits.PointOn(before[0], before[1], 0.5);

        var after = AnchorsOf(PathEdits.AddAnchor(t, id, 0, 0, 0.5), id);

        Assert.Equal(3, after.Count);
        Near(middle, after[1].At);
        Near(PathEdits.PointOn(before[0], before[1], 0.25), PathEdits.PointOn(after[0], after[1], 0.5));
    }

    [Fact]
    public void Deleting_anchors_shrinks_the_path_then_deletes_it()
    {
        var (t, id) = WithPath([C(0, 0), C(10, 0), C(10, 10)], closed: false);

        var two = PathEdits.DeleteAnchor(t, new AnchorRef(id, 0, 1));
        Assert.Equal(2, AnchorsOf(two, id).Count);

        Assert.Null(PathEdits.DeleteAnchor(two, new AnchorRef(id, 0, 0)).FindLayer(id));
    }

    [Fact]
    public void Anchors_and_segments_are_found_near_the_pointer()
    {
        var (t, id) = WithPath([C(0, 0), C(20, 0)], closed: false);
        var path = ((PathLayer)t.FindLayer(id)!).Path;

        Assert.Equal((0, 1), PathEdits.AnchorAt(path, P(19, 1), 2));
        var hit = PathEdits.SegmentAt(path, P(5, 1), 2);
        Assert.NotNull(hit);
        Assert.Equal(0.25, hit.Value.T, 1);
        Assert.Null(PathEdits.SegmentAt(path, P(5, 10), 2));
    }

    [Fact]
    public void Resizing_a_path_moves_its_points_and_keeps_its_outline_width()
    {
        var layer = PathEdits.NewPath("Path", [C(10, 10), C(30, 10), C(30, 30)], true, null, new Stroke(new SolidPaint(RgbColour.Black), Length.Point(2)));
        var t = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(layer);

        var resized = TemplateEdits.Resize(t, layer.Id, new RectD(0, 0, 40, 10));

        var r = (PathLayer)resized.FindLayer(layer.Id)!;
        Assert.Equal((1.0, 1.0), (r.Transform.ScaleX, r.Transform.ScaleY));
        var box = LayerGeometry.CardBounds(resized, layer.Id);
        Assert.Equal(10, box.X, 2);
        Assert.Equal(40, box.Width, 2);
        Assert.Equal(10, box.Height, 2);
    }
}
