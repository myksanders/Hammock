using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>Copying nodes between looks (Ctrl+C, X and V in the node panel).</summary>
public sealed class NodeClipboardTests
{
    private readonly Sample _s = new();
    private readonly TemplateCommands _templates;
    private readonly LookCommands _c;
    private readonly TemplateId _template;
    private readonly LayerId _layer;
    private readonly LayerId _other;

    public NodeClipboardTests()
    {
        _templates = new TemplateCommands(_s.Document);
        _c = new LookCommands(_templates);
        _template = _templates.NewTemplate(_s.Set, "Frame");
        _layer = Box("Box");
        _other = Box("Other");
        _c.AddLook(_template, _layer);
    }

    private LayerId Box(string name)
    {
        var box = RectangleLayer.Create(name, Length.Zero, Length.Zero, Length.Point(10), Length.Point(10));
        _templates.AddLayer(_template, box);
        return box.Id;
    }

    private LookGraph Look(LayerId layer) => _s.Document.Current.Templates[_template].LookOf(layer)!;

    private static LookNode Of(LookGraph look, string kind) => look.Nodes.Single(n => n.Kind == kind);

    // Layer → blur → opacity → look on the first layer.
    private (NodeId Blur, NodeId Opacity) Chain()
    {
        var look = Look(_layer);
        var blur = _c.AddNode(_template, _layer, [], "picture.blur", new PanelPoint(200, 30), new NewNodeWire(Of(look, NodeCatalogue.LayerIn).Id, "Picture", true, "Picture") { Inserts = true });
        var opacity = _c.AddNode(_template, _layer, [], "picture.opacity", new PanelPoint(420, 60), new NewNodeWire(blur, "Picture", true, "Picture") { Inserts = true });
        _c.SetSetting(_template, _layer, [], opacity, "Opacity", new NumberSetting(40));
        return (blur, opacity);
    }

    [Fact]
    public void Nodes_pasted_into_another_layers_look_keep_their_settings_places_and_the_wires_among_them()
    {
        var (blur, opacity) = Chain();
        _c.AddLook(_template, _other);
        var copied = NodeClipboard.Copy(Look(_layer), [blur, opacity])!;

        var pasted = _c.Paste(_template, _other, [], copied, new PanelPoint(1000, 500));

        var look = Look(_other);
        var (first, second) = (Of(look, "picture.blur"), Of(look, "picture.opacity"));
        Assert.Equal([first.Id, second.Id], pasted);
        Assert.Equal((new PanelPoint(1000, 500), new PanelPoint(1220, 530)), (first.Position, second.Position));
        Assert.Equal(new NumberSetting(40), second.SettingOf("Opacity"));
        Assert.Contains(new LookLink(first.Id, "Picture", second.Id, "Picture"), look.Links);
        Assert.Contains(new LookLink(Of(look, NodeCatalogue.LayerIn).Id, "Picture", Of(look, NodeCatalogue.LookOut).Id, "Look"), look.Links);
        Assert.Equal(2, look.Links.Count);
        Assert.NotEqual(blur, first.Id);

        Assert.Equal(EditLabels.PasteNodes, _s.Document.UndoLabel);
        _s.Document.Undo();
        Assert.Equal(2, Look(_other).Nodes.Count);
    }

    [Fact]
    public void A_whole_look_pasted_onto_a_layer_without_one_is_that_look_in_one_undo_step()
    {
        Chain();
        var from = Look(_layer);
        var copied = NodeClipboard.Copy(from, [.. from.Nodes.Select(n => n.Id)])!;

        _c.Paste(_template, _other, [], copied, new PanelPoint(1000, 500));

        var look = Look(_other);
        Assert.Equal(from.Nodes.Select(n => (n.Kind, n.Position)).Order(), look.Nodes.Select(n => (n.Kind, n.Position)).Order());
        Assert.Equal(new LookLink(Of(look, "picture.opacity").Id, "Picture", Of(look, NodeCatalogue.LookOut).Id, "Look"), look.LinkInto(Of(look, NodeCatalogue.LookOut).Id, "Look"));
        Assert.Equal(new LookLink(Of(look, NodeCatalogue.LayerIn).Id, "Picture", Of(look, "picture.blur").Id, "Picture"), look.LinkInto(Of(look, "picture.blur").Id, "Picture"));
        Assert.Equal(3, look.Links.Count);

        _s.Document.Undo();
        Assert.Null(_s.Document.Current.Templates[_template].LookOf(_other));
    }

