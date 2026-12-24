using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

/// <summary>The layer's own properties in its look, suggestions for the next node, and which node costs what (ADR 0050).</summary>
public sealed class LayerValuesTests
{
    private static Length Mm(decimal mm) => Length.Millimetre(mm);

    private static readonly RectangleLayer Box = RectangleLayer.Create("Box", Mm(5), Mm(5), Mm(30), Mm(20), new SolidPaint(new RgbColour(200, 30, 30)),
        Stroke.Solid(RgbColour.Black, Mm(0.5m))) with { CornerRadius = Mm(2) };

    private static readonly TextLayer Title = TextLayer.Create("Title", Mm(5), Mm(5), Mm(30), Mm(8), [new LiteralText("Name")],
        new TextStyle("Cinzel", Length.Point(12), new CmykColour(0, 100, 100, 0), Weight: TextStyle.Bold, Italic: true));

    [Fact]
    public void A_shape_gives_its_fill_outline_corners_and_size()
    {
        Assert.Equal(new ColourFlow(new RgbColour(200, 30, 30)), LayerValues.Of(Box, LayerValues.Fill));
        Assert.Equal(new ColourFlow(RgbColour.Black), LayerValues.Of(Box, LayerValues.OutlineColour));
        Assert.Equal(new LengthFlow(Mm(0.5m)), LayerValues.Of(Box, LayerValues.OutlineWidth));
        Assert.Equal(new LengthFlow(Mm(2)), LayerValues.Of(Box, LayerValues.CornerRadius));
        Assert.Equal(new LengthFlow(Mm(30)), LayerValues.Of(Box, LayerValues.Width));
        Assert.False(LayerValues.Has(Box, LayerValues.Font));
        Assert.Null(LayerValues.Of(Box, LayerValues.Font));
    }

    [Fact]
    public void A_text_gives_its_font_style_size_and_colour()
    {
        Assert.Equal(new TextFlow("Cinzel"), LayerValues.Of(Title, LayerValues.Font));
        Assert.Equal(new TextFlow("Bold Italic"), LayerValues.Of(Title, LayerValues.Style));
        Assert.Equal(new LengthFlow(Length.Point(12)), LayerValues.Of(Title, LayerValues.Size));
        Assert.Equal(new ColourFlow(new CmykColour(0, 100, 100, 0)), LayerValues.Of(Title, LayerValues.Colour));
        Assert.False(LayerValues.Has(Title, LayerValues.Fill));
    }

    [Fact]
    public void No_fill_and_a_gradient_give_no_colour()
    {
        Assert.Null(LayerValues.Of(Box with { Fill = null }, LayerValues.Fill));
        Assert.Null(LayerValues.Of(Box with { Fill = new LinearGradient(LengthPoint.Mm(0, 0), LengthPoint.Mm(1, 0), [new GradientStop(0, RgbColour.Black), new GradientStop(1, RgbColour.White)]) }, LayerValues.Fill));
        Assert.Equal(new LengthFlow(Length.Zero), LayerValues.Of(Box with { Stroke = null }, LayerValues.OutlineWidth));
    }

    [Fact]
    public void Every_value_is_an_output_of_the_layer_node_with_its_type()
    {
        var node = NodeCatalogue.Find(NodeCatalogue.LayerIn)!;
        Assert.All(LayerValues.All, v => Assert.Equal(v.Type, node.Output(v.Name)?.Type));
        foreach (var (name, type) in LayerValues.All)
        {
            Assert.All(new Layer[] { Box, Title }.Select(l => LayerValues.Of(l, name)).OfType<Flow>(), flow => Assert.Equal(type, flow.Type));
        }
    }

    [Fact]
    public void A_look_wired_to_the_layers_fill_follows_the_fill_a_rule_gives_it_on_this_card()
    {
        var (layer, shape, look) = (Node(NodeCatalogue.LayerIn), Node("shape.fill"), Node(NodeCatalogue.LookOut));
        var graph = new LookGraph([layer, shape, look],
        [
            new LookLink(layer.Id, "Shape", shape.Id, "Shape"),
            new LookLink(layer.Id, LayerValues.Fill, shape.Id, "Colour"),
            new LookLink(shape.Id, "Picture", look.Id, "Look"),
        ]);
        var kind = new FieldDef(FieldId.New(), "Kind", FieldType.Text, []);
        var blue = new SolidPaint(new RgbColour(0, 0, 255));
        var template = (Template.Create("T", PhysicalSize.Cards.Poker) with
        {
            Layers = [Box],
            Rules = [new VariantRule(new Condition([Clause.Is(kind.Id, new TextValue("Spell"))]), [new SetFill(Box.Id, blue)])],
        }).SetLook(Box.Id, graph);
        var card = Card.Create(SetId.New());

        Assert.Equal(new RgbColour(200, 30, 30), FillOf(card));
        Assert.Equal(blue.Colour, FillOf(card.With(kind.Id, new TextValue("Spell"))));

        Colour FillOf(Card c) => ((ShapeFillEffect)((EffectOp)Assert.Single(CardEvaluator.Evaluate(template, c).Ops)).Effect).Colour;
    }

