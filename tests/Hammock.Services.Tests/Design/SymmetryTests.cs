using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>Symmetrical paths (ADR 0055): drawn, edited on either side, and taken apart again.</summary>
public sealed class SymmetryTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly DesignSession _d;

    public SymmetryTests()
    {
        _c = new TemplateCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _d = new DesignSession(_c, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text")) { Tool = DesignTool.Pen };

        // A card 200 × 300 points: its middle is at (100, 150).
        _c.Apply("Size", id, t => t with { Size = new PhysicalSize(Length.Point(200), Length.Point(300)) });
    }

    private Template T => _d.Template;

    private PathLayer Path => (PathLayer)T.Layers[^1];

    private void Click(double x, double y, DragKeys keys = DragKeys.None)
    {
        _d.Press(new PointD(x, y), keys, Reach);
        _d.Release();
    }

    private void Drag(double x, double y, double toX, double toY, DragKeys keys = DragKeys.None)
    {
        _d.Press(new PointD(x, y), keys, Reach);
        _d.DragTo(new PointD((x + toX) / 2, (y + toY) / 2), keys, Reach);
        _d.DragTo(new PointD(toX, toY), keys, Reach);
        _d.Release();
    }

    private static void Near(PointD expected, PointD actual)
    {
        Assert.Equal(expected.X, actual.X, 2);
        Assert.Equal(expected.Y, actual.Y, 2);
    }

    // What shows of a path, on the card.
    private List<AnchorFigure> Whole(PathLayer? path = null)
    {
        path ??= Path;
        var toCard = LayerGeometry.ToCard(T, path.Id);
        return [.. PathEdits.Anchors(path.Outline).Select(f => f with { Anchors = [.. f.Anchors.Select(a => a.Map(toCard.Apply))] })];
    }

    private void Shows(params (double X, double Y)[] points)
    {
        var shown = Whole().SelectMany(f => f.Anchors).Select(a => (Math.Round(a.At.X, 1), Math.Round(a.At.Y, 1))).ToHashSet();
        Assert.Equal(points.ToHashSet(), shown);
    }

    private void DrawGem()
    {
        _d.PenSymmetry = MirrorAxes.LeftRight;
        Click(100, 40);
        Click(60, 80);
        Click(100, 160);
    }

    private void DirectSelect()
    {
        _d.Tool = DesignTool.Select;
        _d.Select([Path.Id]);
        _d.Tool = DesignTool.DirectSelect;
    }

    [Fact]
    public void Drawing_from_the_axis_and_back_to_it_finishes_a_closed_symmetrical_shape()
    {
        DrawGem();

        Assert.Null(_d.PenAnchors);
        Shows((100, 40), (60, 80), (100, 160), (140, 80));
        Assert.True(Assert.Single(Whole()).Closed);
        Assert.NotNull(Path.Fill);
        Assert.Equal(MirrorAxes.LeftRight, _d.Symmetry);
    }

    [Fact]
    public void A_click_on_the_other_side_draws_on_the_side_begun()
    {
        _d.PenSymmetry = MirrorAxes.LeftRight;
        Click(100, 40);
        Click(60, 80);
        _d.Hover(new PointD(150, 100), DragKeys.None, Reach);
        Near(new PointD(50, 100), _d.PenHover!.Value);
        Click(150, 100);

        Near(new PointD(50, 100), _d.PenAnchors![2].At);
        Near(new PointD(150, 100), Assert.Single(_d.PenReflections).Apply(_d.PenAnchors[2].At));
        Click(101, 160); // near the axis: on it
        Shows((100, 40), (60, 80), (50, 100), (100, 160), (140, 80), (150, 100));
    }

    [Fact]
    public void A_handle_pulled_on_the_other_side_follows_the_pointer_there()
    {
        _d.PenSymmetry = MirrorAxes.LeftRight;
        Click(100, 40);
        Click(60, 80);
        Drag(150, 120, 150, 140);

        var last = _d.PenAnchors![2];
        Near(new PointD(50, 120), last.At);
        Near(new PointD(50, 140), last.Out);
    }

    [Fact]
    public void A_curve_through_the_axis_is_smooth_whichever_way_its_handle_is_pulled()
    {
        _d.PenSymmetry = MirrorAxes.LeftRight;
        Drag(100, 40, 75, 48);
        Click(60, 80);
        Drag(100, 160, 125, 150);

        var figure = Assert.Single(Whole());
        Near(new PointD(75, 40), figure.Anchors[0].Out);
        Near(new PointD(125, 40), figure.Anchors[0].In);
        Near(new PointD(75, 160), figure.Anchors[2].In);
        Near(new PointD(125, 160), figure.Anchors[2].Out);
    }

    [Fact]
    public void Undo_takes_back_a_symmetrical_path_point_by_point_and_then_whole()
    {
        _d.PenSymmetry = MirrorAxes.LeftRight;
        Click(100, 40);
        Click(60, 80);
        Assert.True(_d.UndoPen());
        Assert.Single(_d.PenAnchors!);
        Click(60, 80);
        Click(100, 160);

        _s.Document.Undo();
        Assert.Empty(T.Layers);
        _s.Document.Redo();
        Assert.NotNull(Path.Mirror);
    }

    [Fact]
    public void A_path_that_never_meets_the_axis_gets_a_twin()
    {
        _d.PenSymmetry = MirrorAxes.LeftRight;
        Click(20, 40);
        Click(60, 80);
        Click(20, 80);
        Click(20, 40);

        Assert.Equal(2, Whole().Count);
        Shows((20, 40), (60, 80), (20, 80), (180, 40), (140, 80), (180, 80));
    }

    [Fact]
    public void Four_way_symmetry_makes_a_frame_from_one_corner()
    {
        _d.PenSymmetry = MirrorAxes.Both;
        Click(100, 10);
        Click(20, 10);
        Click(10, 20);
        Click(10, 150);

        Assert.Null(_d.PenAnchors);
        Assert.True(Assert.Single(Whole()).Closed);
        Shows((100, 10), (20, 10), (10, 20), (10, 150), (10, 280), (20, 290), (100, 290), (180, 290), (190, 280), (190, 150), (190, 20), (180, 10));
    }

    [Theory]
    [InlineData(60, 50)]
    [InlineData(140, 150)]
    public void Dragging_a_point_on_either_side_moves_both(double from, double to)
    {
        DrawGem();
        DirectSelect();

        Assert.Equal(PathPart.Anchor, _d.PathPartAt(new PointD(from, 80), Reach));
        Drag(from, 80, to, 95);

        Shows((100, 40), (50, 95), (100, 160), (150, 95));
        _s.Document.Undo();
        Shows((100, 40), (60, 80), (100, 160), (140, 80));
    }

    [Fact]
    public void The_line_on_the_other_side_bends_and_takes_new_points()
    {
        DrawGem();
        DirectSelect();
        Drag(120, 60, 130, 50, DragKeys.Alt); // halfway along the reflected line

        var figure = Assert.Single(Whole());
        Assert.True(figure.Anchors[0].HasHandles);
        _s.Document.Undo();

        _d.Tool = DesignTool.AddAnchor;
        Click(120, 60);
        Shows((100, 40), (80, 60), (60, 80), (100, 160), (140, 80), (120, 60));
    }

    [Fact]
    public void A_point_dragged_over_the_axis_stops_on_it()
    {
        DrawGem();
        DirectSelect();
        Drag(60, 80, 130, 90);

        Shows((100, 40), (100, 90), (100, 160));
    }

    [Fact]
    public void The_points_on_the_axis_slide_along_it_and_the_shape_stays_whole()
    {
        DrawGem();
        DirectSelect();
        Drag(100, 40, 85, 20);

        Shows((100, 20), (60, 80), (100, 160), (140, 80));
        Assert.True(Assert.Single(Whole()).Closed);
    }

    [Fact]
    public void Dragging_every_point_moves_the_shape_with_its_axis()
    {
        DrawGem();
        DirectSelect();
        Drag(50, 30, 105, 170); // a box round one side picks its points
        Assert.Equal(3, _d.SelectedAnchors.Count);
        Drag(140, 80, 160, 90); // taken by a point on the other side

        Shows((120, 50), (80, 90), (120, 170), (160, 90));
    }

    [Fact]
    public void A_box_round_the_other_side_picks_its_points()
    {
        DrawGem();
        DirectSelect();
        Drag(160, 60, 130, 95);

        Assert.Equal(1, Assert.Single(_d.SelectedAnchors).Index);
    }

    [Fact]
    public void Smooth_on_the_axis_is_square_to_it_and_corners_are_corners()
    {
        DrawGem();
        DirectSelect();
        Click(100, 40);
        _d.MakeSmooth();

        var top = Whole()[0].Anchors[0];
        Assert.Equal(40, top.Out.Y, 2);
        Assert.True(top.IsSmooth);

        _d.MakeCorners();
        Assert.False(Whole()[0].Anchors[0].HasHandles);
    }

    [Fact]
    public void A_handle_on_the_axis_can_still_make_a_point_and_clicks_to_smooth_when_nearly_so()
    {
        DrawGem();
        DirectSelect();
        Click(100, 40);
        _d.MakeSmooth();
        var handle = Assert.Single(_d.ShownHandles, h => h.Part == AnchorPart.Out).At;

        Drag(handle.X, handle.Y, 80, 60);
        Near(new PointD(80, 60), Whole()[0].Anchors[0].Out);
        Near(new PointD(120, 60), Whole()[0].Anchors[0].In);

        Drag(80, 60, 80, 41);
        Near(new PointD(80, 40), Whole()[0].Anchors[0].Out);
    }

    [Fact]
    public void Removing_the_point_on_the_axis_runs_straight_across()
    {
        DrawGem();
        DirectSelect();
        Click(100, 40);
        _d.RemovePoints();

        Assert.True(Assert.Single(Whole()).Closed);
        Shows((100, 80), (60, 80), (100, 160), (140, 80));
    }

    [Fact]
    public void Deleting_the_point_on_the_axis_opens_the_shape_there()
    {
        DrawGem();
        DirectSelect();
        Click(100, 40);
        _d.DeleteSelection();

        Assert.False(Assert.Single(Whole()).Closed);
        Shows((60, 80), (100, 160), (140, 80));
    }

    [Fact]
    public void Turning_symmetry_on_cuts_a_shape_across_the_axis_and_keeps_the_side_that_reaches_furthest()
    {
        Click(70, 40);
        Click(160, 60);
        Click(110, 120);
        Click(70, 40);
        _d.Select([Path.Id]);

        _d.SetSymmetry(MirrorAxes.LeftRight);

        Assert.True(Assert.Single(Whole()).Closed);
        var points = Whole()[0].Anchors.Select(a => a.At).ToList();
        Assert.Contains(points, p => Math.Abs(p.X - 160) < 0.01);
        Assert.Contains(points, p => Math.Abs(p.X - 40) < 0.01);
        Assert.DoesNotContain(points, p => Math.Abs(p.X - 70) < 0.01);
        Assert.Equal(2, points.Count(p => Math.Abs(p.X - 100) < 0.01));
    }

    [Fact]
    public void An_ellipse_across_the_axis_keeps_its_look_and_off_again_is_an_ordinary_path()
    {
        var ellipse = EllipseLayer.Create("Moon", Length.Point(60), Length.Point(120), Length.Point(80), Length.Point(60), NewShapes.Fill);
        _c.Apply("Add", T.Id, t => t with { Layers = [ellipse] });
        _d.Select([ellipse.Id]);

        _d.SetSymmetry(MirrorAxes.Both);
        Assert.Equal(ellipse.Id, Path.Id);
        Assert.Equal(2, PathEdits.Anchors(Path.Path).Single().Anchors.Count); // a quarter
        Shows((100, 120), (60, 150), (100, 180), (140, 150));
        Assert.All(Whole()[0].Anchors, a => Assert.True(a.IsSmooth));

        _d.SetSymmetry(MirrorAxes.TopBottom);
        Assert.Equal(MirrorAxes.TopBottom, _d.Symmetry);
        Shows((100, 120), (60, 150), (100, 180), (140, 150));

        _d.SetSymmetry(MirrorAxes.None);
        Assert.Null(Path.Mirror);
        Assert.Equal(4, PathEdits.Anchors(Path.Path).Single().Anchors.Count);
        Shows((100, 120), (60, 150), (100, 180), (140, 150));
    }

    [Fact]
    public void A_shape_beside_the_middle_gets_a_twin_until_it_is_made_symmetrical_about_itself()
    {
        Click(20, 40);
        Click(60, 40);
        Click(60, 80);
        Click(20, 80);
        Click(20, 40);
        _d.Select([Path.Id]);

        _d.SetSymmetry(MirrorAxes.LeftRight);
        Assert.Equal(2, Whole().Count);
        Assert.Equal(100, _d.SymmetryPlace.X!.Value, 2);

        _d.CentreSymmetryOnShape();
        Assert.True(Assert.Single(Whole()).Closed);
        Assert.Equal(40, _d.SymmetryPlace.X!.Value, 2);

        _d.CentreSymmetryOnCard(); // it meets its reflection, so it moves there whole
        Assert.Equal(100, _d.SymmetryPlace.X!.Value, 2);
        Shows((100, 40), (80, 40), (80, 80), (100, 80), (120, 40), (120, 80));
    }

    [Fact]
    public void Dragging_the_axis_takes_the_points_on_it_along_and_stops_at_the_others()
    {
        DrawGem();
        DirectSelect();
        var grip = Assert.Single(_d.SymmetryLines(Reach)).From;
        Near(new PointD(100, 30), grip);

        _d.Press(grip, DragKeys.None, Reach);
        _d.DragTo(new PointD(120, 30), DragKeys.Shift, Reach);
        _d.Release();
        Shows((120, 40), (60, 80), (120, 160), (180, 80));

        _d.PlaceSymmetry(MirrorAxes.LeftRight, 10);
        Assert.Equal(60, _d.SymmetryPlace.X!.Value, 2);
        _s.Document.Undo();
        _s.Document.Undo();
        Shows((100, 40), (60, 80), (100, 160), (140, 80));
    }

    [Fact]
    public void Join_takes_an_open_end_to_the_axis()
    {
        _d.PenSymmetry = MirrorAxes.LeftRight;
        Click(60, 40);
        Click(50, 80);
        Click(100, 160);
        Assert.False(Assert.Single(Whole()).Closed);

        Assert.True(_d.Join());
        Assert.True(Assert.Single(Whole()).Closed);
        Shows((100, 40), (60, 40), (50, 80), (100, 160), (140, 40), (150, 80));
        Assert.False(_d.Join());
    }

    [Fact]
    public void Joining_with_another_path_joins_the_whole_of_what_shows()
    {
        _d.PenSymmetry = MirrorAxes.LeftRight;
        Click(60, 40);
        Click(100, 60);
        var arch = Path.Id;
        _d.PenSymmetry = MirrorAxes.None;
        _d.Tool = DesignTool.Select;
        _d.Tool = DesignTool.Pen;
        Click(145, 45);
        Click(150, 90);
        _d.FinishPen();
        _d.Select([arch, Path.Id]);

        Assert.True(_d.Join());

        Assert.Null(Path.Mirror);
        Assert.Single(T.Layers);
        Shows((60, 40), (100, 60), (140, 40), (145, 45), (150, 90));
        _s.Document.Undo();
        Assert.NotNull(((PathLayer)T.FindLayer(arch)!).Mirror);
    }

    [Fact]
    public void The_pen_carries_on_from_an_open_end_on_either_side()
    {
        _d.PenSymmetry = MirrorAxes.LeftRight;
        Click(60, 40);
        Click(50, 80);
        Click(100, 160);
        _d.PenSymmetry = MirrorAxes.None;
        _d.Tool = DesignTool.Pen;

        Assert.Equal(PenAction.Continue, _d.PenActionAt(new PointD(140, 40), DragKeys.None, Reach));
        Click(140, 40);
        Click(100, 20);

        Assert.Single(T.Layers);
        Assert.True(Assert.Single(Whole()).Closed);
        Shows((100, 20), (60, 40), (50, 80), (100, 160), (140, 40), (150, 80));
    }

    [Fact]
    public void Resizing_turning_and_flipping_keep_the_symmetry()
    {
        DrawGem();
        var box = LayerGeometry.LocalBounds(Path);
        _c.Apply("Resize", T.Id, t => TemplateEdits.Resize(t, Path.Id, box with { Width = box.Width * 2 }));
        Shows((140, 40), (60, 80), (140, 160), (220, 80));

        _d.Select([Path.Id]);
        _d.Flip(ReflectAcross.LeftRight);
        Shows((140, 40), (60, 80), (140, 160), (220, 80));

        _c.Apply("Turn", T.Id, t => TemplateEdits.Rotate(t, [Path.Id], 90, new PointD(140, 100)));
        _d.Tool = DesignTool.DirectSelect;
        Shows((200, 100), (160, 20), (80, 100), (160, 180));
        Drag(160, 180, 150, 170); // the other side of a turned path
        Shows((200, 100), (150, 30), (80, 100), (150, 170));
    }

    [Fact]
    public void The_pen_without_symmetry_draws_as_before()
    {
        Click(100, 40);
        Click(60, 80);
        Click(100, 160);

        Assert.Equal(3, _d.PenAnchors!.Count);
        Assert.Empty(_d.PenReflections);
        _d.FinishPen();
        Assert.Null(Path.Mirror);
    }

    [Fact]
    public void Turning_symmetry_on_while_drawing_brings_every_point_to_the_side_begun()
    {
        Click(60, 40);
        Click(140, 80);
        _d.ToggleSymmetry();

        Near(new PointD(60, 80), _d.PenAnchors![1].At);
        Click(100, 120);
        Shows((60, 40), (60, 80), (100, 120), (140, 80), (140, 40));
    }
}
