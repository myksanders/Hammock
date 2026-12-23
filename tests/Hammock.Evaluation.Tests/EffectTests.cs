using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

/// <summary>What drawing needs to know about a look's effect: how far it reaches, and how print splits it.</summary>
public sealed class EffectTests
{
    private static readonly Effect Layer = LayerPicture.Instance;

    private static Length Pt(decimal points) => Length.Point(points);

    private static FillEffect Shadow(decimal x, decimal y, decimal radius) =>
        new FillEffect(new BlurEffect(new OffsetEffect(new AlphaEffect(Layer), Pt(x), Pt(y)), Pt(radius)), RgbColour.Black, 0.6);

    private static BlendEffect Over(Effect below, Effect above, double opacity = 1, LookBlend mode = LookBlend.Normal) => new(below, above, mode, opacity);

    [Fact]
    public void A_shadow_reaches_as_far_as_its_offset_and_one_and_a_half_blur_radii()
    {
        var reach = EffectMeasure.Reach(Over(Shadow(4, -2, 2), Layer));

        Assert.Equal((3.0, 5.0, 7.0, 3.0), reach);
    }

    [Fact]
    public void The_layer_alone_reaches_nowhere_past_itself() => Assert.Equal(default, EffectMeasure.Reach(Layer));

    [Fact]
    public void A_shadow_splits_into_a_soft_part_under_the_layer_and_the_layer_as_it_is()
    {
        var shadow = Shadow(2, 2, 2);

        var parts = EffectParts.Of(Over(shadow, Layer));

        Assert.Equal([shadow], parts.Under);
        Assert.True(parts.Layer);
        Assert.Empty(parts.Over);
    }

    [Fact]
    public void A_glow_on_top_goes_over_the_layer()
    {
        var glow = new FillEffect(new BlurEffect(new AlphaEffect(Layer), Pt(3)), RgbColour.White, 1);

        var parts = EffectParts.Of(Over(Layer, glow));

        Assert.Empty(parts.Under);
        Assert.True(parts.Layer);
        Assert.Equal([glow], parts.Over);
    }

    [Fact]
    public void Shadows_stacked_on_shadows_peel_off_in_drawing_order()
    {
        var (near, far) = (Shadow(1, 1, 1), Shadow(4, 4, 6));

        var parts = EffectParts.Of(Over(far, Over(near, Layer)));

        Assert.Equal([far, near], parts.Under);
        Assert.True(parts.Layer);
    }

    [Theory]
    [InlineData(0.5, LookBlend.Normal)]
    [InlineData(1, LookBlend.Multiply)]
    public void A_layer_blended_in_any_other_way_is_drawn_whole_as_a_picture(double opacity, LookBlend mode)
    {
        var effect = Over(Shadow(2, 2, 2), Layer, opacity, mode);

        var parts = EffectParts.Of(effect);

        Assert.Equal([effect], parts.Under);
        Assert.False(parts.Layer);
    }

    [Fact]
    public void A_layer_that_is_itself_changed_is_drawn_whole_as_a_picture()
    {
        var blurred = new BlurEffect(Layer, Pt(2));

        var parts = EffectParts.Of(blurred);

        Assert.Equal([blurred], parts.Under);
        Assert.False(parts.Layer);
    }

    [Fact]
    public void The_built_in_drop_shadow_is_a_sound_recipe_that_puts_a_shadow_behind_the_layer()
    {
        var recipe = BuiltInRecipes.All.Single(r => r.Key == BuiltInRecipes.DropShadow).Recipe;
        Assert.Empty(recipe.Problems());

        var look = new LookGraph(
            [new LookNode(NodeId.New(), NodeCatalogue.LayerIn, default), recipe.AsGroup(default), new LookNode(NodeId.New(), NodeCatalogue.LookOut, default)],
            []);
        var (input, group, output) = (look.Nodes[0], look.Nodes[1], look.Nodes[2]);
        look = look with { Links = [new LookLink(input.Id, "Picture", group.Id, "Picture"), new LookLink(group.Id, "Picture", output.Id, "Look")] };
        var result = LookEngine.Evaluate(look, new LookContext(Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!));

        Assert.Empty(result.Problems);
        var parts = EffectParts.Of(result.Effect!);
        Assert.True(parts.Layer);
        var fill = Assert.IsType<FillEffect>(Assert.Single(parts.Under));
        Assert.Equal(0.6, fill.Opacity, 6);
    }

    private static Effect Through(string kind, params (string Name, LookValue Value)[] settings)
    {
        var node = new LookNode(NodeId.New(), kind, default, [.. settings.Select(s => new NodeSetting(s.Name, s.Value))]);
        var (input, output) = (new LookNode(NodeId.New(), NodeCatalogue.LayerIn, default), new LookNode(NodeId.New(), NodeCatalogue.LookOut, default));
        var look = new LookGraph([input, node, output], [new LookLink(input.Id, "Picture", node.Id, "Picture"), new LookLink(node.Id, "Picture", output.Id, "Look")]);
        var result = LookEngine.Evaluate(look, new LookContext(Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!));
        Assert.Empty(result.Problems);
        return result.Effect!;
    }

