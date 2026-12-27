using Hammock.Tests.Shared;
using Hammock.Evaluation;
using Hammock.Model.Templates;

namespace Hammock.Rendering.Tests;

/// <summary>Reference cards rendered and compared with approved pictures (see <see cref="GoldenImage"/>).</summary>
public sealed class GoldenImageTests : IDisposable
{
    private const double Dpi = 150;

    private readonly ReferenceCards.Sources _sources = new();

    public void Dispose() => _sources.Dispose();

    private void Check(string name, Template template, string type = "Unit", bool withBleed = true)
    {
        var list = CardEvaluator.Evaluate(template, ReferenceCards.Card(type, 1));
        using var image = SkiaRenderer.Render(list, Dpi, withBleed, _sources);
        GoldenImage.Check(name, image);
    }

    [Fact]
    public void Shapes_gradients_colours_transforms_and_opacity() => Check("shapes", ReferenceCards.Shapes());

    [Fact]
    public void Shapes_cut_at_the_trim_edge() => Check("shapes-trimmed", ReferenceCards.Shapes(), withBleed: false);

    [Fact]
    public void Art_frames_pictures_placeholders_and_clipping() => Check("pictures", ReferenceCards.Pictures());

    [Fact]
    public void A_unit_card_with_no_rules_matching() => Check("variants-unit", ReferenceCards.Variants());

    [Fact]
    public void Looks_shadows_and_blurs() => Check("looks", ReferenceCards.Looks());

    public static TheoryData<string> NodeKinds => [.. ReferenceCards.PictureKinds()];

    [Theory]
    [MemberData(nameof(NodeKinds))]
    public void Each_node_draws_as_approved(string kind) =>
        Check($"node-{kind.Replace('.', '-')}", ReferenceCards.OneNode(kind), withBleed: false);

    public static TheoryData<string> Effects => [.. Evaluation.Looks.BuiltInRecipes.All.Select(r => r.Key)];

    [Theory]
    [MemberData(nameof(Effects))]
    public void Each_built_in_effect_draws_as_approved(string key) =>
        Check($"effect-{key}", ReferenceCards.OneEffect(key), withBleed: false);

    [Theory]
    [InlineData(Evaluation.Looks.BuiltInRecipes.FauxFoil, "Colours", "silver")]
    [InlineData(Evaluation.Looks.BuiltInRecipes.FauxFoil, "Colours", "rainbow")]
    [InlineData(Evaluation.Looks.BuiltInRecipes.BrushedMetal, "Brushing", "round")]
    public void The_other_choices_of_an_effect_draw_as_approved(string key, string setting, string choice) =>
        Check($"effect-{key}-{choice}", ReferenceCards.OneEffect(key, 11, (setting, new Model.Templates.TextSetting(choice))), withBleed: false);

    [Fact]
    public void Every_blend_mode_over_colour_and_paper_in_groups_and_with_a_look() => Check("blending", ReferenceCards.Blending());

    [Fact]
    public void Pixel_art_keeps_hard_edges_and_other_pictures_dont() => Check("pixel-art", ReferenceCards.PixelArt());

    [Fact]
    public void Every_pattern_noise_gradient_warp_and_streak() => Check("materials", ReferenceCards.Materials(), withBleed: false);

    [Fact]
    public void Shape_looks_mats_bands_and_rings() => Check("shape-looks", ReferenceCards.ShapeLooks());

    [Fact]
    public void A_spell_card_with_its_rules_applied() => Check("variants-spell", ReferenceCards.Variants(), "Spell");
}
