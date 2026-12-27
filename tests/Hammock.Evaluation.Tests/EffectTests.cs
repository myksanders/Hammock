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

    // Against a square layer 20 pt across, its corner at (10, 10).
    private static (double Left, double Top, double Right, double Bottom) Reach(Effect effect) =>
        EffectMeasure.Reach(effect, new LayerBoxes(new RectD(10, 10, 20, 20)));

    private static FillEffect Shadow(decimal x, decimal y, decimal radius) =>
        new FillEffect(new BlurEffect(new OffsetEffect(new AlphaEffect(Layer), Pt(x), Pt(y)), Pt(radius)), RgbColour.Black, 0.6);

    private static BlendEffect Over(Effect below, Effect above, double opacity = 1, LookBlend mode = LookBlend.Normal) => new(below, above, mode, opacity);

    [Fact]
    public void A_shadow_reaches_as_far_as_its_offset_and_one_and_a_half_blur_radii()
    {
        var reach = Reach(Over(Shadow(4, -2, 2), Layer));

        Assert.Equal((3.0, 5.0, 7.0, 3.0), reach);
    }

    [Fact]
    public void The_layer_alone_reaches_nowhere_past_itself() => Assert.Equal(default, Reach(Layer));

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
    public void What_is_laid_onto_the_layer_goes_over_it_cut_to_it_in_its_own_colour()
    {
        var stripes = new PatternEffect(LookPattern.Lines, Pt(2), 0, 0.5, false);
        var ink = new FillEffect(stripes, RgbColour.White, 1);

        var parts = EffectParts.Of(new CompositeEffect(ink, Layer, LookComposite.Onto));

        Assert.True(parts.Layer);
        Assert.Equal([ink with { Picture = new CompositeEffect(stripes, Layer, LookComposite.Inside) }], parts.Over);
        Assert.Equal(default, Reach(new CompositeEffect(ink, Layer, LookComposite.Onto)));
        Assert.False(EffectMeasure.IsEndless(new CompositeEffect(ink, Layer, LookComposite.Onto)));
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
    public void Many_points_are_shown_by_smaller_marks()
    {
        static double Size(int count)
        {
            var points = new VariedPoints(new ScatterPoints(LayerShape.Instance, count, Length.Zero, 1), LookVary.ByChance, new FromTo(1, 1), new FromTo(0, 0), new FromTo(0, 0), 1);
            var shown = Assert.IsType<ShapeFillEffect>(Assert.IsType<BlendEffect>(FlowPictures.Of(new PointsFlow(points), RgbColour.Black)).Above);
            return Assert.IsType<CopiesShape>(shown.Shape).Shape is TransformShape t ? t.Across : 1;
        }

        Assert.Equal(1, Size(40));
        Assert.Equal(0.5, Size(240), 6);
        Assert.Equal(0.25, Size(2000), 6);
    }

    private static Effect ThroughRecipe(string key, GlobalLight? light = null, params (string Name, LookValue Value)[] settings) =>
        ResultOf(key, light, settings).Effect!;

    private static LookResult ResultOf(string key, GlobalLight? light = null, params (string Name, LookValue Value)[] settings)
    {
        var recipe = BuiltInRecipes.All.Single(r => r.Key == key).Recipe;
        var group = recipe.AsGroup(default);
        group = group with { Settings = [.. group.Settings.Where(s => settings.All(o => o.Name != s.Name)), .. settings.Select(s => new NodeSetting(s.Name, s.Value))] };
        var (input, output) = (new LookNode(NodeId.New(), NodeCatalogue.LayerIn, default), new LookNode(NodeId.New(), NodeCatalogue.LookOut, default));
        var takesShape = recipe.Graph.Ports.Any(p => p is { Direction: PortDirection.Input, Type: PortType.Shape });
        var look = new LookGraph([input, group, output],
        [
            new LookLink(input.Id, "Picture", group.Id, "Picture"), new LookLink(group.Id, "Picture", output.Id, "Look"),
            .. takesShape ? [new LookLink(input.Id, "Shape", group.Id, "Shape")] : Array.Empty<LookLink>(),
            .. Enum.GetNames<Finish>().Where(f => recipe.Graph.Ports.Any(p => p.Direction == PortDirection.Output && p.Name == f)).Select(f => new LookLink(group.Id, f, output.Id, f)),
        ]);
        var context = new LookContext(Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!) { Light = light ?? GlobalLight.Default };
        var result = LookEngine.Evaluate(look, context);
        Assert.Empty(result.Problems);
        return result;
    }

    [Fact]
    public void Every_built_in_effect_is_a_sound_recipe_that_changes_the_layer_with_its_own_settings()
    {
        foreach (var (key, recipe) in BuiltInRecipes.All)
        {
            Assert.Empty(recipe.Problems());
            Assert.Equal(
                recipe.Graph.Ports.Where(p => p.Direction == PortDirection.Input && p.Type is not (PortType.Picture or PortType.Shape)).Select(p => p.Name),
                recipe.Settings.Select(s => s.Name));
            var result = ResultOf(key);
            Assert.True(result is { Effect: not null } or { Height: not null }, $"{key} does nothing.");
        }
    }

    [Fact]
    public void Every_setting_of_a_built_in_effect_changes_what_it_does()
    {
        var light = new GlobalLight(45, 60);
        foreach (var (key, recipe) in BuiltInRecipes.All)
        {
            // The random things each card has its own of start from the card, which is another one each time here.
            var perCard = recipe.Settings.Any(s => s.Name == "Per card") ? [("Per card", new YesNoSetting(false))] : Array.Empty<(string, LookValue)>();
            var ownLight = recipe.Settings.Any(s => s.Name == "Project light") ? [("Project light", new YesNoSetting(false))] : Array.Empty<(string, LookValue)>();
            foreach (var (name, value) in recipe.Settings)
            {
                (string, LookValue)[] others = [.. perCard.Concat(ownLight).Where(o => o.Item1 != name)];
                var words = ChoiceWords.Of(recipe.AsGroup(default), name);
                LookValue other = value switch
                {
                    NumberSetting n => new NumberSetting(n.Number >= 100 ? n.Number - 7 : n.Number + 7),
                    LengthSetting l => new LengthSetting(l.Length + Length.Millimetre(0.1m)),
                    ColourSetting => new ColourSetting(new RgbColour(1, 2, 3)),
                    YesNoSetting b => new YesNoSetting(!b.Value),
                    TextSetting t => new TextSetting(words.First(w => w != t.Text)),
                    ColoursSetting => new ColoursSetting([new PlacedColour(0, new RgbColour(1, 2, 3))]),
                    _ => throw new InvalidOperationException($"{key} has a {name} that can't be tried."),
                };
                if (value is TextSetting text)
                {
                    Assert.Contains(text.Text, words);
                }

                Assert.True(ResultOf(key, light, [.. others, (name, other)]) != ResultOf(key, light, [.. others, (name, value)]), $"{key}: {name} changes nothing.");
            }
        }
    }

    [Fact]
    public void A_setting_that_chooses_knows_its_words()
    {
        var foil = BuiltInRecipes.All.Single(r => r.Key == BuiltInRecipes.FauxFoil).Recipe.AsGroup(default);

        Assert.Equal(["gold", "silver", "rainbow"], ChoiceWords.Of(foil, "Colours"));
        Assert.Empty(ChoiceWords.Of(foil, "Shift"));

        // As a group within a group passes its words out.
        var (input, output) = (new LookNode(NodeId.New(), LookGraph.GroupInputKind, default), new LookNode(NodeId.New(), LookGraph.GroupOutputKind, default));
        var outer = new LookGraph([input, foil, output], [new LookLink(input.Id, "Which", foil.Id, "Colours"), new LookLink(foil.Id, "Picture", output.Id, "Picture")])
        {
            Ports = [new GroupPort("Which", PortType.Text, PortDirection.Input), new GroupPort("Picture", PortType.Picture, PortDirection.Output)],
        };
        Assert.Equal(["gold", "silver", "rainbow"], ChoiceWords.Of(new LookNode(NodeId.New(), LookGraph.GroupKind, default) { Inner = outer }, "Which"));
    }

    [Fact]
    public void The_built_in_drop_shadow_falls_away_from_the_project_light_and_prints_under_the_layer()
    {
        var parts = EffectParts.Of(ThroughRecipe(BuiltInRecipes.DropShadow, new GlobalLight(90, 30)));

        Assert.True(parts.Layer);
        var fill = Assert.IsType<FillEffect>(Assert.Single(parts.Under));
        Assert.Equal(0.75, fill.Opacity, 6);
        var moved = Assert.IsType<OffsetEffect>(fill.Picture);
        Assert.Equal(0, moved.X.Points, 3);
        Assert.Equal(Length.Millimetre(0.7m).Points, moved.Y.Points, 3); // A light straight above casts the shadow straight down.
        var blur = Assert.IsType<BlurEffect>(moved.Picture);
        Assert.Equal(Length.Millimetre(0.8m).Points, blur.Radius.Points, 3);
        Assert.Equal(Length.Zero, Assert.IsType<GrowEffect>(blur.Picture).Amount);
    }

    [Fact]
    public void A_shadows_spread_grows_its_edge_by_that_share_of_the_size_and_blurs_by_the_rest()
    {
        var fill = (FillEffect)EffectParts.Of(ThroughRecipe(BuiltInRecipes.OuterGlow, null, ("Spread", new NumberSetting(25)), ("Size", new LengthSetting(Length.Point(8))))).Under[0];

        var blur = Assert.IsType<BlurEffect>(fill.Picture);
        Assert.Equal(6, blur.Radius.Points, 3);
        Assert.Equal(2, Assert.IsType<GrowEffect>(blur.Picture).Amount.Points, 3);
        Assert.Equal(new RgbColour(0xFF, 0xFF, 0xBE), fill.Colour);
    }

    [Fact]
    public void The_built_in_bevel_lights_its_highlights_and_shadows_from_the_project_light()
    {
        var bevel = Assert.IsType<BlendEffect>(ThroughRecipe(BuiltInRecipes.Bevel, new GlobalLight(45, 60)));

        Assert.Equal(LookBlend.Multiply, bevel.Mode);
        var shadows = Assert.IsType<LightEffect>(Assert.IsType<OpacityEffect>(bevel.Above).Picture);
        Assert.Equal((45.0, 60.0, LightPart.Shadows), (shadows.Angle, shadows.Altitude, shadows.Part));
        var lit = Assert.IsType<BlendEffect>(bevel.Below);
        Assert.Equal(LookBlend.Screen, lit.Mode);
        Assert.Equal(LightPart.Highlights, Assert.IsType<LightEffect>(Assert.IsType<OpacityEffect>(lit.Above).Picture).Part);
        var normals = Assert.IsType<HeightNormalEffect>(shadows.Normals);
        Assert.Equal(Length.Millimetre(1).Points, normals.Depth.Points, 3); // Depth 100 % of the 1 mm size.
    }

    [Fact]
    public void A_built_in_effect_with_its_own_light_uses_its_own_angle()
    {
        var parts = EffectParts.Of(ThroughRecipe(BuiltInRecipes.DropShadow, null, ("Project light", new YesNoSetting(false)), ("Angle", new NumberSetting(0))));

        var moved = Assert.IsType<OffsetEffect>(((FillEffect)parts.Under[0]).Picture);
        Assert.Equal(-Length.Millimetre(0.7m).Points, moved.X.Points, 3); // A light on the right casts the shadow left.
        Assert.Equal(0, moved.Y.Points, 3);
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
        Assert.Equal(new DistanceEffect(Layer, Length.Millimetre(1), LookSide.Inside), Through("picture.distance"));
        Assert.Equal(new DistanceEffect(Layer, Length.Millimetre(1), LookSide.Outside), Through("picture.distance", ("Side", new ChoiceSetting("outside"))));
        Assert.Equal(new InvertEffect(Layer), Through("colour.invert"));
        Assert.Equal(new ThresholdEffect(Layer, 0.5), Through("colour.threshold"));
        Assert.Equal(new LevelsEffect(Layer, 0, 1, 1), Through("colour.levels"));
        Assert.Equal(new CurvesEffect(Layer, 0, 0.25, 0), Through("colour.curves", ("Midtones", new NumberSetting(25))));
        Assert.Equal(new HueSaturationEffect(Layer, 90, -1, 0), Through("colour.hue-saturation", ("Hue", new NumberSetting(450)), ("Saturation", new NumberSetting(-300))));
        Assert.Equal(new GradientMapEffect(Layer, RgbColour.Black, new RgbColour(0x80, 0x80, 0x80), RgbColour.White), Through("colour.gradient-map"));
        Assert.Equal(new DistanceEffect(Layer, Length.Millimetre(1), LookSide.Across), Through("picture.distance", ("Side", new ChoiceSetting("across"))));
    }

    [Fact]
    public void Solid_colour_and_gradient_make_pictures_of_their_own()
    {
        var card = Card.Create(SetId.New());

        Assert.Equal(new SolidEffect(RgbColour.White), Generated("picture.solid", card, null, ("Colour", new ColourSetting(RgbColour.White))));
        Assert.Equal(new GradientEffect(RgbColour.Black, RgbColour.White, 90, LookGradient.Linear), Generated("picture.gradient", card));
        Assert.Equal(new GradientEffect(RgbColour.Black, RgbColour.White, 10, LookGradient.Radial), Generated("picture.gradient", card, null, ("Angle", new NumberSetting(370)), ("Style", new ChoiceSetting("radial"))));
        Assert.Equal(new LightEffect(EmptyPicture.Instance, RgbColour.White, 120, 30, LightPart.Highlights), Generated("picture.light", card, null, ("Part", new ChoiceSetting("highlights"))));
    }

    [Fact]
    public void Direction_moves_away_from_the_project_light_unless_told_its_own_angle()
    {
        double Of(string output, params (string Name, LookValue Value)[] settings) => ((LengthFlow)Value(NodeCatalogue.Direction, output, settings)).Length.Points;
        var mm = Length.Millimetre(1).Points;

        Assert.Equal(mm / 2, Of("X"), 3); // The usual light, 120°: up and to the left, so down and to the right.
        Assert.Equal(mm * Math.Sqrt(3) / 2, Of("Y"), 3);
        Assert.Equal(-2 * mm, Of("X", ("Project light", new YesNoSetting(false)), ("Angle", new NumberSetting(0)), ("Distance", new LengthSetting(Length.Millimetre(2)))), 3);
        Assert.Equal(0, Of("Y", ("Project light", new YesNoSetting(false)), ("Angle", new NumberSetting(0))), 3);
    }

    [Fact]
    public void Scale_length_gives_a_share_of_a_length()
    {
        Assert.Equal(
            Length.Millimetre(0.5m).Points,
            ((LengthFlow)Value("value.scale-length", "Length", ("Length", new LengthSetting(Length.Millimetre(2))), ("Percent", new NumberSetting(25)))).Length.Points,
            3);
    }

    [Fact]
    public void A_grow_reaches_past_the_layer_by_its_amount_and_a_shrink_does_not()
    {
        Assert.Equal((2.0, 2.0, 2.0, 2.0), Reach(new GrowEffect(Layer, Pt(2))));
        Assert.Equal(default, Reach(new GrowEffect(Layer, Pt(-2))));
        Assert.Equal((3.0, 3.0, 3.0, 3.0), Reach(new DistanceEffect(Layer, Pt(3), LookSide.Outside)));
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

    [Fact]
    public void What_moves_a_pictures_points_reaches_as_far_as_it_moves_them()
    {
        static void Close((double Left, double Top, double Right, double Bottom) expected, Effect effect)
        {
            var reach = Reach(effect);
            Assert.Equal(expected.Left, reach.Left, 6);
            Assert.Equal(expected.Top, reach.Top, 6);
            Assert.Equal(expected.Right, reach.Right, 6);
            Assert.Equal(expected.Bottom, reach.Bottom, 6);
        }

        var noise = new NoiseEffect(LookNoise.Value, Pt(2), 1, 1);
        Close((3, 3, 3, 3), new WarpEffect(Layer, noise, Pt(3), LookWarp.BothWays, 0));
        Close((10, 10, 10, 10), new TransformEffect(Layer, 2, 2, 0, false, false, LookPivot.Middle));
        Close((0, 0, 20, 20), new TransformEffect(Layer, 2, 2, 0, false, false, LookPivot.TopLeft));
        Close((0, 0, 0, 0), new TransformEffect(Layer, 0.5, 0.5, 0, true, false, LookPivot.Middle));
        Close((20, 0, 0, 0), new TransformEffect(Layer, 1, 1, 0, true, false, LookPivot.TopLeft));
        var corner = (10 * Math.Sqrt(2)) - 10;
        Close((corner, corner, corner, corner), new TransformEffect(Layer, 1, 1, 45, false, false, LookPivot.Middle));
        Close((4, 0, 4, 0), new StreakBlurEffect(Layer, Pt(8), LookStreak.AlongAngle, 0));
        Close((0, 4, 0, 4), new StreakBlurEffect(Layer, Pt(8), LookStreak.AlongAngle, 90));
        Assert.True(Reach(new StreakBlurEffect(Layer, Pt(8), LookStreak.OutFromMiddle, 0)).Left > 4);
        Close((0, 0, 0, 0), new WarpEffect(noise, noise, Pt(3), LookWarp.BothWays, 0)); // Noise has no edge to push out.
    }

    [Fact]
    public void Only_what_covers_the_card_has_no_end()
    {
        Effect noise = new NoiseEffect(LookNoise.Fibres, Pt(2), 1, 1), paper = new AssetEffect("paper.png", new PictureLay(LookFit.Tile, Pt(9), 0, Length.Zero, Length.Zero));
        Assert.All(
            [noise, paper, new GradientMapEffect(noise, RgbColour.Black, RgbColour.Black, RgbColour.White), Over(Layer, noise), new MaskEffect(noise, Layer, false, true)],
            e => Assert.True(EffectMeasure.IsEndless(e)));
        Assert.All(
            [Layer, new MaskEffect(noise, Layer, false, false), new WarpEffect(Layer, noise, Pt(1), LookWarp.BothWays, 0), new CompositeEffect(noise, Layer, LookComposite.Inside)],
            e => Assert.False(EffectMeasure.IsEndless(e)));

        // Noise kept only where a wider layer covers it goes as far as that.
        Assert.Equal((2.0, 2.0, 2.0, 2.0), Reach(new MaskEffect(noise, new GrowEffect(Layer, Pt(2)), false, false)));
    }

    [Fact]
    public void The_material_nodes_give_their_effects_with_their_own_defaults()
    {
        var card = Card.Create(SetId.New());
        var mm = Length.Millimetre(1);

        Assert.Equal(new WarpEffect(Layer, EmptyPicture.Instance, mm, LookWarp.BothWays, 0), Through("picture.warp"));
        Assert.Equal(new TransformEffect(Layer, 1, 1, 0, false, false, LookPivot.Middle), Through("picture.transform"));
        Assert.Equal(
            new TransformEffect(Layer, 0.5, 1, 30, true, true, LookPivot.BottomRight),
            Through("picture.transform", ("Scale across", new NumberSetting(50)), ("Turn", new NumberSetting(390)), ("Mirror", new ChoiceSetting("both")), ("About", new ChoiceSetting("bottom-right"))));
        Assert.Equal(new StreakBlurEffect(Layer, Length.Millimetre(3), LookStreak.AroundMiddle, 0), Through("picture.streak-blur", ("Way", new ChoiceSetting("around-middle"))));
        Assert.Equal(new PatternEffect(LookPattern.Lines, Length.Millimetre(1.5m), 45, 0.5, false), Generated("picture.pattern", card));
        Assert.Equal(new ArtEffect(card.Id, new PictureLay(LookFit.Cover, Length.Zero, 0, Length.Zero, Length.Zero)), Generated("picture.art", card));
        Assert.Equal(
            new AssetEffect("paper.png", new PictureLay(LookFit.Tile, Length.Millimetre(20), 0, Length.Zero, Length.Zero)),
            Generated("picture.file", card, null, ("File", new AssetSetting("paper.png")), ("Fit", new ChoiceSetting("tile"))));
        ValueList<PlacedColour> row = [new PlacedColour(0.3, RgbColour.White)];
        Assert.Equal(
            new GradientEffect(RgbColour.Black, RgbColour.White, 90, LookGradient.Diamond) { Between = row, Repeat = 3, Shift = 0.75 },
            Generated("picture.gradient", card, null, ("Style", new ChoiceSetting("diamond")), (NodeCatalogue.MoreColours, new ColoursSetting(row)), ("Repeat", new NumberSetting(3)), ("Shift", new NumberSetting(-25))));
    }

    [Fact]
    public void A_picture_file_says_when_it_has_no_picture_or_the_project_lost_it()
    {
        LookResult Of(Func<string, bool>? has, params NodeSetting[] settings)
        {
            var (node, output) = (new LookNode(NodeId.New(), "picture.file", default, [.. settings]), new LookNode(NodeId.New(), NodeCatalogue.LookOut, default));
            var look = new LookGraph([node, output], [new LookLink(node.Id, "Picture", output.Id, "Look")]);
            return LookEngine.Evaluate(look, new LookContext(Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!) { HasPicture = has });
        }

        var paper = new NodeSetting("File", new AssetSetting("paper.png"));
        Assert.Equal(LookProblemKind.NoPicture, Assert.Single(Of(null).Problems).Kind);
        Assert.Equal(LookProblemKind.PictureMissing, Assert.Single(Of(_ => false, paper).Problems).Kind);
        Assert.Empty(Of(_ => true, paper).Problems);
        Assert.Empty(Of(null, paper).Problems); // Nobody asks when drawing: a picture that isn't there draws nothing.
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(5.5, 50)]
    [InlineData(10, 100)]
    [InlineData(20, 100)]
    [InlineData(-3, 0)]
    public void Map_range_turns_a_number_from_one_range_into_another_and_stays_within_it(decimal number, double expected) =>
        Assert.Equal(expected, ((NumberFlow)Value("value.map-range", "Number", ("Number", new NumberSetting(number)), ("From low", new NumberSetting(1)))).Number, 6);

    [Fact]
    public void Map_range_goes_past_its_ends_when_told_and_has_no_answer_for_an_empty_range()
    {
        Assert.Equal(-50, ((NumberFlow)Value("value.map-range", "Number", ("Number", new NumberSetting(15)), ("To low", new NumberSetting(100)), ("To high", new NumberSetting(0)), ("Stay within", new YesNoSetting(false)))).Number, 6);
        Assert.Equal(LookProblemKind.NoAnswer, Assert.Single(Give("value.map-range", "Number", null, ("From high", new NumberSetting(0))).Problems).Kind);
    }

    // What one node's output gives for a card, read off a wire into a node that takes that type.
    private static (Flow? Value, ValueList<LookProblem> Problems) Give(string kind, string output, Card? card = null, params (string Name, LookValue Value)[] settings)
    {
        var node = new LookNode(NodeId.New(), kind, default, [.. settings.Select(s => new NodeSetting(s.Name, s.Value))]);
        var type = NodeCatalogue.Find(kind)!.Output(output)!.Type;
        var into = new LookNode(NodeId.New(), $"logic.switch-{type.ToString().ToLowerInvariant()}", default);
        var link = new LookLink(node.Id, output, into.Id, "Then");
        if (type == PortType.YesNo)
        {
            (into, link) = (into with { Kind = "logic.switch-number" }, link with { Input = "If" });
        }

        var look = new LookGraph([node, into], [link]);
        var (values, problems) = LookEngine.WireValues(look, [], new LookContext(card ?? Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!));
        return (values.GetValueOrDefault(link), problems);
    }

    private static Flow Value(string kind, string output, params (string Name, LookValue Value)[] settings)
    {
        var (value, problems) = Give(kind, output, null, settings);
        Assert.Empty(problems);
        return value!;
    }

    [Fact]
    public void Constants_give_what_they_are_set_to()
    {
        Assert.Equal(new TextFlow("Fire"), Value("value.text", "Text", ("Text", new TextSetting("Fire"))));
        Assert.Equal(new YesNoFlow(true), Value("value.yes-no", "Yes/No"));
    }

    [Theory]
    [InlineData("equal", 3, 3, true)]
    [InlineData("not-equal", 3, 3, false)]
    [InlineData("less", 2, 3, true)]
    [InlineData("at-most", 3, 3, true)]
    [InlineData("more", 3, 3, false)]
    [InlineData("at-least", 4, 3, true)]
    public void Compare_tests_two_numbers(string test, double a, double b, bool expected) =>
        Assert.Equal(new YesNoFlow(expected), Value("logic.compare", "Yes/No", ("A", new NumberSetting((decimal)a)), ("B", new NumberSetting((decimal)b)), ("Test", new ChoiceSetting(test))));

    [Theory]
    [InlineData("equal", " fire ", "Fire", true)]
    [InlineData("not-equal", "Fire", "Water", true)]
    [InlineData("contains", "Fire Mage", "MAGE", true)]
    [InlineData("starts-with", "Fire Mage", "mage", false)]
    public void Compare_text_ignores_capitals_and_spaces_at_the_ends(string test, string a, string b, bool expected) =>
        Assert.Equal(new YesNoFlow(expected), Value("logic.compare-text", "Yes/No", ("A", new TextSetting(a)), ("B", new TextSetting(b)), ("Test", new ChoiceSetting(test))));

    [Fact]
    public void A_switch_gives_then_or_else_by_its_yes_or_no()
    {
        Assert.Equal(new NumberFlow(1), Value("logic.switch-number", "Result", ("Then", new NumberSetting(1)), ("Else", new NumberSetting(2))));
        Assert.Equal(new ColourFlow(RgbColour.White), Value("logic.switch-colour", "Result", ("If", new YesNoSetting(false)), ("Else", new ColourSetting(RgbColour.White))));
    }

    [Fact]
    public void Choose_gives_the_value_whose_when_matches_the_key_or_otherwise()
    {
        (string, LookValue)[] cases =
        [
            ("When 1", new TextSetting("Fire")), ("Value 1", new ColourSetting(new RgbColour(200, 0, 0))),
            ("When 2", new TextSetting("Water")), ("Value 2", new ColourSetting(new RgbColour(0, 0, 200))),
            ("Otherwise", new ColourSetting(RgbColour.White)),
        ];
        Assert.Equal(new ColourFlow(new RgbColour(0, 0, 200)), Value("logic.choose-colour", "Result", [("Key", new TextSetting("water ")), .. cases]));
        Assert.Equal(new ColourFlow(RgbColour.White), Value("logic.choose-colour", "Result", [("Key", new TextSetting("Earth")), .. cases]));
        Assert.Equal(new ColourFlow(RgbColour.White), Value("logic.choose-colour", "Result", [("Key", new TextSetting("")), .. cases]));
    }

    [Fact]
    public void Mix_colours_mixes_two_of_a_kind_and_refuses_rgb_with_cmyk()
    {
        Assert.Equal(new ColourFlow(new RgbColour(128, 128, 128)), Value("value.mix-colours", "Colour"));
        Assert.Equal(
            new ColourFlow(new CmykColour(25, 0, 75, 0)),
            Value("value.mix-colours", "Colour", ("A", new ColourSetting(new CmykColour(0, 0, 100, 0))), ("B", new ColourSetting(new CmykColour(100, 0, 0, 0))), ("Amount", new NumberSetting(25))));

        var (value, problems) = Give("value.mix-colours", "Colour", null, ("B", new ColourSetting(new CmykColour(100, 0, 0, 0))));
        Assert.Contains(problems, p => p.Kind == LookProblemKind.MixedColourKinds);
        Assert.Null(value); // nothing to pass through: the input's own value is used
    }

    // --- Points and rows of colours (ADR 0061) ---

    private static (LookPoints Points, ValueList<LookProblem> Problems) Placed(string kind, params (string Name, LookValue Value)[] settings)
    {
        var (value, problems) = Give(kind, "Points", null, settings);
        return (Assert.IsType<PointsFlow>(value).Points, problems);
    }

    [Fact]
    public void A_count_is_the_nearest_whole_number_and_never_more_than_the_most()
    {
        Assert.Equal(7, Assert.IsType<CirclePoints>(Placed("points.circle", ("Count", new NumberSetting(6.6m))).Points).Count);
        Assert.Equal(0, Assert.IsType<CirclePoints>(Placed("points.circle", ("Count", new NumberSetting(-3))).Points).Count);
        var (many, problems) = Placed("points.circle", ("Count", new NumberSetting(1000000000)));
        Assert.Equal(LookPoints.Most, Assert.IsType<CirclePoints>(many).Count);
        Assert.Contains(problems, p => p.Kind == LookProblemKind.TooManyPoints);
        Assert.Contains(Placed("points.grid", ("Across", new NumberSetting(100)), ("Down", new NumberSetting(100))).Problems, p => p.Kind == LookProblemKind.TooManyPoints);
        Assert.Empty(Placed("points.grid", ("Across", new NumberSetting(40)), ("Down", new NumberSetting(50))).Problems);
    }

    [Fact]
    public void Points_by_chance_differ_by_seed_and_varied_in_order_have_no_chance_in_them()
    {
        uint Of(double seed) => Assert.IsType<ScatterPoints>(Placed("points.scatter", ("Seed", new NumberSetting((decimal)seed)), ("Per card", new YesNoSetting(false))).Points).Seed;
        Assert.Equal(Of(1), Of(1));
        Assert.NotEqual(Of(1), Of(2));
        Assert.Equal(0u, Assert.IsType<VariedPoints>(Placed("points.vary", ("Vary", new ChoiceSetting("in-order")), ("Seed", new NumberSetting(4))).Points).Seed);
    }

    [Fact]
    public void Blending_ink_with_a_screen_colour_along_a_row_says_so()
    {
        PlacedColour red = new(0, new RgbColour(200, 0, 0)), ink = new(1, new CmykColour(100, 0, 0, 0)), white = new(1, RgbColour.White);
        ValueList<LookProblem> Problems(string way, params PlacedColour[] row) =>
            Give("shape.fill-copies", "Picture", null, ("Colours", new ColoursSetting([.. row])), ("Colour by", new ChoiceSetting(way))).Problems;
        Assert.Contains(Problems("blended", red, ink), p => p.Kind == LookProblemKind.MixedColourKinds);
        Assert.DoesNotContain(Problems("in-turn", red, ink), p => p.Kind == LookProblemKind.MixedColourKinds);
        Assert.DoesNotContain(Problems("blended", red, white), p => p.Kind == LookProblemKind.MixedColourKinds);
    }

    [Fact]
    public void Along_a_row_of_colours_each_place_is_mixed_from_those_beside_it()
    {
        ValueList<PlacedColour> row = [new(0.2, new RgbColour(100, 0, 0)), new(0.6, new RgbColour(0, 0, 100)), new(0.8, new CmykColour(0, 100, 0, 0))];
        Assert.Equal(new RgbColour(100, 0, 0), ColourMix.Along(row, 0));
        Assert.Equal(new RgbColour(50, 0, 50), ColourMix.Along(row, 0.4));
        Assert.Equal(new RgbColour(0, 0, 100), ColourMix.Along(row, 0.65));
        Assert.Equal(new CmykColour(0, 100, 0, 0), ColourMix.Along(row, 1));
    }

    [Fact]
    public void A_picture_that_steers_points_is_one_the_look_is_made_of()
    {
        var by = new FillEffect(Layer, RgbColour.White, 1);
        var points = new VariedPoints(new CirclePoints(3, Pt(5), 90, 360, false), LookVary.ByBrightness, new(0, 1), new(0, 0), new(0, 0), 0) { By = by };
        LookShape copies = new RoughShape(new CopiesShape(MarkShape.Instance, points), Pt(1), Pt(2), false, 0);
        Assert.Contains(by, EffectTree.All(new ShapeFillEffect(copies, RgbColour.Black, 1)));
        Assert.Contains(by, EffectTree.All(new FillCopiesEffect(MarkShape.Instance, points, [], LookColouring.InTurn, 1, 0)));
        Assert.Contains(by, EffectTree.All(new PictureCopiesEffect(Layer, points)));
        Assert.True(EffectMeasure.IsEndless(by) || !EffectMeasure.IsEndless(new PictureCopiesEffect(by, points)));
    }

    [Fact]
    public void Random_is_the_same_each_time_for_a_card_differs_between_cards_and_stays_in_its_range()
    {
        var cards = Enumerable.Range(0, 50).Select(_ => Card.Create(SetId.New())).ToList();
        double Of(Card card) => ((NumberFlow)Give("value.random", "Number", card, ("Minimum", new NumberSetting(10)), ("Maximum", new NumberSetting(20))).Value!).Number;

        Assert.Equal(Of(cards[0]), Of(cards[0]));
        Assert.All(cards, c => Assert.InRange(Of(c), 10, 20));
        Assert.True(cards.Select(Of).Distinct().Count() > 40);
    }
}