    [Fact]
    public void Each_image_and_colour_node_gives_its_effect_with_its_own_defaults()
    {
        Assert.Equal(new GrowEffect(Layer, Length.Millimetre(0.5m)), Through("picture.grow"));
        Assert.Equal(new GrowEffect(Layer, -Length.Millimetre(0.5m)), Through("picture.shrink"));
        Assert.Equal(new DistanceEffect(Layer, Length.Millimetre(1), false), Through("picture.distance"));
        Assert.Equal(new DistanceEffect(Layer, Length.Millimetre(1), true), Through("picture.distance", ("Side", new ChoiceSetting("outside"))));
        Assert.Equal(new InvertEffect(Layer), Through("colour.invert"));
        Assert.Equal(new ThresholdEffect(Layer, 0.5), Through("colour.threshold"));
        Assert.Equal(new LevelsEffect(Layer, 0, 1, 1), Through("colour.levels"));
        Assert.Equal(new CurvesEffect(Layer, 0, 0.25, 0), Through("colour.curves", ("Midtones", new NumberSetting(25))));
        Assert.Equal(new HueSaturationEffect(Layer, 90, -1, 0), Through("colour.hue-saturation", ("Hue", new NumberSetting(450)), ("Saturation", new NumberSetting(-300))));
        Assert.Equal(new GradientMapEffect(Layer, RgbColour.Black, new RgbColour(0x80, 0x80, 0x80), RgbColour.White), Through("colour.gradient-map"));
    }

    [Fact]
    public void A_grow_reaches_past_the_layer_by_its_amount_and_a_shrink_does_not()
    {
        Assert.Equal((2.0, 2.0, 2.0, 2.0), EffectMeasure.Reach(new GrowEffect(Layer, Pt(2))));
        Assert.Equal(default, EffectMeasure.Reach(new GrowEffect(Layer, Pt(-2))));
        Assert.Equal((3.0, 3.0, 3.0, 3.0), EffectMeasure.Reach(new DistanceEffect(Layer, Pt(3), true)));
    }

    private static Effect Generated(string kind, Card card, GlobalLight? light = null, params (string Name, LookValue Value)[] settings)
    {
        var node = new LookNode(NodeId.New(), kind, default, [.. settings.Select(s => new NodeSetting(s.Name, s.Value))]);
        var output = new LookNode(NodeId.New(), NodeCatalogue.LookOut, default);
        var look = new LookGraph([node, output], [new LookLink(node.Id, "Picture", output.Id, "Look")]);
        var context = new LookContext(card, Schema.Empty, v => v.ToString()!) { Light = light ?? GlobalLight.Default };
        var result = LookEngine.Evaluate(look, context);
        Assert.Empty(result.Problems);
        return result.Effect!;
    }

    [Fact]
    public void A_light_node_follows_the_project_light_unless_told_its_own()
    {
        var card = Card.Create(SetId.New());
        var light = new GlobalLight(45, 60);

        Assert.Equal(new LightEffect(EmptyPicture.Instance, RgbColour.White, 45, 60), Generated("picture.light", card, light));
        Assert.Equal(
            new LightEffect(EmptyPicture.Instance, RgbColour.White, 200, 90),
            Generated("picture.light", card, light, ("Project light", new YesNoSetting(false)), ("Angle", new NumberSetting(200)), ("Altitude", new NumberSetting(120))));
    }

    [Fact]
    public void Noise_is_laid_out_differently_on_each_card_unless_it_is_the_same_on_all()
    {
        var (a, b) = (Card.Create(SetId.New()), Card.Create(SetId.New()));
        NoiseEffect Of(Card card, bool perCard) => (NoiseEffect)Generated("picture.noise", card, null, ("Per card", new YesNoSetting(perCard)));

        Assert.Equal(Of(a, true), Of(a, true));
        Assert.NotEqual(Of(a, true).Seed, Of(b, true).Seed);
        Assert.Equal(Of(a, false), Of(b, false));
        Assert.Equal(new NoiseEffect(LookNoise.Value, Length.Millimetre(2), 1, Seeds.Of("", 0)), Of(a, false));
    }

    [Fact]
    public void Shape_nodes_build_an_outline_from_the_layers_own_and_a_fill_makes_it_a_picture()
    {
        var input = new LookNode(NodeId.New(), NodeCatalogue.LayerIn, default);
        var offset = new LookNode(NodeId.New(), "shape.offset", default);
        var round = new LookNode(NodeId.New(), "shape.round-corners", default, [new NodeSetting("Radius", new LengthSetting(-Length.Millimetre(1)))]);
        var combine = new LookNode(NodeId.New(), "shape.combine", default, [new NodeSetting("Mode", new ChoiceSetting("intersect"))]);
        var outline = new LookNode(NodeId.New(), "shape.outline", default);
        var fill = new LookNode(NodeId.New(), "shape.fill", default, [new NodeSetting("Opacity", new NumberSetting(40))]);
        var output = new LookNode(NodeId.New(), NodeCatalogue.LookOut, default);
        var look = new LookGraph([input, offset, round, combine, outline, fill, output],
        [
            new LookLink(input.Id, "Shape", offset.Id, "Shape"),
            new LookLink(offset.Id, "Shape", round.Id, "Shape"),
            new LookLink(round.Id, "Shape", combine.Id, "First"),
            new LookLink(input.Id, "Shape", combine.Id, "Second"),
            new LookLink(combine.Id, "Shape", outline.Id, "Shape"),
            new LookLink(outline.Id, "Shape", fill.Id, "Shape"),
            new LookLink(fill.Id, "Picture", output.Id, "Look"),
        ]);

        var result = LookEngine.Evaluate(look, new LookContext(Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!));

        Assert.Empty(result.Problems);
        var shape = new CombineShape(new RoundShape(new OffsetShape(LayerShape.Instance, Length.Millimetre(1)), Length.Zero), LayerShape.Instance, LookCombine.Intersect);
        Assert.Equal(new ShapeFillEffect(new OutlineShape(shape, Length.Millimetre(0.5m)), RgbColour.Black, 0.4), result.Effect);
        Assert.False(NodeCatalogue.CanConnect(look, new LookLink(input.Id, "Shape", output.Id, "Look")));
    }
}
