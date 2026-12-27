using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.Services.Tests.Design;

public sealed class TemplateEditsTests
{
    private static readonly Length Ten = Length.Point(10);

    private readonly RectangleLayer _a = RectangleLayer.Create("A", Ten, Ten, Ten * 2, Ten);
    private readonly RectangleLayer _b = RectangleLayer.Create("B", Ten * 5, Ten * 3, Ten, Ten * 2);
    private readonly EllipseLayer _c = EllipseLayer.Create("C", Ten * 10, Ten * 6, Ten, Ten);
    private readonly Template _t;

    public TemplateEditsTests() => _t = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(_a).AddLayer(_b).AddLayer(_c);

    private static RectD Box(Template t, Layer l) => Round(LayerGeometry.CardBounds(t, l.Id));

    private static RectD Near(RectD r) => new(Math.Round(r.X, 2), Math.Round(r.Y, 2), Math.Round(r.Width, 2), Math.Round(r.Height, 2));

    private static RectD Round(RectD r) => new(Math.Round(r.X, 3), Math.Round(r.Y, 3), Math.Round(r.Width, 3), Math.Round(r.Height, 3));

    [Theory]
    [InlineData(0, 0, 50, 100, 50)]
    [InlineData(90, 50, 100, 50, 0)]
    [InlineData(45, 0, 100, 100, 0)]
    public void Gradient_angles_turn_anticlockwise_like_illustrator(double degrees, double x1, double y1, double x2, double y2)
    {
        var box = new RectD(0, 0, 100, 100);
        var stops = new ValueList<GradientStop>([new GradientStop(0, RgbColour.White), new GradientStop(1, RgbColour.Black)]);

        var gradient = TemplateEdits.LinearAcross(box, degrees, stops);

        Assert.Equal(x1, gradient.Start.X.Points, 6);
        Assert.Equal(y1, gradient.Start.Y.Points, 6);
        Assert.Equal(x2, gradient.End.X.Points, 6);
        Assert.Equal(y2, gradient.End.Y.Points, 6);
        Assert.Equal(degrees, TemplateEdits.AngleOf(gradient), 6);
    }

    /// <summary>What the node panel's pictures are made from: a disc with stars in a card with a shadow showed the stars before there were any.</summary>
    [Fact]
    public void A_layer_on_its_own_keeps_its_look_but_not_those_of_the_groups_around_it()
    {
        LookNode input = new(NodeId.New(), "layer.in", default), output = new(NodeId.New(), "look.out", default);
        var plain = new LookGraph([input, output], [new LookLink(input.Id, "Picture", output.Id, "Look")]);
        var inner = GroupLayer.Create("Inner", [_a, _b]);
        var outer = GroupLayer.Create("Outer", [inner]);
        var t = (_t with { Layers = [outer, _c] }).SetLook(outer.Id, plain).SetLook(inner.Id, plain).SetLook(_a.Id, plain).SetLook(_c.Id, plain);

        var alone = TemplateEdits.OnItsOwn(t, _a.Id);
        Assert.NotNull(alone.LookOf(_a.Id));
        Assert.Null(alone.LookOf(inner.Id));
        Assert.Null(alone.LookOf(outer.Id));
        Assert.Equal([outer.Id, inner.Id, _a.Id], alone.AllLayers().Where(l => l.Visible).Select(l => l.Id));

        // A group on its own has what is in it as it is, looks and all.
        Assert.NotNull(TemplateEdits.OnItsOwn(t, inner.Id).LookOf(_a.Id));
    }

    [Fact]
    public void Moving_shifts_layers_on_the_card_even_inside_a_scaled_group()
    {
        Assert.Equal(new RectD(15, 7, 20, 10), Box(TemplateEdits.Move(_t, [_a.Id], 5, -3), _a));

        var (grouped, group) = TemplateEdits.Group(_t, [_a.Id], "G");
        grouped = grouped.UpdateLayer(group, g => g with { Transform = g.Transform with { ScaleX = 2 } });
        var before = Box(grouped, _a);
        var moved = TemplateEdits.Move(grouped, [_a.Id], 10, 0);
        Assert.Equal(before with { X = before.X + 10 }, Box(moved, _a));
    }

