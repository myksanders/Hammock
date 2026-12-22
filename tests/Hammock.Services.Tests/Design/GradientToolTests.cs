using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>Gradients on the canvas (canvas batch, step 7): the Gradient tool, as Illustrator's.</summary>
public sealed class GradientToolTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly DesignSession _d;

    public GradientToolTests()
    {
        _c = new TemplateCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _d = new DesignSession(_c, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text"));
    }

    private Template T => _d.Template;

    // A 40 × 20 pt rectangle at (10, 50), filled with a gradient from (0, 10) to (40, 10) in its own space: on the card,
    // from (10, 60) to (50, 60), white to black.
    private LayerId Filled(Paint? fill = null)
    {
        _d.Tool = DesignTool.Rectangle;
        _d.Press(new PointD(10, 50), DragKeys.None, Reach);
        _d.DragTo(new PointD(50, 70), DragKeys.None, Reach);
        _d.Release();
        var id = _d.Selection.Single();
        _d.SetFill(fill ?? new LinearGradient(Pt(0, 10), Pt(40, 10),
            [new GradientStop(0, new CmykColour(0, 0, 0, 0)), new GradientStop(1, new CmykColour(0, 0, 0, 100))]));
        _d.Tool = DesignTool.Gradient;
        return id;
    }

    private Paint? Fill(LayerId id) => ((ShapeLayer)T.FindLayer(id)!).Fill;

    private void Drag(PointD from, PointD to, DragKeys keys = DragKeys.None)
    {
        _d.Press(from, keys, Reach);
        _d.DragTo(new PointD((from.X + to.X) / 2, (from.Y + to.Y) / 2), keys, Reach);
        _d.DragTo(to, keys, Reach);
        _d.Release();
    }

    private static LengthPoint Pt(double x, double y) => new(Length.From(x, LengthUnit.Point), Length.From(y, LengthUnit.Point));

    private static (double, double) Round(LengthPoint p) => (Math.Round(p.X.Points, 3), Math.Round(p.Y.Points, 3));

    [Fact]
    public void The_selected_shapes_gradient_shows_its_ends_colours_and_midpoints_on_the_card()
    {
        Filled();

        var handles = Assert.IsType<GradientHandles>(_d.Gradient);
        Assert.Equal((new PointD(10, 60), new PointD(50, 60)), (handles.Start, handles.End));
        Assert.Equal([new PointD(10, 60), new PointD(50, 60)], handles.StopPoints);
        Assert.Equal([new PointD(30, 60)], handles.MidpointPoints);

        _d.Tool = DesignTool.Select;
        Assert.Null(_d.Gradient); // only with the Gradient tool
    }

    [Fact]
    public void Dragging_an_end_moves_it_and_shift_keeps_the_line_to_45_degree_steps()
    {
        var id = Filled();

        Drag(new PointD(50, 60), new PointD(45, 80));
        Assert.Equal((35.0, 30.0), Round(((LinearGradient)Fill(id)!).End));
        Assert.Equal("EditGradient", _s.Document.UndoLabel);

        _d.Press(new PointD(45, 80), DragKeys.Shift, Reach);
        _d.DragTo(new PointD(60, 62), DragKeys.Shift, Reach);
        _d.Release();
        Assert.Equal((50.0, 10.0), Round(((LinearGradient)Fill(id)!).End)); // flat: 50, 12 straightened to 50, 10
    }

    [Fact]
    public void A_colour_slides_along_the_line_between_its_neighbours_and_a_midpoint_between_its_two_colours()
    {
        var id = Filled(new LinearGradient(Pt(0, 10), Pt(40, 10),
            [new GradientStop(0, new CmykColour(0, 0, 0, 0)), new GradientStop(0.5, new CmykColour(100, 0, 0, 0)), new GradientStop(1, new CmykColour(0, 0, 0, 100))]));

        Drag(new PointD(30, 60), new PointD(40, 63)); // the middle colour, a little off the line
        Assert.Equal(0.75, ((LinearGradient)Fill(id)!).Stops[1].Offset, 6);

        Drag(new PointD(40, 60), new PointD(70, 60)); // past the last colour: stops at it
        Assert.Equal(1, ((LinearGradient)Fill(id)!).Stops[1].Offset, 6);

        _s.Document.Undo();
        _s.Document.Undo();
        Drag(new PointD(20, 60), new PointD(15, 60)); // the first midpoint, halfway between 10 and 30, moved to a quarter
        Assert.Equal(0.25, ((LinearGradient)Fill(id)!).Stops[0].Midpoint, 6);

        Drag(new PointD(15, 60), new PointD(10, 60)); // no nearer a colour than Illustrator lets it
        Assert.Equal(GradientHandles.MidpointLimit, ((LinearGradient)Fill(id)!).Stops[0].Midpoint, 6);
    }

    [Fact]
    public void A_colour_dragged_well_off_the_line_is_taken_off_unless_only_two_are_left()
    {
        var id = Filled(new LinearGradient(Pt(0, 10), Pt(40, 10),
            [new GradientStop(0, new CmykColour(0, 0, 0, 0)), new GradientStop(0.5, new CmykColour(100, 0, 0, 0)), new GradientStop(1, new CmykColour(0, 0, 0, 100))]));

        Drag(new PointD(30, 60), new PointD(30, 90));
        Assert.Equal(2, ((LinearGradient)Fill(id)!).Stops.Count);

        Drag(new PointD(10, 60), new PointD(10, 90));
        Assert.Equal(2, ((LinearGradient)Fill(id)!).Stops.Count);
    }

    [Fact]
    public void Dragging_across_a_shape_draws_its_gradient_anew_and_a_click_only_selects_it()
    {
        var id = Filled(new SolidPaint(new CmykColour(0, 100, 0, 0)));
        _d.Select([]);

        _d.Press(new PointD(20, 55), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal([id], _d.Selection);
        Assert.IsType<SolidPaint>(Fill(id));

        Drag(new PointD(20, 55), new PointD(20, 65));
        var gradient = Assert.IsType<LinearGradient>(Fill(id));
        Assert.Equal(((10.0, 5.0), (10.0, 15.0)), (Round(gradient.Start), Round(gradient.End)));
        Assert.Equal(new CmykColour(0, 100, 0, 0), gradient.Stops[0].Colour); // from the shape's colour
    }

    [Fact]
    public void A_radial_gradient_shows_its_centre_and_radius_and_dragging_the_end_changes_the_radius()
    {
        var id = Filled(new RadialGradient(Pt(20, 10), Length.From(10, LengthUnit.Point),
            [new GradientStop(0, new CmykColour(0, 0, 0, 0)), new GradientStop(1, new CmykColour(0, 0, 0, 100))]));

        var handles = Assert.IsType<GradientHandles>(_d.Gradient);
        Assert.True(handles.Radial);
        Assert.Equal((new PointD(30, 60), new PointD(40, 60)), (handles.Start, handles.End));

        Drag(new PointD(40, 60), new PointD(45, 60));
        Assert.Equal(15, ((RadialGradient)Fill(id)!).Radius.Points, 6);

        Drag(new PointD(30, 60), new PointD(25, 62)); // the centre moves; the radius stays
        var moved = (RadialGradient)Fill(id)!;
        Assert.Equal(((15.0, 12.0), 15.0), (Round(moved.Centre), Math.Round(moved.Radius.Points, 3)));
    }
}
