using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>Ruler guides (canvas batch, step 4).</summary>
public sealed class GuideTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly DesignSession _d;

    public GuideTests()
    {
        _c = new TemplateCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _d = new DesignSession(_c, id, new LayerNames("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text"));
    }

    private Template T => _d.Template;

    private void DragOut(GuideAxis axis, double x, double y, bool overRuler = false)
    {
        _d.PressGuide(null, axis, new PointD(0, 0));
        _d.DragTo(new PointD(x, y), DragKeys.None, Reach);
        _d.Release(overRuler);
    }

    [Fact]
    public void A_guide_dragged_out_of_a_ruler_lands_to_a_tenth_of_a_millimetre_as_one_undo_step()
    {
        DragOut(GuideAxis.Vertical, Length.Millimetre(20.04m).Points, 100);

        Assert.Equal([new Guide(GuideAxis.Vertical, Length.Millimetre(20))], T.Guides);
        Assert.Equal(EditLabels.AddGuide, _s.Document.UndoLabel);
        _s.Document.Undo();
        Assert.Empty(T.Guides);
    }

    [Fact]
    public void A_guide_snaps_to_the_cards_lines_and_one_let_go_over_a_ruler_goes()
    {
        var centre = T.Size.Height.Points / 2;
        DragOut(GuideAxis.Horizontal, 40, centre + 1);
        Assert.Equal(centre, T.Guides.Single().At.Points, 3);

        DragOut(GuideAxis.Horizontal, 40, 30, overRuler: true); // a new one put straight back
        Assert.Single(T.Guides);

        _d.Press(new PointD(40, centre + 1), DragKeys.None, Reach); // picked up with the selection tool…
        _d.DragTo(new PointD(40, -50), DragKeys.None, Reach);
        _d.Release(overRuler: true); // …and dropped on the ruler
        Assert.Empty(T.Guides);
        Assert.Equal(EditLabels.RemoveGuide, _s.Document.UndoLabel);
    }

    [Fact]
    public void Layers_snap_to_guides_that_show_and_locked_or_hidden_guides_cant_be_picked()
    {
        DragOut(GuideAxis.Vertical, Length.Millimetre(30).Points, 0);
        var guide = T.Guides.Single().At.Points;
        _d.Tool = DesignTool.Rectangle;
        _d.Press(new PointD(10, 100), DragKeys.None, Reach);
        _d.DragTo(new PointD(40, 130), DragKeys.None, Reach);
        _d.Release();
        var id = _d.Selection.Single();

        // Moved so its left edge is just short of the guide: it snaps.
        _d.Press(new PointD(20, 110), DragKeys.None, Reach);
        _d.DragTo(new PointD(20 + (guide - 10) - 1, 110), DragKeys.None, Reach);
        _d.Release();
        Assert.Equal(guide, LayerGeometry.CardBounds(T, id).X, 3);

        _d.Select([]);
        _d.GuidesLocked = true;
        Assert.Null(_d.GuideAt(new PointD(guide, 10), Reach));
        _d.GuidesLocked = false;
        _d.GuidesShown = false;
        Assert.Null(_d.GuideAt(new PointD(guide, 10), Reach));
        _d.GuidesShown = true;
        Assert.Equal(0, _d.GuideAt(new PointD(guide, 10), Reach));
    }

    private LayerId Rectangle(double x, double y, double w, double h)
    {
        _d.Tool = DesignTool.Rectangle;
        _d.Press(new PointD(x, y), DragKeys.None, Reach);
        _d.DragTo(new PointD(x + w, y + h), DragKeys.None, Reach);
        _d.Release();
        return _d.Selection.Single();
    }

    [Fact]
    public void A_layer_moved_between_two_others_settles_in_the_middle_showing_equal_gaps()
    {
        Rectangle(20, 150, 16, 16);
        Rectangle(100, 150, 16, 16);
        var moving = Rectangle(60, 100, 16, 16);

        _d.Press(new PointD(68, 108), DragKeys.None, Reach);
        _d.DragTo(new PointD(69.5, 158), DragKeys.None, Reach);

        var box = LayerGeometry.CardBounds(T, moving);
        Assert.Equal(60, box.X, 3);
        Assert.Equal([24.0, 24.0], _d.Guides!.Measures.Where(m => m.From.Y == m.To.Y).Select(m => Math.Round(m.Length, 3)));
        _d.Release();
    }
}
