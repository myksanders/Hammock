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

    [Fact]
    public void A_node_added_on_a_wire_is_wired_in_the_same_undo_step()
    {
        var alpha = _c.AddNode(_template, _layer, [], "picture.alpha", new PanelPoint(200, 100), new NewNodeWire(In.Id, "Picture", true, "Picture"));
        Assert.Contains(new LookLink(In.Id, "Picture", alpha, "Picture"), Look.Links);
        Assert.Contains(new LookLink(In.Id, "Picture", Out.Id, "Look"), Look.Links); // what was there stays

        // The other way: something to feed an input.
        var blur = Blur();
        var length = _c.AddNode(_template, _layer, [], "value.length", default, new NewNodeWire(blur, "Radius", false, "Length"));
        Assert.Contains(new LookLink(length, "Length", blur, "Radius"), Look.Links);

        _s.Document.Undo();
        Assert.Null(Look.Find(length));
        Assert.Null(Look.LinkInto(blur, "Radius"));
    }

    [Fact]
    public void A_node_put_into_a_wire_takes_over_what_the_wire_fed()
    {
        var blur = _c.AddNode(_template, _layer, [], "picture.blur", new PanelPoint(200, 0), new NewNodeWire(In.Id, "Picture", true, "Picture") { Inserts = true });
        Assert.Equal(new HashSet<LookLink> { new(In.Id, "Picture", blur, "Picture"), new(blur, "Picture", Out.Id, "Look") }, Look.Links.ToHashSet());

        // An effect goes in the same way, by the group's own ports.
        var shadow = _c.AddRecipe(_template, _layer, [], BuiltInRecipes.All[0].Recipe, default, new NewNodeWire(blur, "Picture", true, "Picture") { Inserts = true });
        Assert.Contains(new LookLink(shadow, "Picture", Out.Id, "Look"), Look.Links);

        _s.Document.Undo();
        _s.Document.Undo();
        Assert.Equal([new LookLink(In.Id, "Picture", Out.Id, "Look")], Look.Links);
    }

    [Fact]
    public void What_follows_a_node_put_into_a_wire_moves_over_to_make_room()
    {
        var output = Out.Position;
        var at = new PanelPoint(In.Position.X + 250, In.Position.Y);
        var wire = new NewNodeWire(In.Id, "Picture", true, "Picture") { Inserts = true, Room = 260 };
        _c.AddNode(_template, _layer, [], "picture.blur", at, wire);
        Assert.Equal(new PanelPoint(Math.Max(output.X, at.X + 260), output.Y), Out.Position);
        Assert.True(Out.Position.X > output.X);

        // There is room already: nothing moves.
        var now = Out.Position;
        _c.AddNode(_template, _layer, [], "picture.alpha", at with { X = at.X - 100 }, wire);
        Assert.Equal(at, Look.Nodes.Single(n => n.Kind == "picture.blur").Position with { X = at.X });
        Assert.True(Out.Position.X >= now.X);
        _s.Document.Undo();
        Assert.Equal(now, Out.Position);
    }

    [Fact]
    public void An_effect_that_follows_an_outline_takes_it_from_the_layer_or_the_effect_before_it_that_gives_one()
    {
        static LookRecipe Effect(string key) => BuiltInRecipes.All.Single(r => r.Key == key).Recipe;

        // A blur has no outline to give, so the torn edge follows the layer's own.
        var blur = Blur();
        var torn = _c.AddRecipe(_template, _layer, [], Effect(BuiltInRecipes.RoughEdge), default, new NewNodeWire(blur, "Picture", true, "Picture") { Inserts = true });
        Assert.Contains(new LookLink(blur, "Picture", torn, "Picture"), Look.Links);
        Assert.Contains(new LookLink(In.Id, "Shape", torn, "Shape"), Look.Links);

        // Studs after it follow the torn edge, also with an effect between that knows of no outline.
        var shadow = _c.AddRecipe(_template, _layer, [], Effect(BuiltInRecipes.DropShadow), default, new NewNodeWire(torn, "Picture", true, "Picture") { Inserts = true });
        var studs = _c.AddRecipe(_template, _layer, [], Effect(BuiltInRecipes.Studs), default, new NewNodeWire(shadow, "Picture", true, "Picture") { Inserts = true });
        Assert.Contains(new LookLink(torn, "Shape", studs, "Shape"), Look.Links);
        Assert.DoesNotContain(Look.Links, l => l.To == shadow && l.Input == "Shape");

        _s.Document.Undo();
        Assert.Null(Look.Find(studs));
        Assert.DoesNotContain(Look.Links, l => l.To == studs);
    }

    [Fact]
    public void An_effect_that_gives_foil_or_height_has_it_wired_to_the_look_and_the_next_goes_on_from_there()
    {
        static LookRecipe Effect(string key) => BuiltInRecipes.All.Single(r => r.Key == key).Recipe;
        NodeId After(NodeId node, string key) => _c.AddRecipe(_template, _layer, [], Effect(key), default, new NewNodeWire(node, "Picture", true, "Picture") { Inserts = true });

        var edge = After(In.Id, BuiltInRecipes.FoilEdge);
        Assert.Equal(new LookLink(edge, "Foil", Out.Id, "Foil"), Look.LinkInto(Out.Id, "Foil"));
        Assert.Null(Look.LinkInto(edge, "Foil"));

        // One after it takes its foil in, and gives both to the look.
        var after = After(edge, BuiltInRecipes.FoilSparkle);
        Assert.Equal(new LookLink(edge, "Foil", after, "Foil"), Look.LinkInto(after, "Foil"));
        Assert.Equal(new LookLink(after, "Foil", Out.Id, "Foil"), Look.LinkInto(Out.Id, "Foil"));

        // One before it gives its own to that, so the look still has them all.
        var before = After(In.Id, BuiltInRecipes.FoilSparkle);
        Assert.Equal(new LookLink(before, "Foil", edge, "Foil"), Look.LinkInto(edge, "Foil"));
        Assert.Equal(new LookLink(after, "Foil", Out.Id, "Foil"), Look.LinkInto(Out.Id, "Foil"));

        // Height is its own, and one step to undo with the effect.
        var raised = After(after, BuiltInRecipes.Raised);
        Assert.Equal(new LookLink(raised, "Height", Out.Id, "Height"), Look.LinkInto(Out.Id, "Height"));
        _s.Document.Undo();
        Assert.Null(Look.LinkInto(Out.Id, "Height"));
    }

    [Fact]
    public void An_effect_put_beside_the_look_leaves_the_card_s_foil_alone()
    {
        _c.AddRecipe(_template, _layer, [], BuiltInRecipes.All.Single(r => r.Key == BuiltInRecipes.FoilEdge).Recipe, default);
        Assert.Null(Look.LinkInto(Out.Id, "Foil"));
    }

    [Fact]
    public void An_output_that_feeds_several_nodes_keeps_feeding_them()
    {
        var blur = Blur();
        Assert.True(_c.Connect(_template, _layer, [], new LookLink(In.Id, "Picture", Out.Id, "Look")));
        var alpha = _c.AddNode(_template, _layer, [], "picture.alpha", default, new NewNodeWire(In.Id, "Picture", true, "Picture") { Inserts = true });
        Assert.Equal(new LookLink(In.Id, "Picture", blur, "Picture"), Look.LinkInto(blur, "Picture"));
        Assert.Equal(new LookLink(In.Id, "Picture", Out.Id, "Look"), Look.LinkInto(Out.Id, "Look"));
        Assert.NotNull(Look.LinkInto(alpha, "Picture"));
    }

    [Fact]
    public void A_wire_that_does_not_fit_leaves_the_node_on_its_own()
    {
        var number = _c.AddNode(_template, _layer, [], "value.number", default, new NewNodeWire(In.Id, "Picture", true, "Number"));
        Assert.NotNull(Look.Find(number));
        Assert.Single(Look.Links);
    }
}
