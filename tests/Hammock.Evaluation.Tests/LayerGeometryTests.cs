using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

public sealed class LayerGeometryTests
{
    private static readonly Length Ten = Length.Point(10);

    private static void Near(PointD expected, PointD actual)
    {
        Assert.Equal(expected.X, actual.X, 6);
        Assert.Equal(expected.Y, actual.Y, 6);
    }

    [Fact]
    public void A_transform_scales_then_rotates_then_moves()
    {
        var t = Affine.Of(new Transform(Length.Point(100), Length.Point(50), Rotation: 90, ScaleX: 2));

        // (10, 0) → scaled (20, 0) → rotated a quarter turn clockwise (0, 20) → moved (100, 70).
        Near(new PointD(100, 70), t.Apply(new PointD(10, 0)));
    }

    [Fact]
    public void Inverting_undoes_a_transform_and_a_flat_one_has_no_inverse()
    {
        var t = Affine.Of(new Transform(Length.Point(3), Length.Point(4), 30, 2, 0.5));
        var p = new PointD(7, -2);

        Near(p, t.Invert()!.Value.Apply(t.Apply(p)));
        Assert.Null(Affine.Scale(0, 1).Invert());
    }

    [Fact]
    public void A_nested_layer_is_placed_through_its_groups()
    {
        var box = RectangleLayer.Create("Box", Ten, Ten, Ten, Ten);
        var group = GroupLayer.Create("Group", box) with { Transform = Transform.At(Length.Point(100), Length.Point(200)) };
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(group);

        Assert.Equal(new RectD(110, 210, 10, 10), LayerGeometry.CardBounds(template, box.Id));
        Assert.Equal(new RectD(110, 210, 10, 10), LayerGeometry.CardBounds(template, group.Id));
        Assert.Equal(Affine.Translation(100, 200), LayerGeometry.ParentToCard(template, box.Id));
    }

    [Fact]
    public void A_path_is_bounded_by_its_points_and_curve_handles()
    {
        var path = new PathGeometry([new PathFigure(LengthPoint.Origin,
            [new CubicSegment(new LengthPoint(Ten, -Ten), new LengthPoint(Ten * 2, -Ten), new LengthPoint(Ten * 3, Length.Zero))], false)]);

        Assert.Equal(new RectD(0, -10, 30, 10), LayerGeometry.LocalBounds(PathLayer.Create("P", path)));
    }

    [Fact]
    public void A_click_picks_the_topmost_visible_unlocked_top_level_layer()
    {
        var bottom = RectangleLayer.Create("Bottom", Length.Zero, Length.Zero, Ten * 10, Ten * 10);
        var top = RectangleLayer.Create("Top", Ten, Ten, Ten, Ten);
        var hidden = RectangleLayer.Create("Hidden", Ten, Ten, Ten, Ten) with { Visible = false };
        var locked = RectangleLayer.Create("Locked", Ten, Ten, Ten, Ten) with { Locked = true };
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(bottom).AddLayer(top).AddLayer(hidden).AddLayer(locked);

        Assert.Equal(top.Id, LayerGeometry.HitTest(template, new PointD(15, 15)));
        Assert.Equal(bottom.Id, LayerGeometry.HitTest(template, new PointD(50, 50)));
        Assert.Null(LayerGeometry.HitTest(template, new PointD(500, 500)));
    }

    [Fact]
    public void A_click_inside_a_group_picks_the_group_and_a_rotated_box_is_hit_by_its_true_shape()
    {
        var inner = RectangleLayer.Create("Inner", Ten, Ten, Ten, Ten);
        var group = GroupLayer.Create("Group", inner);
        var diamond = RectangleLayer.Create("Diamond", Length.Point(100), Length.Zero, Ten * 2, Ten * 2) with
        {
            Transform = new Transform(Length.Point(100), Length.Zero, Rotation: 45),
        };
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(group).AddLayer(diamond);

        Assert.Equal(group.Id, LayerGeometry.HitTest(template, new PointD(15, 15)));
        Assert.Equal(diamond.Id, LayerGeometry.HitTest(template, new PointD(100, 14))); // inside the turned square
        Assert.Null(LayerGeometry.HitTest(template, new PointD(110, 2))); // inside its upright bounds only
    }

    [Fact]
    public void A_marquee_finds_the_top_level_layers_it_touches()
    {
        var a = RectangleLayer.Create("A", Length.Zero, Length.Zero, Ten, Ten);
        var b = RectangleLayer.Create("B", Ten * 5, Ten * 5, Ten, Ten);
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(a).AddLayer(b);

        Assert.Equal([a.Id], LayerGeometry.InArea(template, new RectD(5, 5, 10, 10)));
        Assert.Equal([a.Id, b.Id], LayerGeometry.InArea(template, new RectD(0, 0, 100, 100)));
    }
}