    [Fact]
    public void Pasting_a_look_output_never_takes_over_a_look_that_does_something()
    {
        var (blur, _) = Chain();
        var before = Look(_layer);
        var copied = NodeClipboard.Copy(before, [.. before.Nodes.Select(n => n.Id)])!;

        _c.Paste(_template, _layer, [], copied, new PanelPoint(0, 400));

        var look = Look(_layer);
        Assert.Single(look.Nodes, n => n.Kind == NodeCatalogue.LayerIn);
        Assert.Equal(before.LinkInto(Of(before, NodeCatalogue.LookOut).Id, "Look"), look.LinkInto(Of(look, NodeCatalogue.LookOut).Id, "Look"));
        var second = look.Nodes.Single(n => n.Kind == "picture.blur" && n.Id != blur);
        Assert.Equal(Of(look, NodeCatalogue.LayerIn).Id, look.LinkInto(second.Id, "Picture")!.From); // the layer is there to draw from
    }

    [Fact]
    public void Nodes_go_into_and_out_of_groups_but_a_groups_own_ends_stay_behind()
    {
        var (blur, opacity) = Chain();
        var group = _c.Group(_template, _layer, [], [blur, opacity], "Both");
        var inside = Look(_layer).At([group]);
        var copied = NodeClipboard.Copy(inside, [.. inside.Nodes.Select(n => n.Id)])!;
        Assert.Equal(["picture.blur", "picture.opacity"], copied.Nodes.Select(n => n.Kind).Order());
        Assert.Single(copied.Links);
        Assert.Null(NodeClipboard.Copy(inside, [Of(inside, LookGraph.GroupInputKind).Id]));

        _c.Paste(_template, _layer, [group], copied, new PanelPoint(0, 300));
        Assert.Equal(2, Look(_layer).At([group]).Nodes.Count(n => n.Kind == "picture.blur"));
        _c.Paste(_template, _layer, [], copied, new PanelPoint(0, 300));
        Assert.Single(Look(_layer).Nodes, n => n.Kind == "picture.blur");
    }

    [Fact]
    public void Pasting_twice_in_one_place_shows_both()
    {
        var (blur, _) = Chain();
        var copied = NodeClipboard.Copy(Look(_layer), [blur])!;

        _c.Paste(_template, _layer, [], copied, new PanelPoint(0, 300));
        _c.Paste(_template, _layer, [], copied, new PanelPoint(0, 300));

        Assert.Equal(3, Look(_layer).Nodes.Where(n => n.Kind == "picture.blur").Select(n => n.Position).Distinct().Count());
    }

    [Fact]
    public void Copied_nodes_let_go_of_swatches_and_fields_deleted_before_they_are_pasted()
    {
        var gone = new LookGraph(
            [
                new LookNode(NodeId.New(), "card.field", default, [new NodeSetting("Field", new FieldSetting(FieldId.New()))]),
                new LookNode(NodeId.New(), "picture.gradient", default, [new NodeSetting("More colours", new ColoursSetting([new PlacedColour(0.5, new SwatchColour(SwatchId.New()))]))]),
            ],
            []);

        _c.Paste(_template, _layer, [], gone, new PanelPoint(0, 300));

        var look = Look(_layer);
        Assert.Null(Of(look, "card.field").SettingOf("Field"));
        Assert.Equal(new ColoursSetting([new PlacedColour(0.5, RgbColour.Black)]), Of(look, "picture.gradient").SettingOf("More colours"));
    }
}
