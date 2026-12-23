using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Templates;

public sealed class LookGraphTests
{
    private static readonly LookNode In = Node("layer.in", 0);
    private static readonly LookNode Alpha = Node("picture.alpha", 200);
    private static readonly LookNode Blur = Node("picture.blur", 400);
    private static readonly LookNode Behind = Node("picture.behind", 600);
    private static readonly LookNode Out = Node("look.out", 800);

    private readonly Sample _s = new();
    private readonly TemplateSample _t;

    public LookGraphTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
    }

    private static LookNode Node(string kind, decimal x) => new(NodeId.New(), kind, new PanelPoint(x, 0));

    private static LookLink Wire(LookNode from, string output, LookNode to, string input) => new(from.Id, output, to.Id, input);

    // Layer in → alpha → blur → behind (below); layer in → behind (above); behind → out: a drop shadow.
    private static LookGraph Shadow() =>
        new([In, Alpha, Blur, Behind, Out], [
            Wire(In, "Picture", Alpha, "Picture"),
            Wire(Alpha, "Picture", Blur, "Picture"),
            Wire(Blur, "Picture", Behind, "Below"),
            Wire(In, "Picture", Behind, "Above"),
            Wire(Behind, "Picture", Out, "Look"),
        ]);

    private static PortType Pictures(LookLink link) => PortType.Picture;

    private List<string> Check(Template template) =>
        ProjectValidator.Validate(_s.Document.Current with { Templates = _s.Document.Current.Templates.SetItem(template.Id, template) });

    private List<string> CheckLook(LookGraph graph) => Check(_t.Template.SetLook(_t.Background.Id, graph));

    [Fact]
    public void An_input_takes_one_wire_and_a_new_one_replaces_it()
    {
        var graph = Shadow().Connect(Wire(In, "Picture", Out, "Look"));

        Assert.Equal(In.Id, graph.LinkInto(Out.Id, "Look")!.From);
        Assert.Single(graph.Links, l => l.To == Out.Id);
    }

    [Fact]
    public void A_wire_that_makes_a_loop_is_refused()
    {
        var graph = Shadow();

        Assert.True(graph.MakesLoop(Wire(Behind, "Picture", Alpha, "Picture")));
        Assert.Throws<InvalidOperationException>(() => graph.Connect(Wire(Blur, "Picture", Alpha, "Picture")));
        Assert.Throws<InvalidOperationException>(() => graph.Connect(Wire(Blur, "Picture", Blur, "Radius")));
    }

    [Fact]
    public void Removing_nodes_takes_their_wires_away()
    {
        var graph = Shadow().RemoveNodes([Blur.Id]);

        Assert.DoesNotContain(graph.Nodes, n => n.Id == Blur.Id);
        Assert.DoesNotContain(graph.Links, l => l.From == Blur.Id || l.To == Blur.Id);
        Assert.Equal(3, graph.Links.Count);
    }

    [Fact]
    public void A_setting_goes_back_to_its_default_when_cleared()
    {
        var radius = new LengthSetting(Length.Millimetre(1.5m));
        var node = Blur.Set("Radius", radius);

        Assert.Equal(radius, node.SettingOf("Radius"));
        Assert.Equal(radius with { Length = Length.Millimetre(2) }, node.Set("Radius", new LengthSetting(Length.Millimetre(2))).SettingOf("Radius"));
        Assert.Null(node.Set("Radius", null).SettingOf("Radius"));
        Assert.Single(node.Set("Radius", new LengthSetting(Length.Millimetre(2))).Settings);
    }

    [Fact]
    public void Grouping_moves_nodes_inside_and_wires_them_through_ports()
    {
        var (graph, id) = Shadow().Group([Alpha.Id, Blur.Id], "Soft shadow", Pictures);

        var group = graph.Find(id)!;
        Assert.Equal(LookGraph.GroupKind, group.Kind);
        Assert.Equal("Soft shadow", group.Label);
        Assert.Equal([In.Id, id, Behind.Id, Out.Id], graph.Nodes.Select(n => n.Id));
        Assert.Equal(
            [new GroupPort("Picture", PortType.Picture, PortDirection.Input), new GroupPort("Picture", PortType.Picture, PortDirection.Output)],
            group.Inner!.Ports);
        Assert.Contains(new LookLink(In.Id, "Picture", id, "Picture"), graph.Links);
        Assert.Contains(new LookLink(id, "Picture", Behind.Id, "Below"), graph.Links);
        Assert.Contains(Wire(Alpha, "Picture", Blur, "Picture"), group.Inner.Links);
        Assert.Empty(Check(_t.Template.SetLook(_t.Background.Id, graph)));
    }

    [Fact]
    public void Ungrouping_restores_the_nodes_and_wires()
    {
        var shadow = Shadow();
        var (grouped, id) = shadow.Group([Alpha.Id, Blur.Id], "Soft shadow", Pictures);

        var ungrouped = grouped.Ungroup(id);

        Assert.Equal(shadow.Nodes.Select(n => n.Id), ungrouped.Nodes.Select(n => n.Id));
        Assert.Equal(shadow.Links.ToHashSet(), ungrouped.Links.ToHashSet());
        Assert.Equal(shadow.Nodes.Select(n => n.Position), ungrouped.Nodes.Select(n => n.Position));
    }

    [Fact]
    public void An_output_used_twice_outside_a_group_is_one_port()
    {
        var graph = Shadow().Connect(Wire(Alpha, "Picture", Behind, "Above"));

        var (grouped, id) = graph.Group([Alpha.Id], "Alpha", Pictures);

        Assert.Single(grouped.Find(id)!.Inner!.Ports, p => p.Direction == PortDirection.Output);
        Assert.Equal(2, grouped.Links.Count(l => l.From == id));
    }

    [Fact]
    public void Changes_reach_a_graph_inside_groups()
    {
        var (graph, id) = Shadow().Group([Alpha.Id, Blur.Id], "Soft shadow", Pictures);
        var radius = new LengthSetting(Length.Point(4));

        var changed = graph.Within([id], g => g.UpdateNode(Blur.Id, n => n.Set("Radius", radius)));

        Assert.Equal(radius, changed.At([id]).Find(Blur.Id)!.SettingOf("Radius"));
        Assert.Throws<KeyNotFoundException>(() => changed.At([Blur.Id]));
    }

    [Fact]
    public void A_valid_look_passes_and_broken_ones_are_named()
    {
        Assert.Empty(CheckLook(Shadow()));
        Assert.NotEmpty(CheckLook(Shadow() with { Nodes = Shadow().Nodes.Add(In) }));
        Assert.NotEmpty(CheckLook(Shadow() with { Links = Shadow().Links.Add(Wire(Out, "x", Node("y", 0), "z")) }));
        Assert.NotEmpty(CheckLook(Shadow() with { Links = Shadow().Links.Add(Wire(Out, "Picture", Alpha, "Picture")) }));
        Assert.NotEmpty(CheckLook(Shadow() with { Links = Shadow().Links.Add(Wire(Behind, "Picture", In, "Loop")) }));
        Assert.NotEmpty(CheckLook(new LookGraph([Node(LookGraph.GroupKind, 0)], [])));
        Assert.NotEmpty(CheckLook(new LookGraph([Node(LookGraph.GroupInputKind, 0)], [])));
        Assert.NotEmpty(CheckLook(Shadow() with { Ports = [new GroupPort("x", PortType.Number, PortDirection.Input)] }));
        Assert.NotEmpty(Check(_t.Template with { Looks = [new LayerLook(LayerId.New(), Shadow())] }));
        Assert.NotEmpty(Check(_t.Template with { Looks = [new LayerLook(_t.Background.Id, Shadow()), new LayerLook(_t.Background.Id, Shadow())] }));
    }

    [Fact]
    public void A_node_kind_Hammock_doesnt_know_is_still_valid()
    {
        Assert.Empty(CheckLook(Shadow().AddNode(Node("picture.from-a-newer-hammock", 0))));
    }

    [Fact]
    public void Removing_a_layer_or_its_look_takes_the_look_away()
    {
        var template = _t.Template.SetLook(_t.Background.Id, Shadow());

        Assert.Empty(template.RemoveLayer(_t.Background.Id).Looks);
        Assert.Null(template.SetLook(_t.Background.Id, null).LookOf(_t.Background.Id));
    }

    [Fact]
    public void Swatches_in_a_look_are_found_and_resolved()
    {
        var gold = Swatch.Create("Gold", new CmykColour(0, 20, 80, 10));
        var fill = Node("picture.fill", 0).Set("Colour", new ColourSetting(new SwatchColour(gold.Id)));
        var (grouped, _) = Shadow().AddNode(fill).Group([fill.Id], "Fill", Pictures);
        var template = _t.Template.SetLook(_t.Background.Id, grouped);

        Assert.Contains(new SwatchColour(gold.Id), template.Colours());
        var resolved = template.MapColours(c => c is SwatchColour ? gold.Colour : c);
        Assert.Equal(new ColourSetting(gold.Colour), resolved.LookOf(_t.Background.Id)!.AllNodes().Single(n => n.Id == fill.Id).SettingOf("Colour"));
        Assert.Same(template, template.MapColours(c => c));
        Assert.NotEmpty(Check(template));
    }

    [Fact]
    public void A_look_reading_a_deleted_field_is_reported_and_its_node_loses_the_field()
    {
        var field = _s.Document.Current.Schema.Fields[0].Id;
        var read = Node("card.field", 0).Set("Field", new FieldSetting(field));
        var template = _t.Template.SetLook(_t.Background.Id, Shadow().AddNode(read));
        var project = _s.Document.Current with { Templates = _s.Document.Current.Templates.SetItem(template.Id, template) };
        var without = project.Schema with { Fields = [.. project.Schema.Fields.Skip(1)] };

        var use = Assert.Single(FieldUses.Broken(project, without), u => u.Kind == FieldUseKind.Look);
        Assert.Equal(_t.Background.Name, use.Layer);
        var repaired = FieldUses.Repair(template, without).LookOf(_t.Background.Id)!;
        Assert.Empty(repaired.Find(read.Id)!.Settings);
        Assert.Equal(Shadow().Links.Count, repaired.Links.Count);
    }
}
