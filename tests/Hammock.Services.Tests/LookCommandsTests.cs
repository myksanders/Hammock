using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

public sealed class LookCommandsTests
{
    private readonly Sample _s = new();
    private readonly TemplateCommands _templates;
    private readonly LookCommands _c;
    private readonly TemplateId _template;
    private readonly LayerId _layer;

    public LookCommandsTests()
    {
        _templates = new TemplateCommands(_s.Document);
        _c = new LookCommands(_templates);
        _template = _templates.NewTemplate(_s.Set, "Frame");
        var box = RectangleLayer.Create("Box", Length.Zero, Length.Zero, Length.Point(10), Length.Point(10));
        _templates.AddLayer(_template, box);
        _layer = box.Id;
        _c.AddLook(_template, _layer);
    }

    private LookGraph Look => _s.Document.Current.Templates[_template].LookOf(_layer)!;

    private LookNode In => Look.Nodes.Single(n => n.Kind == NodeCatalogue.LayerIn);

    private LookNode Out => Look.Nodes.Single(n => n.Kind == NodeCatalogue.LookOut);

    // Layer in → blur → look out, built with the commands.
    private NodeId Blur()
    {
        var blur = _c.AddNode(_template, _layer, [], "picture.blur", new PanelPoint(200, 0));
        Assert.True(_c.Connect(_template, _layer, [], new LookLink(In.Id, "Picture", blur, "Picture")));
        Assert.True(_c.Connect(_template, _layer, [], new LookLink(blur, "Picture", Out.Id, "Look")));
        return blur;
    }

    [Fact]
    public void A_new_look_draws_the_layer_as_it_was_and_is_one_undo_step()
    {
        Assert.Equal([new LookLink(In.Id, "Picture", Out.Id, "Look")], Look.Links);
        Assert.Equal(EditLabels.AddLook, _s.Document.UndoLabel);
        Assert.Throws<InvalidOperationException>(() => _c.AddLook(_template, _layer));

        _s.Document.Undo();
        Assert.Null(_s.Document.Current.Templates[_template].LookOf(_layer));
    }

    [Fact]
    public void Each_graph_edit_is_one_undo_step_with_its_own_label()
    {
        var blur = Blur();
        Assert.Equal(EditLabels.ConnectNodes, _s.Document.UndoLabel);

        _c.SetSetting(_template, _layer, [], blur, "Radius", new LengthSetting(Length.Millimetre(2)));
        Assert.Equal(EditLabels.ChangeNodeSetting, _s.Document.UndoLabel);
        _c.MoveNodes(_template, _layer, [], [blur], 50, -25);
        Assert.Equal(new PanelPoint(250, -25), Look.Find(blur)!.Position);
        _c.Rename(_template, _layer, [], blur, "  Soft  ");
        Assert.Equal("Soft", Look.Find(blur)!.Label);
        _c.Mute(_template, _layer, [], [blur], true);
        Assert.True(Look.Find(blur)!.Muted);
        Assert.Equal(EditLabels.MuteNodes, _s.Document.UndoLabel);

        _s.Document.Undo();
        _s.Document.Undo();
        _s.Document.Undo();
        Assert.Equal(new PanelPoint(200, 0), Look.Find(blur)!.Position);
        Assert.Null(Look.Find(blur)!.Label);
        _s.Document.Undo();
        Assert.Null(Look.Find(blur)!.SettingOf("Radius"));
    }

    [Fact]
    public void Wires_that_dont_fit_are_refused_without_an_edit()
    {
        var blur = Blur();
        var label = _s.Document.UndoLabel;

        Assert.False(_c.Connect(_template, _layer, [], new LookLink(In.Id, "Picture", blur, "Radius")));
        Assert.False(_c.Connect(_template, _layer, [], new LookLink(blur, "Picture", blur, "Picture")));
        Assert.True(_c.Connect(_template, _layer, [], new LookLink(blur, "Picture", Out.Id, "Look")));
        Assert.Equal(label, _s.Document.UndoLabel);
    }

    [Fact]
    public void Grouping_and_ungrouping_keep_the_look_and_reach_inside()
    {
        var blur = Blur();
        var before = Look;

        var group = _c.Group(_template, _layer, [], [blur], "Soft");
        Assert.Equal(PortType.Picture, Look.Find(group)!.Inner!.Ports[0].Type);
        _c.SetSetting(_template, _layer, [group], blur, "Radius", new LengthSetting(Length.Millimetre(3)));
        Assert.Equal(new LengthSetting(Length.Millimetre(3)), Look.At([group]).Find(blur)!.SettingOf("Radius"));

        _c.Ungroup(_template, _layer, [], group);
        Assert.Equal(before.Links.ToHashSet(), Look.Links.ToHashSet());
        Assert.Equal(EditLabels.UngroupNodes, _s.Document.UndoLabel);
    }

    [Fact]
    public void Deleting_nodes_takes_their_wires_and_removing_the_look_takes_the_graph()
    {
        var blur = Blur();

        _c.RemoveNodes(_template, _layer, [], [blur]);
        Assert.Empty(Look.Links);

        _c.RemoveLook(_template, _layer);
        Assert.Null(_s.Document.Current.Templates[_template].LookOf(_layer));
        Assert.Equal(EditLabels.RemoveLook, _s.Document.UndoLabel);
    }

    [Fact]
    public void A_kind_not_in_the_catalogue_cant_be_added()
    {
        Assert.Throws<ArgumentException>(() => _c.AddNode(_template, _layer, [], "picture.nonsense", default));
    }

    [Fact]
    public void A_drag_shows_moves_live_and_is_one_undo_step()
    {
        var blur = Blur();

        using (var drag = _templates.BeginChange(EditLabels.MoveNodes, _template))
        {
            drag.Show(t => LookCommands.InGraph(t, _layer, [], g => LookCommands.Moved(g, [blur], 10, 0)));
            drag.Show(t => LookCommands.InGraph(t, _layer, [], g => LookCommands.Moved(g, [blur], 30, 5)));
            Assert.Equal(new PanelPoint(230, 5), Look.Find(blur)!.Position);
            drag.Finish();
        }

        _s.Document.Undo();
        Assert.Equal(new PanelPoint(200, 0), Look.Find(blur)!.Position);
    }

    [Fact]
    public void Duplicating_a_layer_copies_its_look()
    {
        Blur();

        var copy = Assert.Single(_templates.Duplicate(_template, [_layer], n => n + " copy"));

        Assert.Equal(Look, _s.Document.Current.Templates[_template].LookOf(copy));
    }
}
