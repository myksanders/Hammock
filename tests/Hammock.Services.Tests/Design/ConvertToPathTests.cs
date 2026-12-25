using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>Live shapes to paths (canvas batch, step 8).</summary>
public sealed class ConvertToPathTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly DesignSession _d;

    public ConvertToPathTests()
    {
        _c = new TemplateCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _d = new DesignSession(_c, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text"));
    }

    private Template T => _d.Template;

    private LayerId Draw(DesignTool tool, double x, double y, double w, double h)
    {
        _d.Tool = tool;
        _d.Press(new PointD(x, y), DragKeys.None, Reach);
        _d.DragTo(new PointD(x + w, y + h), DragKeys.None, Reach);
        _d.Release();
        return _d.Selection.Single();
    }

    private IReadOnlyList<PointD> CardAnchors(LayerId id)
    {
        var toCard = LayerGeometry.ToCard(T, id);
        return [.. PathEdits.Anchors(((PathLayer)T.FindLayer(id)!).Path).Single().Anchors.Select(a => toCard.Apply(a.At)).Select(p => new PointD(Math.Round(p.X, 3), Math.Round(p.Y, 3)))];
    }

    [Fact]
    public void A_rectangle_becomes_a_path_of_its_four_corners_keeping_its_id_place_and_paint()
    {
        var id = Draw(DesignTool.Rectangle, 10, 20, 30, 40);
        var before = (RectangleLayer)T.FindLayer(id)!;
        var bounds = LayerGeometry.CardBounds(T, id);

        _d.ConvertToPath();

        var path = Assert.IsType<PathLayer>(T.FindLayer(id));
        Assert.Equal((before.Name, before.Fill, before.Stroke), (path.Name, path.Fill, path.Stroke));
        Assert.Equal([new PointD(10, 20), new PointD(40, 20), new PointD(40, 60), new PointD(10, 60)], CardAnchors(id));
        Assert.Equal(bounds, LayerGeometry.CardBounds(T, id));
        Assert.Equal("ConvertToPath", _s.Document.UndoLabel);

        _s.Document.Undo();
        Assert.IsType<RectangleLayer>(T.FindLayer(id));
    }

    [Fact]
    public void Rounded_corners_and_ellipses_keep_their_curves_with_two_anchors_a_corner_and_four_round_an_ellipse()
    {
        var rect = Draw(DesignTool.Rectangle, 0, 0, 40, 20);
        _d.SetCornerRadius(Length.From(5, LengthUnit.Point));
        var ellipse = Draw(DesignTool.Ellipse, 50, 0, 40, 20);
        _d.Select([rect, ellipse]);

        _d.ConvertToPath();

        Assert.Equal(8, CardAnchors(rect).Count);
        Assert.Equal([new PointD(5, 0), new PointD(35, 0)], CardAnchors(rect).Take(2));
        Assert.Equal([new PointD(70, 0), new PointD(90, 10), new PointD(70, 20), new PointD(50, 10)], CardAnchors(ellipse));

        // The curves bulge as the shapes did: an ellipse's top handle reaches the standard quarter-circle length.
        var e = PathEdits.Anchors(((PathLayer)T.FindLayer(ellipse)!).Path).Single().Anchors[0];
        Assert.Equal(20 * 0.5522847498, e.Out.X - e.At.X, 3); // to the precision lengths are kept in
    }

    [Fact]
    public void Moving_a_live_shapes_point_makes_it_a_path_and_one_undo_brings_the_shape_back()
    {
        var id = Draw(DesignTool.Rectangle, 10, 20, 30, 40);
        var before = T.FindLayer(id);
        _d.Tool = DesignTool.DirectSelect;
        Assert.Equal(4, _d.EditablePaths.Single().Figures.Single().Anchors.Count);

        // Picking a point, even with a slight shake, leaves it a live shape.
        _d.Press(new PointD(40, 60), DragKeys.None, Reach);
        _d.DragTo(new PointD(40.5, 60), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal(new AnchorRef(id, 0, 2), _d.SelectedAnchor);
        Assert.Equal(before, T.FindLayer(id));

        _d.Press(new PointD(40, 60), DragKeys.None, Reach);
        _d.DragTo(new PointD(55, 75), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal([new PointD(10, 20), new PointD(40, 20), new PointD(55, 75), new PointD(10, 60)], CardAnchors(id));

        _s.Document.Undo();
        Assert.Equal(before, T.FindLayer(id));
    }

    [Fact]
    public void The_pen_adds_and_removes_points_straight_on_a_live_shape()
    {
        var id = Draw(DesignTool.Rectangle, 10, 20, 30, 40);
        _d.Tool = DesignTool.Pen;

        _d.Press(new PointD(25, 20), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal([new PointD(10, 20), new PointD(25, 20), new PointD(40, 20), new PointD(40, 60), new PointD(10, 60)], CardAnchors(id));

        _s.Document.Undo();
        Assert.IsType<RectangleLayer>(T.FindLayer(id));

        _d.Press(new PointD(40, 60), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal([new PointD(10, 20), new PointD(40, 20), new PointD(10, 60)], CardAnchors(id));
        Assert.Null(_d.PenAnchors);
    }

    [Fact]
    public void Moving_all_of_a_live_shapes_points_moves_the_shape_and_keeps_it_live()
    {
        var id = Draw(DesignTool.Ellipse, 10, 20, 30, 40);
        _d.Tool = DesignTool.DirectSelect;
        _d.Press(new PointD(0, 0), DragKeys.None, Reach);
        _d.DragTo(new PointD(100, 100), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal(4, _d.SelectedAnchors.Count);

        _d.Nudge(5, 0);

        Assert.IsType<EllipseLayer>(T.FindLayer(id));
        Assert.Equal(15, LayerGeometry.CardBounds(T, id).X, 3);
    }

    [Fact]
    public void A_locked_shape_shows_no_points()
    {
        var id = Draw(DesignTool.Rectangle, 10, 20, 30, 40);
        _c.Apply(EditLabels.EditLayer, _d.TemplateId, t => t.UpdateLayer(id, l => l with { Locked = true }));
        _d.Tool = DesignTool.DirectSelect;

        Assert.Empty(_d.EditablePaths);
    }

    [Fact]
    public void Only_rectangles_and_ellipses_convert_and_those_inside_a_selected_group_do_too()
    {
        var a = Draw(DesignTool.Rectangle, 0, 0, 10, 10);
        var b = Draw(DesignTool.Ellipse, 20, 0, 10, 10);
        _d.Select([a, b]);
        _d.Group();
        var group = _d.Selection.Single();
        Assert.True(_d.CanConvertToPath);

        _d.ConvertToPath();

        Assert.IsType<PathLayer>(T.FindLayer(a));
        Assert.IsType<PathLayer>(T.FindLayer(b));
        Assert.IsType<GroupLayer>(T.FindLayer(group));
        Assert.False(_d.CanConvertToPath);
    }
}