    [Theory]
    [InlineData(PortType.Picture)]
    [InlineData(PortType.Shape)]
    [InlineData(PortType.Number)]
    [InlineData(PortType.Length)]
    [InlineData(PortType.Colour)]
    [InlineData(PortType.YesNo)]
    [InlineData(PortType.Text)]
    public void Everything_suggested_fits_the_wire_and_nothing_that_fits_is_left_out(PortType type)
    {
        foreach (var from in NodeCatalogue.All.Select(k => k.Kind).Append(null))
        {
            var after = NodeSuggestions.Following(type, from);
            Assert.All(after, s => Assert.Equal(type, NodeCatalogue.Find(s.Kind)!.Input(s.Port)!.Type));
            Assert.True(after[0].IsLikely);
            Assert.Equal(NodeCatalogue.All.Where(k => k.Kind != NodeCatalogue.LookOut && k.Inputs.Any(i => i.Type == type)).Select(k => k.Kind).Order(), after.Select(s => s.Kind).Order());
        }

        var before = NodeSuggestions.Giving(type);
        Assert.All(before, s => Assert.Equal(type, NodeCatalogue.Find(s.Kind)!.Output(s.Port)!.Type));
        Assert.True(before[0].IsLikely);
    }

    [Fact]
    public void What_usually_follows_a_node_comes_first()
    {
        Assert.Equal(NodeCatalogue.Light, NodeSuggestions.Following(PortType.Picture, "picture.height-to-normal")[0].Kind);
        Assert.Equal("picture.blur", NodeSuggestions.Following(PortType.Picture, "picture.alpha")[0].Kind);
        Assert.Equal("shape.fill", NodeSuggestions.Following(PortType.Shape, NodeCatalogue.LayerIn)[0].Kind);
        Assert.Equal(new NodeSuggestion("picture.blend", "Above", true), NodeSuggestions.Following(PortType.Picture, NodeCatalogue.Light)[0]);
    }

    [Fact]
    public void Each_nodes_own_time_leaves_out_what_the_nodes_before_it_took()
    {
        var (layer, blur, fill, look) = (Node(NodeCatalogue.LayerIn), Node("picture.blur"), Node("picture.fill"), Node(NodeCatalogue.LookOut));
        var unused = Node("picture.alpha");
        var graph = new LookGraph([layer, blur, fill, look, unused],
        [
            new LookLink(layer.Id, "Picture", blur.Id, "Picture"),
            new LookLink(blur.Id, "Picture", fill.Id, "Picture"),
            new LookLink(fill.Id, "Picture", look.Id, "Look"),
            new LookLink(layer.Id, "Picture", unused.Id, "Picture"),
        ]);
        var context = new LookContext(Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!);
        var own = LookCosts.OwnPictures(graph, LookEngine.WireValues(graph, [], context).Values);
        var drawn = EffectTree.All(LookEngine.Evaluate(graph, context).Effect!)
            .ToDictionary(e => e, e => TimeSpan.FromMilliseconds(e switch { BlurEffect => 20, FillEffect => 6, _ => 1 }));

        var times = LookCosts.Times(own, drawn);
        Assert.Equal(20, times[blur.Id].TotalMilliseconds);
        Assert.Equal(6, times[fill.Id].TotalMilliseconds);
        Assert.False(times.ContainsKey(unused.Id));
        Assert.Equal([DrawSpeed.Slow, DrawSpeed.Medium, DrawSpeed.Fast], new[] { times[blur.Id], times[fill.Id], times[layer.Id] }.Select(LookCosts.SpeedOf));
    }

    [Fact]
    public void A_groups_time_is_everything_drawn_inside_it()
    {
        var group = BuiltInRecipes.All.Single(r => r.Key == BuiltInRecipes.Bevel).Recipe.AsGroup(default);
        var (layer, look) = (Node(NodeCatalogue.LayerIn), Node(NodeCatalogue.LookOut));
        var graph = new LookGraph([layer, group, look], [new LookLink(layer.Id, "Picture", group.Id, "Picture"), new LookLink(group.Id, "Picture", look.Id, "Look")]);
        var context = new LookContext(Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!);
        var own = LookCosts.OwnPictures(graph, LookEngine.WireValues(graph, [], context).Values);
        Assert.Equal(EffectTree.All(LookEngine.Evaluate(graph, context).Effect!).Count - 1, own[group.Id].Count); // all but the layer itself
    }

    private static LookNode Node(string kind) => new(NodeId.New(), kind, default);
}