    [Fact]
    public void Moving_a_group_and_its_member_together_moves_the_member_once()
    {
        var (grouped, group) = TemplateEdits.Group(_t, [_a.Id, _b.Id], "G");

        var moved = TemplateEdits.Move(grouped, [group, _a.Id], 10, 0);

        Assert.Equal(Box(grouped, _a) with { X = 20 }, Box(moved, _a));
    }

    [Fact]
    public void Resizing_changes_a_boxs_size_and_a_paths_points()
    {
        var resized = TemplateEdits.Resize(_t, _a.Id, new RectD(-5, 0, 40, 20));
        var box = Assert.IsType<RectangleLayer>(resized.FindLayer(_a.Id));
        Assert.Equal((40.0, 20.0), (box.Width.Points, box.Height.Points));
        Assert.Equal(new RectD(5, 10, 40, 20), Box(resized, _a));

        var path = PathLayer.Create("P", new PathGeometry([new PathFigure(LengthPoint.Origin, [new LineSegment(new LengthPoint(Ten, Ten))], false)]));
        var withPath = _t.AddLayer(path);
        var stretched = TemplateEdits.Resize(withPath, path.Id, new RectD(0, 0, 30, 10));
        Assert.Equal(1, stretched.FindLayer(path.Id)!.Transform.ScaleX, 6);
        Assert.Equal(new RectD(0, 0, 30, 10), Box(stretched, path));
    }

    [Fact]
    public void Resizing_never_collapses_a_box()
    {
        var squashed = TemplateEdits.Resize(_t, _a.Id, new RectD(0, 0, -20, 0));

        Assert.Equal(TemplateEdits.MinimumSize, ((RectangleLayer)squashed.FindLayer(_a.Id)!).Width.Points, 2);
    }

    [Fact]
    public void Rotating_turns_layers_around_a_pivot()
    {
        var turned = TemplateEdits.Rotate(_t, [_a.Id], 90, new PointD(10, 10));
        var layer = turned.FindLayer(_a.Id)!;

        Assert.Equal(90, layer.Transform.Rotation, 6);
        Assert.Equal(new RectD(0, 10, 10, 20), Box(turned, _a)); // 20 wide, 10 tall → 10 wide, 20 tall, left of the pivot
        Assert.Equal(-90, TemplateEdits.Rotate(turned, [_a.Id], 180, new PointD(10, 10)).FindLayer(_a.Id)!.Transform.Rotation, 6);
    }

    [Fact]
    public void Aligning_lines_layers_up_and_a_single_layer_lines_up_with_the_card()
    {
        var card = new RectD(0, 0, 100, 100);
        var left = TemplateEdits.Align(_t, [_a.Id, _b.Id], AlignTo.Left, card);
        Assert.Equal(10, Box(left, _b).X);

        var bottom = TemplateEdits.Align(_t, [_a.Id, _b.Id], AlignTo.Bottom, card);
        Assert.Equal(Box(bottom, _a).Bottom, Box(bottom, _b).Bottom);

        var centred = TemplateEdits.Align(_t, [_a.Id], AlignTo.Centre, card);
        Assert.Equal(50, Box(centred, _a).Centre.X);
    }

    [Fact]
    public void Distributing_makes_the_gaps_equal_and_keeps_the_ends()
    {
        var spread = TemplateEdits.Distribute(_t, [_a.Id, _b.Id, _c.Id], horizontally: true);

        var (a, b, c) = (Box(spread, _a), Box(spread, _b), Box(spread, _c));
        Assert.Equal(b.X - a.Right, c.X - b.Right, 3);
        Assert.Equal((Box(_t, _a), Box(_t, _c)), (a, c));
        Assert.Same(_t, TemplateEdits.Distribute(_t, [_a.Id, _b.Id], horizontally: true));
    }

