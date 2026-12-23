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
}
