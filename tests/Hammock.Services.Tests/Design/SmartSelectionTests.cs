using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>Smart selection (decision T, canvas batch step 6).</summary>
public sealed class SmartSelectionTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly DesignSession _d;

    public SmartSelectionTests()
    {
        _c = new TemplateCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _d = new DesignSession(_c, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text"));
    }

    private Template T => _d.Template;

    private LayerId Rectangle(double x, double y, double w, double h)
    {
        _d.Tool = DesignTool.Rectangle;
        _d.Press(new PointD(x, y), DragKeys.None, Reach);
        _d.DragTo(new PointD(x + w, y + h), DragKeys.None, Reach);
        _d.Release();
        return _d.Selection.Single();
    }

    private double Left(LayerId id) => Math.Round(LayerGeometry.CardBounds(T, id).X, 3);

    private (LayerId A, LayerId B, LayerId C) Row()
    {
        var a = Rectangle(10, 50, 20, 20);
        var b = Rectangle(40, 55, 10, 10);
        var c = Rectangle(60, 50, 20, 20);
        _d.Tool = DesignTool.Select;
        _d.Select([c, a, b]);
        return (a, b, c);
    }

    [Fact]
    public void Evenly_spaced_layers_are_a_spread_in_order_and_uneven_ones_are_not()
    {
        var (a, b, c) = Row();

        var spread = Assert.IsType<Spread>(_d.Spread);
        Assert.Equal((SpreadAxis.Across, 10.0), (spread.Axis, Math.Round(spread.Gap, 3)));
        Assert.Equal([a, b, c], spread.Layers);
        Assert.Equal([new PointD(35, 60), new PointD(55, 60)], spread.GapHandles);

        _d.Select([a]);
        Assert.Null(_d.Spread);
        var d = Rectangle(10, 100, 20, 20);
        _d.Tool = DesignTool.Select;
        _d.Select([a, b, c, d]);
        Assert.Null(_d.Spread);
    }

    [Fact]
    public void A_column_runs_down()
    {
        var a = Rectangle(10, 10, 20, 20);
        var b = Rectangle(12, 40, 20, 20);
        _d.Tool = DesignTool.Select;
        _d.Select([a, b]);

        Assert.Equal(SpreadAxis.Down, _d.Spread!.Axis);
    }

    [Fact]
    public void Dragging_a_gap_handle_changes_every_gap_at_once_as_one_undo_step()
    {
        var (a, b, c) = Row();

        _d.Press(new PointD(35, 60), DragKeys.None, Reach);
        _d.DragTo(new PointD(40, 60), DragKeys.None, Reach);
        _d.Release();

        var gap = Length.Millimetre(Math.Round((decimal)Length.From(15, LengthUnit.Point).Millimetres, 1)).Points;
        Assert.Equal([10, Math.Round(30 + gap, 3), Math.Round(40 + (2 * gap), 3)], [Left(a), Left(b), Left(c)]);
        Assert.Equal(EditLabels.Respace, _s.Document.UndoLabel);
        _s.Document.Undo();
        Assert.Equal([10.0, 40, 60], [Left(a), Left(b), Left(c)]);
    }

    [Fact]
    public void The_spacing_box_sets_every_gap()
    {
        var (a, b, c) = Row();

        _d.SetSpacing(0);

        Assert.Equal([10.0, 30, 40], [Left(a), Left(b), Left(c)]);
    }

    [Fact]
    public void Dragging_a_layers_dot_past_its_neighbour_swaps_them_keeping_the_spacing()
    {
        var (a, b, c) = Row();

        _d.Press(new PointD(45, 60), DragKeys.None, Reach); // b's dot
        _d.DragTo(new PointD(75, 60), DragKeys.None, Reach); // past c's middle
        _d.Release();

        Assert.Equal([10.0, 40, 70], [Left(a), Left(c), Left(b)]);
        Assert.Equal(EditLabels.Reorder, _s.Document.UndoLabel);
        Assert.Equal([a, c, b], _d.Spread!.Layers);
    }
}
