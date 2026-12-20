using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

public sealed class TemplateCommandsTests
{
    private readonly Sample _s = new();
    private readonly TemplateCommands _c;

    public TemplateCommandsTests() => _c = new TemplateCommands(_s.Document);

    private Project P => _s.Document.Current;

    private static RectangleLayer Box() => RectangleLayer.Create("Box", Length.Zero, Length.Zero, Length.Point(10), Length.Point(10));

    [Fact]
    public void A_new_template_takes_the_sets_card_size_and_becomes_its_template_if_it_had_none()
    {
        var first = _c.NewTemplate(_s.Set, "Frame");
        var second = _c.NewTemplate(_s.Set, "Frame");

        Assert.Equal(P.Sets[0].CardSize, P.Templates[first].Size);
        Assert.Equal(first, P.Sets[0].Template);
        Assert.Equal("Frame 2", P.Templates[second].Name);
        Assert.Equal(EditLabels.NewTemplate, _s.Document.UndoLabel);
    }

    [Fact]
    public void Deleting_a_template_frees_the_sets_that_used_it()
    {
        var id = _c.NewTemplate(_s.Set, "Frame");
        _s.Document.Edit("Rule", t => t.UpdateSet(t.Project.Sets[0] with { TemplateRules = [new TemplateRule(Condition.Always, id)] }));

        _c.DeleteTemplate(id);

        Assert.Empty(P.Templates);
        Assert.Null(P.Sets[0].Template);
        Assert.Empty(P.Sets[0].TemplateRules);
        _s.Document.Undo();
        Assert.Equal(id, P.Sets[0].Template);
    }

    [Fact]
    public void Layer_commands_are_each_one_labelled_undo_step()
    {
        var id = _c.NewTemplate(_s.Set, "Frame");
        var box = Box();

        _c.AddLayer(id, box);
        _c.RenameLayer(id, box.Id, " Background ");
        _c.SetVisible(id, box.Id, false);
        _c.SetLocked(id, box.Id, true);

        var layer = P.Templates[id].FindLayer(box.Id)!;
        Assert.Equal(("Background", false, true), (layer.Name, layer.Visible, layer.Locked));
        Assert.Equal(EditLabels.LockLayer, _s.Document.UndoLabel);
        _s.Document.Undo();
        _s.Document.Undo();
        Assert.True(P.Templates[id].FindLayer(box.Id)!.Visible);
    }

    [Fact]
    public void A_drag_shows_live_and_becomes_one_undo_step_or_nothing_when_abandoned()
    {
        var id = _c.NewTemplate(_s.Set, "Frame");
        var box = Box();
        _c.AddLayer(id, box);
        var undoBefore = _s.Document.UndoCount;

        using (var drag = _c.BeginChange(EditLabels.MoveLayers, id))
        {
            drag.Show(t => TemplateEdits.Move(t, [box.Id], 5, 0));
            drag.Show(t => TemplateEdits.Move(t, [box.Id], 20, 0));
            Assert.Equal(20, P.Templates[id].FindLayer(box.Id)!.Transform.X.Points, 6);
            drag.Finish();
        }

        Assert.Equal(undoBefore + 1, _s.Document.UndoCount);
        using (var abandoned = _c.BeginChange(EditLabels.MoveLayers, id))
        {
            abandoned.Show(t => TemplateEdits.Move(t, [box.Id], 100, 0));
        }

        Assert.Equal(20, P.Templates[id].FindLayer(box.Id)!.Transform.X.Points, 6);
        _s.Document.Undo();
        Assert.Equal(0, P.Templates[id].FindLayer(box.Id)!.Transform.X.Points, 6);
    }

    [Fact]
    public void Group_and_ungroup_are_undoable()
    {
        var id = _c.NewTemplate(_s.Set, "Frame");
        var (a, b) = (Box(), Box());
        _c.AddLayer(id, a);
        _c.AddLayer(id, b);

        var group = _c.Group(id, [a.Id, b.Id], "Group");
        Assert.IsType<GroupLayer>(Assert.Single(P.Templates[id].Layers));

        _c.Ungroup(id, group);
        Assert.Equal(2, P.Templates[id].Layers.Count);
        _s.Document.Undo();
        Assert.Equal(group, Assert.Single(P.Templates[id].Layers).Id);
    }
}
