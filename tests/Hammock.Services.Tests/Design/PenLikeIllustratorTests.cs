using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>What the pen and its companions do as Illustrator's do (0.18, ADR 0052).</summary>
public sealed class PenLikeIllustratorTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly DesignSession _d;

    public PenLikeIllustratorTests()
    {
        _c = new TemplateCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _d = new DesignSession(_c, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text")) { Tool = DesignTool.Pen };
    }

    private Template T => _d.Template;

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
        Assert.Equal(expected.X, actual.X, 3);
        Assert.Equal(expected.Y, actual.Y, 3);
    }

    private static Anchor C(double x, double y) => Anchor.Corner(new PointD(x, y));

    private PathLayer Shape(bool closed, params Anchor[] anchors)
    {
        var layer = PathEdits.NewPath("Shape", anchors, closed, NewShapes.Fill, NewShapes.Stroke);
        _c.AddLayer(_d.TemplateId, layer);
        _d.Select([layer.Id]);
        return layer;
    }

    private PathLayer Square() => Shape(true, C(10, 10), C(50, 10), C(50, 50), C(10, 50));

    private IReadOnlyList<AnchorFigure> Figures(LayerId layer)
    {
        var toCard = LayerGeometry.ToCard(T, layer);
        return [.. PathEdits.Anchors(((PathLayer)T.FindLayer(layer)!).Path).Select(f => f with { Anchors = [.. f.Anchors.Select(a => a.Map(toCard.Apply))] })];
    }

    private IEnumerable<PointD> Points(LayerId layer) => Figures(layer).Single().Anchors.Select(a => a.At);

    // --- Drawing ---

    [Fact]
    public void The_line_to_the_pointer_shows_the_curve_the_next_click_would_make()
    {
        Drag(10, 10, 30, 10);
        _d.Hover(new PointD(60, 40), DragKeys.None, Reach);

        var (from, to) = _d.PenPreview!.Value;
        Near(new PointD(30, 10), from.Out);
        Near(new PointD(60, 40), to.At);

        // Near the first point, it shows the piece that closes the path, with that point's own handle.
        Click(60, 40);
        _d.Hover(new PointD(11, 10), DragKeys.None, Reach);
        Near(new PointD(10, 10), _d.PenPreview!.Value.To.At);
        Near(new PointD(-10, 10), _d.PenPreview!.Value.To.In);

        // With Ctrl a click adds nothing, so nothing shows.
        _d.Hover(new PointD(90, 90), DragKeys.Ctrl, Reach);
        Assert.Null(_d.PenPreview);
    }

    [Fact]
    public void Undo_while_drawing_takes_back_one_point_at_a_time_and_redo_puts_it_back()
    {
        var undo = _s.Document.UndoCount;
        Click(10, 10);
        Drag(50, 10, 70, 10);
        Click(90, 50);

        Assert.True(_d.UndoPen());
        Assert.Equal(2, _d.PenAnchors!.Count);
        Near(new PointD(70, 10), _d.PenAnchors[1].Out);
        Assert.True(_d.CanRedoPen);
        Assert.True(_d.RedoPen());
        Assert.Equal(3, _d.PenAnchors.Count);

        _d.UndoPen();
        Click(90, 90); // a new point: what was taken back is gone
        Assert.False(_d.CanRedoPen);
        Assert.Equal(new PointD(90, 90), _d.PenAnchors[2].At);

        _d.UndoPen();
        _d.UndoPen();
        _d.UndoPen(); // the first point: no path is left
        Assert.Null(_d.PenAnchors);
        Assert.False(_d.UndoPen()); // now undo is the project's
        Assert.Equal(undo, _s.Document.UndoCount);
    }

    [Fact]
    public void Undo_while_carrying_a_path_on_ends_with_the_path_as_it_was()
    {
        var line = Shape(false, C(10, 10), C(50, 10));
        Click(50, 10);
        Click(50, 50);

        _d.UndoPen();
        Assert.Equal(2, _d.PenAnchors!.Count);
        _d.UndoPen();

        Assert.Null(_d.PenAnchors);
        Assert.Equal([line.Id], _d.Selection);
        Assert.Equal([new PointD(10, 10), new PointD(50, 10)], Points(line.Id));
    }

    [Fact]
    public void Delete_while_drawing_takes_back_the_last_point_and_leaves_layers_alone()
    {
        Click(10, 10);
        Click(50, 10);
        Click(50, 50);

        _d.DeleteSelection();
        Assert.Equal([new PointD(10, 10), new PointD(50, 10)], _d.PenAnchors!.Select(a => a.At));
        _d.UndoPen();
        Assert.Equal(3, _d.PenAnchors!.Count);

        _d.DeleteSelection();
        _d.DeleteSelection();
        _d.DeleteSelection();
        Assert.Null(_d.PenAnchors);
        Assert.Empty(T.Layers);
    }

    [Fact]
    public void Ctrl_while_drawing_moves_points_handles_and_lines_already_drawn_and_drawing_goes_on()
    {
        Click(10, 10);
        Drag(50, 10, 70, 10);

        Assert.Equal(PenAction.Adjust, _d.PenActionAt(new PointD(10, 10), DragKeys.Ctrl, Reach));
        Drag(10, 10, 10, 30, DragKeys.Ctrl);
        Near(new PointD(10, 30), _d.PenAnchors![0].At);

        Drag(70, 10, 50, 30, DragKeys.Ctrl); // the last point's handle ahead turns the one behind too
        Near(new PointD(50, 30), _d.PenAnchors[1].Out);
        Near(new PointD(50, -10), _d.PenAnchors[1].In);

        var on = PathEdits.PointOn(_d.PenAnchors[0], _d.PenAnchors[1], 0.5);
        Drag(on.X, on.Y, on.X, on.Y + 8, DragKeys.Ctrl);
        Assert.Equal(on.Y + 8, PathEdits.PointOn(_d.PenAnchors[0], _d.PenAnchors[1], 0.5).Y, 1);

        Click(90, 90);
        Assert.Equal(3, _d.PenAnchors.Count);
        for (var i = 0; i < 4; i++)
        {
            _d.UndoPen();
        }

        Near(new PointD(10, 10), _d.PenAnchors[0].At); // each was a step of its own
    }

    [Fact]
    public void A_shaky_click_makes_a_corner_not_tiny_handles()
    {
        Click(10, 10);
        _d.Press(new PointD(50, 10), DragKeys.None, Reach);
        _d.DragTo(new PointD(50.6, 10.2), DragKeys.None, Reach);
        _d.Release();

        Assert.False(_d.PenAnchors![1].HasHandles);
    }

    [Fact]
    public void Closing_with_alt_shapes_only_the_closing_piece()
    {
        Drag(10, 10, 30, 10);
        Click(60, 60);
        Drag(10, 10, 10, 30, DragKeys.Alt);

        var first = Figures(_d.Selection.Single()).Single().Anchors[0];
        Near(new PointD(30, 10), first.Out);
        Near(new PointD(10, -10), first.In);
    }

    // --- Editing with the pen ---

    [Fact]
    public void The_pen_works_on_every_selected_path()
    {
        var first = Square();
        var second = Shape(true, C(100, 10), C(140, 10), C(140, 50));
        _d.Select([first.Id, second.Id]);

        Click(30, 10);
        Click(120, 10);
        Assert.Equal(5, Points(first.Id).Count());
        Assert.Equal(4, Points(second.Id).Count());

        Click(140, 10);
        Assert.Equal(3, Points(second.Id).Count());
        Assert.Equal([first.Id, second.Id], _d.Selection);

        // Shift starts a new path there instead.
        Assert.Equal(PenAction.Start, _d.PenActionAt(new PointD(30, 10), DragKeys.Shift, Reach));
    }

    [Fact]
    public void Alt_with_the_pen_bends_a_line_and_turns_a_handle_alone()
    {
        var square = Square();

        Assert.Equal(PenAction.Bend, _d.PenActionAt(new PointD(30, 10), DragKeys.Alt, Reach));
        Drag(30, 10, 30, 0, DragKeys.Alt);
        var figure = Figures(square.Id).Single();
        Assert.Equal(4, figure.Anchors.Count);
        Assert.Equal(0, PathEdits.PointOn(figure.Anchors[0], figure.Anchors[1], 0.5).Y, 1);

        Drag(10, 50, 0, 50, DragKeys.Alt); // handles out of a corner
        var smooth = Figures(square.Id).Single().Anchors[3];
        Near(new PointD(20, 50), smooth.In);
        Drag(0, 50, 10, 30, DragKeys.Alt);
        var turned = Figures(square.Id).Single().Anchors[3];
        Near(new PointD(10, 30), turned.Out);
        Near(new PointD(20, 50), turned.In);
    }

    // --- Points and lines ---

    [Fact]
    public void Delete_removes_a_point_with_its_lines_and_opens_the_path()
    {
        var square = Square();
        _d.Tool = DesignTool.DirectSelect;
        Click(50, 10);

        _d.DeleteSelection();

        var figure = Figures(square.Id).Single();
        Assert.False(figure.Closed);
        Assert.Equal([new PointD(50, 50), new PointD(10, 50), new PointD(10, 10)], figure.Anchors.Select(a => a.At));
        Assert.Equal(EditLabels.DeleteAnchor, _s.Document.UndoLabel);

        _d.DeleteSelection(); // again: the path left selected goes
        Assert.Empty(T.Layers);
    }

    [Fact]
    public void A_click_on_a_line_picks_it_and_delete_deletes_it_alone()
    {
        var square = Square();
        _d.Tool = DesignTool.DirectSelect;

        Click(50, 30);
        Assert.Equal([new SegmentRef(square.Id, 0, 1)], _d.SelectedLines);
        Assert.Empty(_d.SelectedAnchors);

        _d.Nudge(5, 0);
        Assert.Equal([new PointD(10, 10), new PointD(55, 10), new PointD(55, 50), new PointD(10, 50)], Points(square.Id));

        _d.DeleteSelection();
        var figure = Figures(square.Id).Single();
        Assert.False(figure.Closed);
        Assert.Equal([new PointD(55, 50), new PointD(10, 50), new PointD(10, 10), new PointD(55, 10)], figure.Anchors.Select(a => a.At));
        Assert.Equal(EditLabels.DeleteLine, _s.Document.UndoLabel);
    }

    [Fact]
    public void Shift_picks_several_lines_and_lets_one_go()
    {
        var square = Square();
        _d.Tool = DesignTool.DirectSelect;

        Click(50, 30);
        Click(10, 30, DragKeys.Shift);
        Assert.Equal(2, _d.SelectedLines.Count);
        Click(50, 30, DragKeys.Shift);
        Assert.Equal([new SegmentRef(square.Id, 0, 3)], _d.SelectedLines);
        Click(10, 10);
        Assert.Empty(_d.SelectedLines);
    }

    [Fact]
    public void Deleting_the_middle_of_an_open_path_leaves_two_layers_both_selected()
    {
        var line = Shape(false, C(10, 10), C(30, 10), C(50, 10), C(70, 10));
        _d.Tool = DesignTool.DirectSelect;
        Click(40, 10);

        _d.DeleteSelection();

        Assert.Equal(2, T.Layers.Count);
        Assert.Equal(T.Layers.Select(l => l.Id), _d.Selection);
        Assert.Equal([new PointD(10, 10), new PointD(30, 10)], Points(line.Id));
        Assert.Equal([new PointD(50, 10), new PointD(70, 10)], Points(T.Layers[1].Id));
        _s.Document.Undo();
        Assert.Single(T.Layers);
    }

    // --- The tools under the pen ---

    [Fact]
    public void The_add_and_delete_tools_work_on_any_path_and_alt_swaps_them()
    {
        var square = Square();
        _d.Select([]);
        _d.Tool = DesignTool.AddAnchor;

        Click(30, 10);
        Assert.Equal(5, Points(square.Id).Count());
        Assert.Equal([square.Id], _d.Selection);
        Click(30, 10, DragKeys.Alt);
        Assert.Equal(4, Points(square.Id).Count());

        _d.Tool = DesignTool.DeleteAnchor;
        Assert.Equal(PenAction.None, _d.PenActionAt(new PointD(30, 10), DragKeys.None, Reach));
        Click(50, 50);
        var figure = Figures(square.Id).Single();
        Assert.True(figure.Closed); // unlike the Delete key, it joins the neighbours
        Assert.Equal(3, figure.Anchors.Count);
        Assert.Null(_d.PenAnchors);
    }

    [Fact]
    public void The_anchor_point_tool_converts_points_bends_lines_and_turns_handles_alone()
    {
        var square = Square();
        _d.Tool = DesignTool.AnchorPoint;

        Drag(50, 10, 60, 10);
        Near(new PointD(40, 10), Figures(square.Id).Single().Anchors[1].In);
        Drag(60, 10, 50, 20);
        var turned = Figures(square.Id).Single().Anchors[1];
        Near(new PointD(50, 20), turned.Out);
        Near(new PointD(40, 10), turned.In);
        Click(50, 10);
        Assert.False(Figures(square.Id).Single().Anchors[1].HasHandles);

        Drag(30, 50, 30, 60);
        var bent = Figures(square.Id).Single().Anchors;
        Assert.Equal(60, PathEdits.PointOn(bent[2], bent[3], 0.5).Y, 1);
    }

    [Fact]
    public void The_scissors_open_a_closed_path_and_part_an_open_one_into_two_layers()
    {
        var square = Square();
        _d.Tool = DesignTool.Scissors;

        Click(50, 10); // at a point
        var opened = Figures(square.Id).Single();
        Assert.False(opened.Closed);
        Assert.Equal([new PointD(50, 10), new PointD(50, 50), new PointD(10, 50), new PointD(10, 10), new PointD(50, 10)], opened.Anchors.Select(a => a.At));
        Assert.Equal(PenAction.None, _d.PenActionAt(new PointD(50, 10), DragKeys.None, Reach)); // an end can't be cut

        Click(30, 50); // on a line
        Assert.Equal(2, T.Layers.Count);
        Assert.Equal([new PointD(50, 10), new PointD(50, 50), new PointD(30, 50)], Points(square.Id));
        Assert.Equal([new PointD(30, 50), new PointD(10, 50), new PointD(10, 10), new PointD(50, 10)], Points(T.Layers[1].Id));
        Assert.Equal(EditLabels.CutPath, _s.Document.UndoLabel);
        Assert.Equal(T.Layers.Select(l => l.Id), _d.Selection);
    }

    [Fact]
    public void Cutting_a_curve_keeps_its_shape()
    {
        var curve = Shape(false, new Anchor(new(10, 50), new(10, 50), new(30, 10)), new Anchor(new(90, 50), new(70, 10), new(90, 50)));
        var before = Figures(curve.Id).Single().Anchors;
        var at = PathEdits.PointOn(before[0], before[1], 0.25);
        _d.Tool = DesignTool.Scissors;

        Click(at.X, at.Y);

        var (left, right) = (Figures(curve.Id).Single().Anchors, Figures(T.Layers[1].Id).Single().Anchors);
        Near(at, left[1].At);
        Near(at, right[0].At);
        Near(PathEdits.PointOn(before[0], before[1], 0.125), PathEdits.PointOn(left[0], left[1], 0.5));
        Near(PathEdits.PointOn(before[0], before[1], 0.625), PathEdits.PointOn(right[0], right[1], 0.5));
    }

    [Fact]
    public void Ctrl_with_a_tool_under_the_pen_is_direct_selection_for_a_press()
    {
        var square = Square();
        _d.Tool = DesignTool.Scissors;

        Drag(50, 50, 60, 60, DragKeys.Ctrl);

        Assert.Equal(DesignTool.Scissors, _d.Tool);
        Assert.Contains(new PointD(60, 60), Points(square.Id));
        Assert.Single(T.Layers);
    }

    // --- Points in Properties ---

    [Fact]
    public void Points_go_smooth_and_back_to_corners()
    {
        var square = Square();
        _d.Tool = DesignTool.DirectSelect;
        Click(50, 10);

        _d.MakeSmooth();
        var smooth = Figures(square.Id).Single().Anchors[1];
        Assert.True(smooth.IsSmooth);
        Assert.Equal(40 / 3.0, Math.Sqrt(Math.Pow(smooth.Out.X - 50, 2) + Math.Pow(smooth.Out.Y - 10, 2)), 2);
        Assert.True(smooth.Out.X > 50 && smooth.Out.Y > 10); // along the line between its neighbours

        _d.MakeCorners();
        Assert.False(Figures(square.Id).Single().Anchors[1].HasHandles);
        Assert.Equal([new AnchorRef(square.Id, 0, 1)], _d.SelectedAnchors);
    }

    [Fact]
    public void Picked_points_are_placed_by_number_removed_and_cut_at()
    {
        var square = Square();
        _d.Tool = DesignTool.DirectSelect;
        Click(50, 10);
        Click(50, 50, DragKeys.Shift);

        _d.PlacePoints(x: 65, y: null);
        Assert.Equal([new PointD(10, 10), new PointD(65, 10), new PointD(65, 50), new PointD(10, 50)], Points(square.Id));
        Assert.Equal([new PointD(65, 10), new PointD(65, 50)], _d.PickedPlaces);

        Assert.True(_d.CanCutPoints);
        _d.CutAtPoints(); // at two points of a closed path: two pieces
        Assert.Equal(2, T.Layers.Count);
        Assert.Equal([new PointD(65, 10), new PointD(65, 50)], Points(square.Id));
        _s.Document.Undo();

        _d.Select([square.Id]);
        Click(65, 10);
        _d.RemovePoints();
        Assert.True(Figures(square.Id).Single().Closed);
        Assert.Equal(3, Points(square.Id).Count());
    }

    [Fact]
    public void The_point_or_handle_under_the_pointer_is_told_for_the_canvas_to_light_up()
    {
        Shape(true, new Anchor(new(10, 10), new(0, 10), new(20, 10)), C(50, 50), C(10, 50));
        _d.Tool = DesignTool.DirectSelect;
        Assert.Equal((new PointD(50, 50), false), _d.PartUnder(new PointD(51, 50), DragKeys.None, Reach));
        Click(10, 10);
        Assert.Equal((new PointD(20, 10), true), _d.PartUnder(new PointD(20, 11), DragKeys.None, Reach));
        Assert.Null(_d.PartUnder(new PointD(150, 150), DragKeys.None, Reach));

        _d.Tool = DesignTool.Pen;
        Assert.Equal((new PointD(50, 50), false), _d.PartUnder(new PointD(51, 50), DragKeys.None, Reach));
        Click(100, 100);
        Click(120, 100);
        Assert.Equal((new PointD(100, 100), false), _d.PartUnder(new PointD(101, 100), DragKeys.None, Reach));
    }
}
