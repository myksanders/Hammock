using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

public sealed class DesignSessionTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly DesignSession _d;
    private readonly RectangleLayer _a = RectangleLayer.Create("A", Length.Point(10), Length.Point(10), Length.Point(20), Length.Point(20));
    private readonly RectangleLayer _b = RectangleLayer.Create("B", Length.Point(100), Length.Point(100), Length.Point(20), Length.Point(20));

    public DesignSessionTests()
    {
        _c = new TemplateCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _c.AddLayer(id, _a);
        _c.AddLayer(id, _b);
        _d = new DesignSession(_c, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group"));
    }

    private Template T => _d.Template;

    private RectD Box(LayerId id) => LayerGeometry.CardBounds(T, id);

    private void DragFrom(PointD from, PointD to, DragKeys keys = DragKeys.None)
    {
        _d.Press(from, keys, Reach);
        _d.DragTo(new PointD((from.X + to.X) / 2, (from.Y + to.Y) / 2), keys, Reach);
        _d.DragTo(to, keys, Reach);
        _d.Release();
    }

    [Fact]
    public void Clicking_selects_a_layer_and_shift_clicking_adds_or_removes_one()
    {
        _d.Press(new PointD(15, 15), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal([_a.Id], _d.Selection);

        _d.Press(new PointD(105, 105), DragKeys.Shift, Reach);
        Assert.Equal([_a.Id, _b.Id], _d.Selection);
        _d.Press(new PointD(15, 15), DragKeys.Shift, Reach);
        Assert.Equal([_b.Id], _d.Selection);

        _d.Press(new PointD(300, 5), DragKeys.None, Reach);
        _d.Release();
        Assert.Empty(_d.Selection);
    }

    [Fact]
    public void Dragging_a_layer_moves_it_as_one_undo_step()
    {
        var undo = _s.Document.UndoCount;

        DragFrom(new PointD(15, 15), new PointD(45.3, 25.7));

        Assert.Equal(new RectD(40.3, 20.7, 20, 20), Round(Box(_a.Id)));
        Assert.Equal(undo + 1, _s.Document.UndoCount);
        Assert.Equal(EditLabels.MoveLayers, _s.Document.UndoLabel);
    }

    [Fact]
    public void A_moving_layer_snaps_to_nearby_lines_and_shift_keeps_it_straight()
    {
        // A's left edge lands 1 point from the trim edge: it snaps onto it.
        DragFrom(new PointD(15, 15), new PointD(6, 30));
        Assert.Equal(0, Box(_a.Id).X, 3);
        Assert.Null(_d.Guides);

        DragFrom(new PointD(105, 105), new PointD(140, 112), DragKeys.Shift);
        Assert.Equal(100, Box(_b.Id).Y, 3);
    }

    [Fact]
    public void A_marquee_selects_the_layers_it_touches()
    {
        _d.Press(new PointD(5, 5), DragKeys.None, Reach);
        _d.DragTo(new PointD(150, 150), DragKeys.None, Reach);

        Assert.Equal(new RectD(5, 5, 145, 145), _d.Marquee);
        Assert.Equal([_a.Id, _b.Id], _d.Selection);
        _d.Release();
        Assert.Null(_d.Marquee);
    }

    [Fact]
    public void A_locked_layer_cannot_be_picked_on_the_canvas()
    {
        _c.SetLocked(_d.TemplateId, _a.Id, true);

        _d.Press(new PointD(15, 15), DragKeys.None, Reach);

        Assert.Empty(_d.Selection);
    }

    [Fact]
    public void Drawing_a_rectangle_adds_a_white_cmyk_shape_selects_it_and_returns_to_the_selection_tool()
    {
        _d.Tool = DesignTool.Rectangle;

        DragFrom(new PointD(50, 50), new PointD(80, 60));

        var layer = Assert.IsType<RectangleLayer>(T.Layers[^1]);
        Assert.Equal(("Rectangle", 30.0, 10.0), (layer.Name, Math.Round(layer.Width.Points, 3), Math.Round(layer.Height.Points, 3)));
        Assert.Equal(new SolidPaint(new CmykColour(0, 0, 0, 0)), layer.Fill);
        Assert.Equal([layer.Id], _d.Selection);
        Assert.Equal(DesignTool.Select, _d.Tool);
        Assert.Equal(EditLabels.AddLayer, _s.Document.UndoLabel);
    }

    [Fact]
    public void Shift_draws_a_circle_alt_draws_from_the_centre_and_a_click_makes_a_standard_size()
    {
        _d.Tool = DesignTool.Ellipse;
        DragFrom(new PointD(50, 50), new PointD(80, 60), DragKeys.Shift | DragKeys.Alt);
        Assert.Equal(new RectD(20, 20, 60, 60), Round(Box(T.Layers[^1].Id)));

        _d.Tool = DesignTool.ArtFrame;
        _d.Press(new PointD(10, 200), DragKeys.None, Reach);
        _d.Release();
        var frame = Assert.IsType<ArtFrameLayer>(T.Layers[^1]);
        Assert.Equal(Length.Millimetre(20).Points, frame.Width.Points, 3);
    }

    [Fact]
    public void A_corner_grip_resizes_and_shift_keeps_the_proportions()
    {
        _d.Select([_a.Id]);
        Assert.Equal(Grip.BottomRight, _d.GripAt(new PointD(30, 30), Reach));

        DragFrom(new PointD(30, 30), new PointD(50, 35));
        Assert.Equal(new RectD(10, 10, 40, 25), Round(Box(_a.Id)));

        DragFrom(new PointD(50, 35), new PointD(90, 40), DragKeys.Shift);
        Assert.Equal(new RectD(10, 10, 80, 50), Round(Box(_a.Id)));
    }

    [Fact]
    public void Just_outside_a_corner_turns_the_selection_and_shift_snaps_to_15_degrees()
    {
        _d.Select([_a.Id]);
        Assert.Equal(Grip.Rotate, _d.GripAt(new PointD(33, 33), Reach));

        // From the bottom-right corner to straight below the centre (20, 20): a turn of 45°; 44° with shift → 45°.
        DragFrom(new PointD(33, 33), new PointD(20.4, 38.4), DragKeys.Shift);

        Assert.Equal(45, T.FindLayer(_a.Id)!.Transform.Rotation, 6);
        Assert.Equal(20, Box(_a.Id).Centre.X, 3);
    }

    [Fact]
    public void Cancelling_a_drag_puts_everything_back()
    {
        var before = T;
        _d.Press(new PointD(15, 15), DragKeys.None, Reach);
        _d.DragTo(new PointD(60, 60), DragKeys.None, Reach);

        _d.Cancel();

        Assert.Equal(before, T);
        Assert.False(_d.IsDragging);
    }

    [Fact]
    public void Nudging_deleting_grouping_and_ungrouping_act_on_the_selection()
    {
        _d.Select([_a.Id, _b.Id]);
        _d.Nudge(1, 0);
        Assert.Equal(11, Box(_a.Id).X, 3);

        _d.Group();
        var group = Assert.Single(_d.Selection);
        Assert.IsType<GroupLayer>(T.FindLayer(group));

        _d.Ungroup();
        Assert.Equal([_a.Id, _b.Id], _d.Selection);

        _d.Select([_b.Id]);
        _d.DeleteSelection();
        Assert.Null(T.FindLayer(_b.Id));
        Assert.Empty(_d.Selection);
    }

    [Fact]
    public void The_selection_frame_follows_a_turned_layer_and_surrounds_several()
    {
        _c.UpdateLayer(_d.TemplateId, _a.Id, l => l with { Transform = l.Transform with { Rotation = 90 } });
        _d.Select([_a.Id]);
        Assert.True(_d.Frame!.CanResize);
        Assert.Equal((10.0, 30.0), (Math.Round(_d.Frame.Corners[1].X, 3), Math.Round(_d.Frame.Corners[1].Y, 3))); // the top-right corner turned down

        _d.Select([_a.Id, _b.Id]);
        Assert.False(_d.Frame!.CanResize);
        Assert.Equal(new PointD(120, 120), _d.Frame.Corners[2]);
    }

    private static RectD Round(RectD r) => new(Math.Round(r.X, 2), Math.Round(r.Y, 2), Math.Round(r.Width, 2), Math.Round(r.Height, 2));
}
