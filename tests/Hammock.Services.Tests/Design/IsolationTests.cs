using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>Isolation mode: working inside a group or on one shape, as Illustrator's double-click (canvas batch, step 2).</summary>
public sealed class IsolationTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly DesignSession _d;
    private readonly RectangleLayer _a = RectangleLayer.Create("A", Length.Point(10), Length.Point(10), Length.Point(20), Length.Point(20));
    private readonly RectangleLayer _b = RectangleLayer.Create("B", Length.Point(100), Length.Point(100), Length.Point(20), Length.Point(20));
    private readonly RectangleLayer _c = RectangleLayer.Create("C", Length.Point(10), Length.Point(150), Length.Point(20), Length.Point(20));
    private readonly LayerId _group;
    private readonly TemplateCommands _commands;

    public IsolationTests()
    {
        var commands = _commands = new TemplateCommands(_s.Document);
        var id = commands.NewTemplate(_s.Set, "Frame");
        commands.AddLayer(id, _a);
        commands.AddLayer(id, _b);
        commands.AddLayer(id, _c);
        _d = new DesignSession(commands, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text"));
        _d.Select([_a.Id, _b.Id]);
        _d.Group();
        _group = _d.Selection[0];
    }

    private Template T => _d.Template;

    private void Click(double x, double y, DragKeys keys = DragKeys.None)
    {
        _d.Press(new PointD(x, y), keys, Reach);
        _d.Release();
    }

    [Fact]
    public void Inside_a_group_clicks_pick_its_layers_and_nothing_outside_it()
    {
        Click(15, 15);
        Assert.Equal([_group], _d.Selection); // outside isolation, a click picks the whole group

        Assert.True(_d.Isolate(_group));
        Assert.Equal(_group, _d.Isolated);
        Assert.Empty(_d.Selection);
        Assert.Equal(["Group"], _d.IsolationPath.Select(l => l.Name));

        Click(15, 15);
        Assert.Equal([_a.Id], _d.Selection);
        Click(15, 155);
        Assert.Empty(_d.Selection); // C is outside the group
        _d.SelectAll();
        Assert.Equal([_a.Id, _b.Id], _d.Selection);

        _d.Press(new PointD(0, 0), DragKeys.None, Reach);
        _d.DragTo(new PointD(200, 200), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal([_a.Id, _b.Id], _d.Selection); // the marquee, too
    }

    [Fact]
    public void A_layer_drawn_inside_a_moved_group_goes_into_it_where_it_was_drawn()
    {
        _d.Select([_group]);
        _d.Nudge(30, 0); // the group itself moves, so its layers sit 30 pt right of where they're stored
        _d.Isolate(_group);

        _d.Tool = DesignTool.Rectangle;
        _d.Press(new PointD(50, 50), DragKeys.None, Reach);
        _d.DragTo(new PointD(70, 60), DragKeys.None, Reach);
        _d.Release();

        var drawn = _d.Selection.Single();
        Assert.Equal(_group, T.ParentOf(drawn)?.Id);
        Assert.Equal(new RectD(50, 50, 20, 10), Round(LayerGeometry.CardBounds(T, drawn)));
        Assert.Equal(_group, _d.Isolated);
    }

    [Fact]
    public void Esc_steps_out_a_level_and_leaving_selects_the_outermost_group()
    {
        _d.Isolate(_group);
        Click(15, 15);
        Assert.True(_d.Isolate(_a.Id)); // a shape on its own, inside the group
        Assert.Equal([_a.Id], _d.Selection);
        Assert.Equal(["Group", "A"], _d.IsolationPath.Select(l => l.Name));
        Click(105, 105);
        Assert.Empty(_d.Selection); // B isn't the isolated shape

        _d.StepOut();
        Assert.Equal(_group, _d.Isolated);
        Assert.Equal([_a.Id], _d.Selection);

        _d.Isolate(_a.Id);
        _d.LeaveIsolation();
        Assert.Null(_d.Isolated);
        Assert.Equal([_group], _d.Selection);
    }

    [Fact]
    public void Choosing_a_layer_outside_leaves_isolation_and_undoing_the_group_away_ends_it()
    {
        _d.Isolate(_group);
        _d.Select([_c.Id]);
        Assert.Null(_d.Isolated);

        _d.Isolate(_group);
        _s.Document.Undo(); // the grouping
        Assert.Null(_d.Isolated);
        Assert.Empty(_d.IsolationPath);
    }

    [Fact]
    public void Hidden_locked_and_text_layers_arent_isolated()
    {
        _d.Tool = DesignTool.Text;
        _d.Press(new PointD(20, 200), DragKeys.None, Reach);
        _d.DragTo(new PointD(120, 230), DragKeys.None, Reach);
        _d.Release();
        var text = _d.Selection.Single();
        _d.Tool = DesignTool.Select;

        Assert.False(_d.Isolate(text));
        _commands.SetVisible(_d.TemplateId, _c.Id, false);
        Assert.False(_d.Isolate(_c.Id));
        Assert.Null(_d.Isolated);
    }

    private static RectD Round(RectD r) => new(Math.Round(r.X, 3), Math.Round(r.Y, 3), Math.Round(r.Width, 3), Math.Round(r.Height, 3));
}