    [Fact]
    public void Arranging_moves_layers_up_and_down_among_their_siblings()
    {
        static string[] Order(Template t) => [.. t.Layers.Select(l => l.Name)];

        Assert.Equal(["B", "A", "C"], Order(TemplateEdits.Arrange(_t, [_a.Id], 1)));
        Assert.Equal(["B", "C", "A"], Order(TemplateEdits.Arrange(_t, [_a.Id], int.MaxValue / 2)));
        Assert.Equal(["C", "A", "B"], Order(TemplateEdits.Arrange(_t, [_c.Id], -10)));
        Assert.Equal(["C", "A", "B"], Order(TemplateEdits.Arrange(_t, [_a.Id, _b.Id], 1)));
        Assert.Equal(["A", "B", "C"], Order(TemplateEdits.Arrange(_t, [_a.Id, _b.Id], -1)));
    }

    [Fact]
    public void Grouping_keeps_places_order_and_rules_and_ungrouping_restores_them()
    {
        var rule = new VariantRule(Condition.Always, [new ShowLayer(_a.Id, false)]);
        var withRule = _t with { Rules = [rule] };

        var (grouped, group) = TemplateEdits.Group(withRule, [_c.Id, _a.Id], "G");

        Assert.Equal(["B", "G"], grouped.Layers.Select(l => l.Name));
        Assert.Equal(["A", "C"], ((GroupLayer)grouped.FindLayer(group)!).Layers.Select(l => l.Name));
        Assert.Equal(Box(_t, _a), Box(grouped, _a));
        Assert.Equal([rule], grouped.Rules);

        var moved = grouped.UpdateLayer(group, g => g with { Transform = new Transform(Ten, Ten, 30), Opacity = 0.5 });
        var before = Box(moved, _c);
        var ungrouped = TemplateEdits.Ungroup(moved, group);

        Assert.Equal(["B", "A", "C"], ungrouped.Layers.Select(l => l.Name));
        Assert.Equal(Near(before), Near(Box(ungrouped, _c))); // positions are whole EMUs, so allow a thousandth of a point
        Assert.Equal(0.5, ungrouped.FindLayer(_c.Id)!.Opacity);
        Assert.Equal([rule], ungrouped.Rules);
    }

    [Fact]
    public void A_group_turned_and_stretched_unevenly_cannot_be_ungrouped()
    {
        var (grouped, group) = TemplateEdits.Group(_t, [_a.Id], "G");
        var skewing = grouped.UpdateLayer(_a.Id, l => l with { Transform = l.Transform with { Rotation = 30 } })
            .UpdateLayer(group, g => g with { Transform = g.Transform with { ScaleX = 2 } });

        Assert.Throws<InvalidOperationException>(() => TemplateEdits.Ungroup(skewing, group));
    }

    [Fact]
    public void Only_layers_side_by_side_can_be_grouped()
    {
        var (grouped, _) = TemplateEdits.Group(_t, [_a.Id], "G");

        Assert.Throws<InvalidOperationException>(() => TemplateEdits.Group(grouped, [_a.Id, _b.Id], "H"));
    }

    [Fact]
    public void A_moving_box_snaps_its_nearest_edge_or_centre_to_a_line()
    {
        var lines = SnapLines.For(_t, [_a.Id]);

        var snap = Snap.Find(new RectD(48, 1, 10, 10), lines, 3);

        Assert.Equal((2.0, -1.0), (snap.Dx, snap.Dy)); // left edge 48 → 50 (B's left), top 1 → 0 (trim)
        Assert.Equal((50.0, 0.0), (snap.LineX, snap.LineY));
        Assert.Equal(Snap.None with { }, Snap.Find(new RectD(300, 300, 1, 1), new SnapLines([0], [0]), 3));
    }
}
