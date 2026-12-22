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
    public void Direct_selection_shows_a_selected_live_shapes_points_and_finds_the_one_pressed()
    {
        var id = Draw(DesignTool.Rectangle, 10, 20, 30, 40);
        _d.Tool = DesignTool.DirectSelect;

        var (layer, anchors) = Assert.Single(_d.LiveShapes);
        Assert.Equal(id, layer);
        Assert.Equal(4, anchors.Count);
        Assert.Equal(id, _d.LiveShapeAt(new PointD(41, 59), Reach));
        Assert.Null(_d.LiveShapeAt(new PointD(25, 40), Reach));

        _d.Tool = DesignTool.Select;
        Assert.Empty(_d.LiveShapes);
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
