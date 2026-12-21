using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Templates;

public sealed class TemplateValidatorTests
{
    private static readonly Length Ten = Length.Millimetre(10);

    private readonly Sample _s = new();
    private readonly TemplateSample _t;

    public TemplateValidatorTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
    }

    private Project Valid => _s.Document.Current;

    private List<string> Check(Template template) =>
        ProjectValidator.Validate(Valid with { Templates = Valid.Templates.SetItem(template.Id, template) });

    private List<string> CheckLayer(Layer layer) => Check(_t.Template.AddLayer(layer));

    private List<string> CheckChange(LayerChange change) =>
        Check(_t.Template with { Rules = [new VariantRule(Condition.Always, [change])] });

    private List<string> CheckClause(Clause clause) =>
        Check(_t.Template with { Rules = [new VariantRule(Condition.Where(clause), [])] });

    private static RectangleLayer Box(Paint? fill = null, Stroke? stroke = null) =>
        RectangleLayer.Create("Box", Length.Zero, Length.Zero, Ten, Ten, fill, stroke);

    [Fact]
    public void The_sample_template_follows_every_rule() => Assert.Empty(ProjectValidator.Validate(Valid));

    [Fact]
    public void Template_names_are_required_and_unique_ignoring_capitals()
    {
        Assert.NotEmpty(Check(_t.Template with { Name = " " }));
        var copy = Template.Create("UNIT FRAME", PhysicalSize.Cards.Poker);
        Assert.Single(Check(copy));
    }

    [Fact]
    public void Bleed_and_safe_margin_cannot_be_negative()
    {
        Assert.NotEmpty(Check(_t.Template with { Bleed = -Ten }));
        Assert.NotEmpty(Check(_t.Template with { SafeMargin = -Ten }));
    }

    [Fact]
    public void Layer_ids_are_unique_within_a_template()
    {
        var twin = _t.Background with { Name = "Twin" };

        Assert.NotEmpty(Check(_t.Template with { Layers = _t.Template.Layers.Add(twin) }));
    }

    [Fact]
    public void Layers_need_a_name_an_opacity_from_0_to_1_and_a_usable_transform()
    {
        Assert.NotEmpty(CheckLayer(Box() with { Name = "" }));
        Assert.NotEmpty(CheckLayer(Box() with { Opacity = 1.5 }));
        Assert.NotEmpty(CheckLayer(Box() with { Opacity = -0.1 }));
        Assert.NotEmpty(CheckLayer(Box() with { Transform = Transform.Identity with { ScaleX = 0 } }));
    }

    [Fact]
    public void Shapes_need_a_positive_size_and_a_sensible_stroke()
    {
        Assert.NotEmpty(CheckLayer(Box() with { Width = Length.Zero }));
        Assert.NotEmpty(CheckLayer(Box() with { CornerRadius = -Ten }));
        Assert.NotEmpty(CheckLayer(EllipseLayer.Create("E", Length.Zero, Length.Zero, Ten, -Ten)));
        Assert.NotEmpty(CheckLayer(Box(stroke: Stroke.Solid(RgbColour.Black, -Ten))));
        Assert.NotEmpty(CheckLayer(Box(stroke: Stroke.Solid(RgbColour.Black, Ten) with { Dashes = [Length.Zero] })));
        Assert.Empty(CheckLayer(Box(stroke: Stroke.Solid(RgbColour.Black, Length.Zero))));
    }

    [Fact]
    public void Gradients_need_two_ordered_stops_and_a_real_extent()
    {
        GradientStop Stop(double offset, double opacity = 1) => new(offset, RgbColour.Black, opacity);
        var (a, b) = (LengthPoint.Origin, LengthPoint.Mm(10, 0));

        Assert.Empty(CheckLayer(Box(new LinearGradient(a, b, [Stop(0), Stop(1)]))));
        Assert.NotEmpty(CheckLayer(Box(new LinearGradient(a, b, [Stop(0)]))));
        Assert.NotEmpty(CheckLayer(Box(new LinearGradient(a, b, [Stop(1), Stop(0)]))));
        Assert.NotEmpty(CheckLayer(Box(new LinearGradient(a, b, [Stop(0), Stop(1.5)]))));
        Assert.NotEmpty(CheckLayer(Box(new LinearGradient(a, b, [Stop(0), Stop(1, opacity: 2)]))));
        Assert.NotEmpty(CheckLayer(Box(new LinearGradient(a, a, [Stop(0), Stop(1)]))));
        Assert.NotEmpty(CheckLayer(Box(new RadialGradient(a, Length.Zero, [Stop(0), Stop(1)]))));
    }

    [Fact]
    public void Cmyk_inks_run_from_0_to_100()
    {
        Assert.Empty(CheckLayer(Box(new SolidPaint(new CmykColour(0, 100, 50.5m, 0)))));
        Assert.NotEmpty(CheckLayer(Box(new SolidPaint(new CmykColour(0, 101, 0, 0)))));
        Assert.NotEmpty(CheckLayer(Box(new SolidPaint(new CmykColour(-1, 0, 0, 0)))));
    }

    [Fact]
    public void A_clipping_group_must_start_with_the_shape_it_clips_to()
    {
        var text = TextLayer.Create("T", Length.Zero, Length.Zero, Ten, Ten, [new LiteralText("x")]);

        Assert.Empty(CheckLayer(GroupLayer.Create("Clip", Box(), text) with { Clips = true }));
        Assert.NotEmpty(CheckLayer(GroupLayer.Create("Clip", text, Box()) with { Clips = true }));
        Assert.NotEmpty(CheckLayer(GroupLayer.Create("Clip") with { Clips = true }));
    }

    [Theory]
    [InlineData("icons/attack.png", true)]
    [InlineData("", false)]
    [InlineData("/icons/attack.png", false)]
    [InlineData("../secret.png", false)]
    [InlineData("icons\\attack.png", false)]
    [InlineData("C:/attack.png", false)]
    public void Image_assets_are_paths_inside_the_project(string asset, bool valid)
    {
        var image = new ImageLayer(LayerId.New(), "Icon", Transform.Identity, 1, true, false, asset, Ten, Ten);

        Assert.Equal(valid, CheckLayer(image).Count == 0);
    }

    [Fact]
    public void Art_frames_need_a_positive_size_and_scale()
    {
        var frame = ArtFrameLayer.Create("Art", Length.Zero, Length.Zero, Ten, Ten);

        Assert.Empty(CheckLayer(frame));
        Assert.NotEmpty(CheckLayer(frame with { Scale = 0 }));
        Assert.NotEmpty(CheckLayer(frame with { Height = Length.Zero }));
    }

    [Fact]
    public void Text_must_name_existing_fields_and_have_a_usable_style()
    {
        TextLayer Text(TextStyle style, params TextPart[] parts) =>
            TextLayer.Create("Text", Length.Zero, Length.Zero, Ten, Ten, [.. parts], style);
        var style = TextStyle.Default;

        Assert.NotEmpty(CheckLayer(Text(style, new FieldText(FieldId.New()))));
        Assert.NotEmpty(CheckLayer(Text(style with { FontFamily = " " }, new LiteralText("x"))));
        Assert.NotEmpty(CheckLayer(Text(style with { Size = Length.Zero }, new LiteralText("x"))));
        Assert.NotEmpty(CheckLayer(Text(style with { Leading = 0 }, new LiteralText("x"))));
        Assert.NotEmpty(CheckLayer(Text(style with { SpaceBefore = Length.Point(-1) }, new LiteralText("x"))));
        Assert.NotEmpty(CheckLayer(Text(style with { Divider = new ParagraphDivider(RgbColour.Black, Length.Zero) }, new LiteralText("x"))));
        Assert.NotEmpty(CheckLayer(Text(style with { Divider = new ParagraphDivider(new SwatchColour(SwatchId.New()), Length.Point(1)) }, new LiteralText("x"))));
        Assert.Empty(CheckLayer(Text(style with { SpaceAfter = Length.Point(4), Divider = new ParagraphDivider(RgbColour.Black, Length.Point(1), Length.Point(2)) }, new LiteralText("x"))));
    }

    [Fact]
    public void A_text_frame_has_at_least_one_paragraph_and_shrinks_by_a_fraction_between_none_and_all()
    {
        var text = TextLayer.Create("Text", Length.Zero, Length.Zero, Ten, Ten, [new LiteralText("x")]);

        Assert.NotEmpty(CheckLayer(text with { Paragraphs = [] }));
        Assert.NotEmpty(CheckLayer(text with { Fit = new TextFit(ShrinkTo: 0) }));
        Assert.NotEmpty(CheckLayer(text with { Fit = new TextFit(ShrinkTo: 1) }));
        Assert.NotEmpty(CheckLayer(text with { Fit = new TextFit((VerticalAlignment)9) }));
        Assert.Empty(CheckLayer(text with { Fit = new TextFit(VerticalAlignment.Bottom, 0.5) }));
        Assert.Empty(CheckLayer(text with { Paragraphs = text.Paragraphs.Add(text.Paragraphs[0]) }));
    }

    [Fact]
    public void Paragraph_styles_have_unique_names_usable_looks_and_paragraphs_link_only_to_ones_that_exist()
    {
        var style = ParagraphStyle.Create("Rules", TextStyle.Default);
        var linked = TextLayer.Create("Text", Length.Zero, Length.Zero, Ten, Ten, [new LiteralText("x")]);
        linked = linked with { Paragraphs = [linked.Paragraphs[0] with { Linked = style.Id }] };
        List<string> CheckStyles(Project project) => ProjectValidator.Validate(project);
        var withStyle = Valid with { ParagraphStyles = [style] };

        Assert.Empty(CheckStyles(withStyle));
        Assert.NotEmpty(CheckStyles(Valid with { ParagraphStyles = [style, ParagraphStyle.Create(" rules ", TextStyle.Default)] }));
        Assert.NotEmpty(CheckStyles(Valid with { ParagraphStyles = [style, style] }));
        Assert.NotEmpty(CheckStyles(Valid with { ParagraphStyles = [style with { Name = " " }] }));
        Assert.NotEmpty(CheckStyles(Valid with { ParagraphStyles = [style with { Style = TextStyle.Default with { Size = Length.Zero } }] }));
        Assert.NotEmpty(CheckLayer(linked));
        var template = _t.Template.AddLayer(linked);
        Assert.Empty(CheckStyles(withStyle with { Templates = withStyle.Templates.SetItem(template.Id, template) }));
    }

    [Fact]
    public void Symbols_have_unique_names_without_braces_a_size_and_art_that_draws_the_same_anywhere()
    {
        var mana = Symbol.Create("Mana", new PictureArt("symbols/mana.png"), Ten, Ten);
        var dot = EllipseLayer.Create("Dot", Length.Zero, Length.Zero, Ten, Ten, new SolidPaint(RgbColour.Black));
        var drawn = Symbol.Create("Dot", new DrawnArt([dot]), Ten, Ten);
        List<string> Check(params Symbol[] symbols) => ProjectValidator.Validate(Valid with { Symbols = [.. symbols] });

        Assert.Empty(Check(mana, drawn));
        Assert.NotEmpty(Check(mana, mana));
        Assert.NotEmpty(Check(mana, drawn with { Name = "MANA" }));
        Assert.NotEmpty(Check(mana with { Name = "{Mana}" }));
        Assert.NotEmpty(Check(mana with { Name = " Mana" }));
        Assert.NotEmpty(Check(mana with { Width = Length.Zero }));
        Assert.NotEmpty(Check(mana with { Scale = 0 }));
        Assert.NotEmpty(Check(mana with { Scale = double.NaN }));
        Assert.NotEmpty(Check(mana with { Placement = (SymbolPlacement)7 }));
        Assert.NotEmpty(Check(mana with { Art = new PictureArt("../outside.png") }));
        Assert.NotEmpty(Check(drawn with { Art = new DrawnArt([dot, dot]) }));
        Assert.NotEmpty(Check(drawn with { Art = new DrawnArt([dot with { Fill = new SolidPaint(new SwatchColour(SwatchId.New())) }]) }));
        Assert.NotEmpty(Check(drawn with { Art = new DrawnArt([TextLayer.Create("T", Length.Zero, Length.Zero, Ten, Ten, [new LiteralText("x")])]) }));
    }

    [Fact]
    public void Rule_changes_must_target_an_existing_layer_of_a_fitting_kind()
    {
        Assert.NotEmpty(CheckChange(new ShowLayer(LayerId.New(), false)));
        Assert.NotEmpty(CheckChange(new SetTextColour(_t.Background.Id, RgbColour.Black)));
        Assert.NotEmpty(CheckChange(new SetFill(_t.Title.Id, null)));
        Assert.NotEmpty(CheckChange(new SetOpacity(_t.Background.Id, 2)));
        Assert.Empty(CheckChange(new SetTextColour(_t.Title.Id, RgbColour.White)));
        Assert.Empty(CheckChange(new SetFill(_t.Background.Id, null)));
    }

    [Fact]
    public void Clauses_must_fit_their_fields_type_and_choices()
    {
        Assert.NotEmpty(CheckClause(Clause.Is(FieldId.New(), new TextValue("x"))));
        Assert.NotEmpty(CheckClause(Clause.Is(_s.Type.Id, new ChoiceValue("Relic"))));
        Assert.NotEmpty(CheckClause(Clause.Is(_s.Cost.Id, new TextValue("3"))));
        Assert.NotEmpty(CheckClause(new Clause(_s.Name.Id, Test.GreaterThan, [new NumberValue(3)])));
        Assert.NotEmpty(CheckClause(new Clause(_s.Type.Id, Test.Is, [new ChoiceValue("Unit"), new ChoiceValue("Spell")])));
        Assert.NotEmpty(CheckClause(new Clause(_s.Type.Id, Test.IsOneOf, [])));
        Assert.Empty(CheckClause(new Clause(_s.Keywords.Id, Test.Contains, [new ChoiceValue("Guard")])));
        Assert.Empty(CheckClause(new Clause(_s.Cost.Id, Test.LessOrEqual, [new NumberValue(2)])));
    }

    [Fact]
    public void A_set_can_only_use_templates_that_exist_and_rules_that_fit_the_fields()
    {
        var set = Valid.Sets[0];
        Project WithSet(CardSet changed) => Valid with { Sets = [changed] };

        Assert.NotEmpty(ProjectValidator.Validate(WithSet(set with { Template = TemplateId.New() })));
        Assert.NotEmpty(ProjectValidator.Validate(WithSet(set with { TemplateRules = [new TemplateRule(Condition.Always, TemplateId.New())] })));
        var badRule = new TemplateRule(Condition.Where(Clause.Is(_s.Type.Id, new ChoiceValue("Relic"))), _t.Template.Id);
        Assert.NotEmpty(ProjectValidator.Validate(WithSet(set with { TemplateRules = [badRule] })));
    }

    [Fact]
    public void A_field_that_a_template_refers_to_cannot_be_removed()
    {
        Assert.Throws<InvalidEditException>(() => _s.Document.Edit("Delete field", t => t.RemoveField(_s.Name.Id)));
        Assert.Throws<InvalidEditException>(() => _s.Document.Edit("Delete field", t => t.RemoveField(_s.Type.Id)));
    }

    [Fact]
    public void A_show_condition_needs_an_existing_layer_known_fields_and_only_one_per_layer()
    {
        var rare = Condition.Where(Clause.Is(_s.Rare.Id, new YesNoValue(true)));
        var layer = _t.Background.Id;

        Assert.Empty(Check(_t.Template.ShowWhen(layer, rare)));
        Assert.NotEmpty(Check(_t.Template with { ShowConditions = [new ShowCondition(LayerId.New(), rare)] }));
        Assert.NotEmpty(Check(_t.Template with { ShowConditions = [new ShowCondition(layer, rare), new ShowCondition(layer, rare)] }));
        Assert.NotEmpty(Check(_t.Template.ShowWhen(layer, Condition.Where(Clause.IsEmpty(FieldId.New())))));
    }

    [Fact]
    public void A_folder_cannot_be_a_clipping_mask()
    {
        Assert.Empty(CheckLayer(GroupLayer.Folder("Folder", Box())));
        Assert.NotEmpty(CheckLayer(GroupLayer.Folder("Folder", Box()) with { Clips = true }));
    }
}
