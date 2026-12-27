using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

public sealed class CardEvaluatorTests
{
    private static readonly Length Ten = Length.Millimetre(10);

    private readonly Sample _s = new();
    private readonly TemplateSample _t;

    public CardEvaluatorTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
    }

    private Project P => _s.Document.Current;

    private Card Unit => P.Cards[_s.CardIds[0]];

    private Card Spell => P.Cards[_s.CardIds[1]];

    private static ShapeOp Background(DisplayList list) => Assert.IsType<ShapeOp>(list.Ops[0]);

    [Fact]
    public void A_card_is_drawn_with_its_sets_template_at_the_templates_size()
    {
        var list = CardEvaluator.Evaluate(P, Unit)!;

        Assert.Equal(_t.Template.Size, list.Size);
        Assert.Equal(_t.Template.Bleed, list.Bleed);
        Assert.Equal(2, list.Ops.Count);
        Assert.Equal(new RectangleOutline(Length.Millimetre(63), Length.Millimetre(88), Length.Zero), Background(list).Outline);
    }

    [Fact]
    public void A_cards_back_is_drawn_with_its_fronts_back_and_the_same_cards_fields()
    {
        Assert.Null(CardEvaluator.EvaluateBack(P, Unit));
        var back = _t.Template with { Id = TemplateId.New(), Name = "Back" };
        _s.Document.Edit("Back", t =>
        {
            t.AddTemplate(back);
            t.UpdateTemplate(_t.Template.Id, f => f with { Back = back.Id });
        });

        var list = CardEvaluator.EvaluateBack(P, Unit)!;

        Assert.Equal(CardEvaluator.Evaluate(P, back, Unit).Ops, list.Ops);
    }

    [Fact]
    public void A_set_without_a_template_draws_nothing()
    {
        _s.Document.Edit("No template", t => t.UpdateSet(t.Project.Sets[0] with { Template = null }));

        Assert.Null(CardEvaluator.Evaluate(P, Unit));
    }

    [Fact]
    public void Text_takes_its_fields_from_the_card()
    {
        var title = Assert.IsType<TextOp>(CardEvaluator.Evaluate(P, Unit)!.Ops[1]);

        Assert.Equal("Card 0", title.Text);
        Assert.Equal(_t.Title.Paragraphs[0].Style, title.Paragraphs[0].Style);
        Assert.Equal(_t.Title.Id, title.Layer);
    }

    [Fact]
    public void Field_values_read_as_typed_and_empty_fields_as_nothing()
    {
        var card = Unit.With(_s.Cost.Id, new NumberValue(2.50m)).With(_s.Keywords.Id, new MultiChoiceValue(["Fast", "Guard"]))
            .With(_s.Rare.Id, new YesNoValue(true)).With(_s.Rules.Id, null);
        var text = TextLayer.Create("T", Ten, Ten, Ten, Ten,
        [
            new FieldText(_s.Cost.Id), new LiteralText(" | "), new FieldText(_s.Keywords.Id), new LiteralText(" | "),
            new FieldText(_s.Rare.Id), new LiteralText(" | "), new FieldText(_s.Rules.Id), new LiteralText("."),
        ]);
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(text);

        var op = Assert.IsType<TextOp>(CardEvaluator.Evaluate(template, card).Ops[0]);

        Assert.Equal("2.5 | Fast, Guard | Yes | .", op.Text);
        Assert.Equal("Oui", CardEvaluator.Evaluate(
            Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(text with { Paragraphs = [text.Paragraphs[0] with { Content = [new FieldText(_s.Rare.Id)] }] }),
            card,
            v => v is YesNoValue { Value: true } ? "Oui" : "Non").Ops.OfType<TextOp>().Single().Text);
    }

    [Fact]
    public void A_text_fields_markdown_styles_its_words_but_the_templates_own_words_stay_as_typed()
    {
        var card = Unit.With(_s.Rules.Id, new TextValue("Gain **+5 ATK**")).With(_s.Keywords.Id, new MultiChoiceValue(["Fast"]));
        var text = TextLayer.Create("T", Ten, Ten, Ten, Ten,
            [new LiteralText("*Rules:* "), new FieldText(_s.Rules.Id), new LiteralText(" "), new FieldText(_s.Keywords.Id)]);
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(text);

        var op = Assert.IsType<TextOp>(CardEvaluator.Evaluate(template, card).Ops[0]);

        Assert.Equal(
            new RichText([new("*Rules:* Gain ", Emphasis.None), new("+5 ATK", Emphasis.Strong), new(" Fast", Emphasis.None)]),
            op.Paragraphs[0].Content);
    }

    [Fact]
    public void A_paragraph_whose_fields_are_all_empty_is_left_out_with_its_space_and_line()
    {
        var card = Unit.With(_s.Rules.Id, new TextValue("  ")).With(_s.Keywords.Id, new MultiChoiceValue([])).With(_s.Cost.Id, new NumberValue(3));
        var text = TextLayer.Create("T", Ten, Ten, Ten, Ten, [new LiteralText("Title")]);
        var style = text.Paragraphs[0].Style;
        text = text with
        {
            Paragraphs =
            [
                text.Paragraphs[0],
                new TextParagraph([new LiteralText("Rules: "), new FieldText(_s.Rules.Id)], style),
                new TextParagraph([new FieldText(_s.Keywords.Id), new FieldText(_s.Rules.Id)], style),
                new TextParagraph([new FieldText(_s.Keywords.Id), new LiteralText(" costs "), new FieldText(_s.Cost.Id)], style),
                new TextParagraph([], style),
            ],
        };
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(text);

        var op = Assert.IsType<TextOp>(CardEvaluator.Evaluate(template, card).Ops[0]);

        Assert.Equal(["Title", " costs 3", ""], op.Paragraphs.Select(p => p.Content.Plain));
    }

    [Fact]
    public void Only_text_values_are_read_as_markdown()
    {
        var card = Unit.With(_s.Keywords.Id, new MultiChoiceValue(["*Fast*"]));
        var text = TextLayer.Create("T", Ten, Ten, Ten, Ten, [new FieldText(_s.Keywords.Id)]);
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(text);

        Assert.Equal(RichText.Of("*Fast*"), Assert.IsType<TextOp>(CardEvaluator.Evaluate(template, card).Ops[0]).Paragraphs[0].Content);
    }

    [Fact]
    public void Variant_rules_apply_only_to_the_cards_they_match()
    {
        var unit = Background(CardEvaluator.Evaluate(P, Unit)!);
        var spell = Background(CardEvaluator.Evaluate(P, Spell)!);

        Assert.Equal(new SolidPaint(RgbColour.White), unit.Fill);
        Assert.Equal(new SolidPaint(RgbColour.FromHex("#3355AA")), spell.Fill);
    }

    [Fact]
    public void When_two_rules_change_the_same_thing_the_later_one_wins()
    {
        var red = new SolidPaint(RgbColour.FromHex("#FF0000"));
        var template = _t.Template with
        {
            Rules = _t.Template.Rules.Add(new VariantRule(Condition.Always, [new SetFill(_t.Background.Id, red)])),
        };

        Assert.Equal(red, Background(CardEvaluator.Evaluate(template, Spell)).Fill);
    }

    [Fact]
    public void Every_kind_of_change_reaches_its_layer()
    {
        var stroked = _t.Background with { Stroke = Stroke.Solid(RgbColour.Black, Ten) };
        var blue = new SolidPaint(RgbColour.FromHex("#0000FF"));
        var template = _t.Template.UpdateLayer(stroked.Id, _ => stroked) with
        {
            Rules =
            [
                new VariantRule(Condition.Always, [
                    new SetStrokePaint(stroked.Id, blue), new SetOpacity(stroked.Id, 0.5), new SetFill(stroked.Id, null),
                    new SetTextColour(_t.Title.Id, RgbColour.White)]),
            ],
        };

        var list = CardEvaluator.Evaluate(template, Unit);
        var shape = Background(list);

        Assert.Equal(blue, shape.Stroke!.Paint);
        Assert.Equal(0.5, shape.Opacity);
        Assert.Null(shape.Fill);
        Assert.Equal(RgbColour.White, Assert.IsType<TextOp>(list.Ops[1]).Paragraphs[0].Style.Colour);
    }

    [Fact]
    public void Hidden_layers_and_everything_in_hidden_groups_are_left_out()
    {
        var group = GroupLayer.Create("Group", RectangleLayer.Create("Inside", Length.Zero, Length.Zero, Ten, Ten));
        var template = _t.Template.AddLayer(group) with
        {
            Rules = [new VariantRule(Condition.Where(Clause.Is(_s.Type.Id, new ChoiceValue("Spell"))), [new ShowLayer(group.Id, false), new ShowLayer(_t.Title.Id, false)])],
        };

        Assert.Equal(3, CardEvaluator.Evaluate(template, Unit).Ops.Count);
        Assert.Single(CardEvaluator.Evaluate(template, Spell).Ops);
    }

    [Fact]
    public void A_symmetrical_path_is_drawn_measured_and_clips_whole()
    {
        var half = PathLayer.Create("Gem", new PathGeometry([new PathFigure(LengthPoint.Mm(10, 0), [new LineSegment(LengthPoint.Mm(0, 5)), new LineSegment(LengthPoint.Mm(10, 12))], false)]))
            with { Mirror = new PathMirror(Ten, null) };
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(GroupLayer.Create("Clip", half, RectangleLayer.Create("Art", Ten, Ten, Ten, Ten)) with { Clips = true });

        var group = Assert.IsType<GroupOp>(Assert.Single(CardEvaluator.Evaluate(P, template, Unit).Ops));

        var whole = Assert.IsType<PathOutline>(group.Clip!.Outline).Path;
        Assert.True(Assert.Single(whole.Figures).Closed);
        Assert.Contains(whole.Figures[0].Segments, x => x.To == LengthPoint.Mm(20, 5));
        Assert.Equal(whole, Assert.IsType<PathOutline>(Assert.IsType<ShapeOp>(group.Children[0]).Outline).Path);
        Assert.Equal(Length.Millimetre(20).Points, LayerGeometry.LocalBounds(half).Width, 3);
    }

    [Fact]
    public void A_clipping_group_clips_to_its_first_shape_even_when_that_shape_is_hidden()
    {
        var mask = EllipseLayer.Create("Mask", Length.Zero, Length.Zero, Ten, Ten) with { Visible = false };
        var art = ArtFrameLayer.Create("Art", Length.Zero, Length.Zero, Ten, Ten);
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(GroupLayer.Create("Clip", mask, art) with { Clips = true });

        var group = Assert.IsType<GroupOp>(CardEvaluator.Evaluate(template, Unit).Ops[0]);

        Assert.Equal(new EllipseOutline(Ten, Ten), group.Clip!.Outline);
        var frame = Assert.IsType<ArtOp>(Assert.Single(group.Children));
        Assert.Equal(Unit.Id, frame.Card);
    }

    [Fact]
    public void A_cards_own_art_placement_wins_over_the_frames_fit()
    {
        var art = ArtFrameLayer.Create("Art", Length.Zero, Length.Zero, Ten, Ten);
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(art);
        var crop = new ArtCrop(LengthPoint.Mm(-1, 2), 0.5);

        var plain = Assert.IsType<ArtOp>(CardEvaluator.Evaluate(template, Unit).Ops[0]);
        var placed = Assert.IsType<ArtOp>(CardEvaluator.Evaluate(template, Unit.WithArt(new CardArt(Crop: crop))).Ops[0]);

        Assert.Equal((ImageFit.Fill, art.Id), (plain.Fit, plain.Layer));
        Assert.Equal((ImageFit.Manual, crop.Offset, 0.5), (placed.Fit, placed.Offset, placed.Scale));
        Assert.Single(CardEvaluator.Evaluate(template, Unit).Arts());
    }

    [Fact]
    public void Effective_resolution_is_the_arts_pixels_over_the_inches_it_prints_at()
    {
        // 600 pixels filling a 1-inch box: 600 ppi; scaled up 2× by its group, 300 ppi.
        var placed = PicturePlacement.Place(600, 600, 300, 72, 72, ImageFit.Fill, default, 1);

        Assert.Equal(600, PicturePlacement.EffectivePpi(600, placed), 6);
        Assert.Equal(300, PicturePlacement.EffectivePpi(600, placed, printScale: 2), 6);

        // By hand at its own size, art prints at its own resolution.
        var own = PicturePlacement.Place(600, 600, 300, 72, 72, ImageFit.Manual, default, 1);
        Assert.Equal(300, PicturePlacement.EffectivePpi(600, own), 6);
        var (offset, scale) = PicturePlacement.AsManual(600, 300, placed);
        Assert.Equal((0.5, 0.0), (scale, offset.X.Points));
    }

    [Fact]
    public void The_same_card_and_template_always_give_an_equal_list()
    {
        Assert.Equal(CardEvaluator.Evaluate(P, Unit), CardEvaluator.Evaluate(P, Unit));
        Assert.NotEqual(CardEvaluator.Evaluate(P, Unit), CardEvaluator.Evaluate(P, Spell));
    }

    [Fact]
    public void Applying_rules_leaves_the_template_itself_unchanged()
    {
        var before = P.Templates[_t.Template.Id];

        CardEvaluator.ApplyRules(before, Spell);

        Assert.Same(before, P.Templates[_t.Template.Id]);
        Assert.Equal(_t.Template, before);
    }

    [Fact]
    public void A_swatch_colour_is_drawn_as_the_swatchs_colour()
    {
        var gold = Swatch.Create("Gold", new CmykColour(0, 20, 80, 10));
        _s.Document.Edit("Gold", t =>
        {
            t.AddSwatch(gold);
            t.UpdateTemplate(_t.Template.Id, x => x.UpdateLayer(_t.Background.Id, l => ((RectangleLayer)l) with { Fill = new SolidPaint(new SwatchColour(gold.Id)) }));
        });

        var list = CardEvaluator.Evaluate(P, Unit)!;

        Assert.Equal(new SolidPaint(gold.Colour), Background(list).Fill);
    }

    [Fact]
    public void Braces_in_card_data_and_in_the_templates_own_words_show_the_projects_symbols()
    {
        var mana = Symbol.Create("Mana", new PictureArt("symbols/mana.png"), Ten, Length.Millimetre(5)) with { Scale = 1.5, Tint = true };
        var project = P with { Symbols = [mana] };
        var text = TextLayer.Create("T", Ten, Ten, Ten, Ten, [new LiteralText("{mana}: "), new FieldText(_s.Rules.Id)]);
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(text);
        var card = Unit.With(_s.Rules.Id, new TextValue("Gain {Mana}, then *{Flying}*."));

        var op = Assert.IsType<TextOp>(CardEvaluator.Evaluate(project, template, card).Ops[0]);

        var inline = new InlineSymbol("Mana", "symbols/mana.png", [], Ten, Length.Millimetre(5), SymbolPlacement.Baseline, 1.5, true);
        Assert.Equal(
            new RichText(
            [
                new("{mana}", Emphasis.None) { Symbol = inline }, new(": Gain ", Emphasis.None), new("{Mana}", Emphasis.None) { Symbol = inline },
                new(", then ", Emphasis.None), new("{Flying}", Emphasis.Italic) { Unknown = true }, new(".", Emphasis.None),
            ]),
            op.Paragraphs[0].Content);
        Assert.Equal(2.0, inline.Aspect);
    }

    [Fact]
    public void A_drawn_symbol_becomes_drawing_steps_in_its_own_box()
    {
        var dot = EllipseLayer.Create("Dot", Length.Zero, Length.Zero, Ten, Ten) with { Fill = new SolidPaint(new RgbColour(200, 0, 0)) };
        var symbol = Symbol.Create("Dot", new DrawnArt([dot]), Ten, Ten);

        var inline = CardEvaluator.Inline(symbol);

        Assert.Null(inline.Asset);
        var shape = Assert.IsType<ShapeOp>(Assert.Single(inline.Drawing));
        Assert.Equal(new EllipseOutline(Ten, Ten), shape.Outline);
    }

    [Fact]
    public void Without_a_project_braces_are_text()
    {
        var text = TextLayer.Create("T", Ten, Ten, Ten, Ten, [new LiteralText("{Mana}")]);
        var template = Template.Create("T", PhysicalSize.Cards.Poker).AddLayer(text);

        var op = Assert.IsType<TextOp>(CardEvaluator.Evaluate(template, Unit).Ops[0]);

        Assert.Equal(new RichText([new("{Mana}", Emphasis.None)]), op.Paragraphs[0].Content);
    }

    private static LookGraph Look(params (string Kind, string Input)[] chain)
    {
        LookNode[] nodes = [new(NodeId.New(), Looks.NodeCatalogue.LayerIn, default), .. chain.Select(c => new LookNode(NodeId.New(), c.Kind, default)), new(NodeId.New(), Looks.NodeCatalogue.LookOut, default)];
        var links = nodes.Zip(nodes.Skip(1), (a, b) => (a, b)).Select((pair, i) => new LookLink(
            pair.a.Id, "Picture", pair.b.Id, i < chain.Length ? chain[i].Input : "Look"));
        return new LookGraph([.. nodes], [.. links]);
    }

    [Fact]
    public void A_layer_with_a_look_draws_through_the_effect_worked_out_for_the_card()
    {
        var template = _t.Template.SetLook(_t.Template.Layers[0].Id, Look(("picture.blur", "Picture")));

        var list = CardEvaluator.Evaluate(template, Unit);

        var looked = Assert.IsType<EffectOp>(list.Ops[0]);
        Assert.Equal(new Looks.BlurEffect(Looks.LayerPicture.Instance, Length.Millimetre(1)), looked.Effect);
        Assert.IsType<ShapeOp>(Assert.Single(looked.Children));
        Assert.Equal(Transform.Identity, looked.Transform);
        Assert.IsNotType<EffectOp>(list.Ops[1]);
    }

    [Fact]
    public void A_look_that_leaves_the_layer_as_it_is_draws_it_plainly()
    {
        var template = _t.Template.SetLook(_t.Template.Layers[0].Id, Look());

        var list = CardEvaluator.Evaluate(template, Unit);

        Assert.IsType<ShapeOp>(list.Ops[0]);
    }

    [Fact]
    public void Pictures_inside_a_looked_layer_are_still_found()
    {
        var template = _t.Template;
        var looked = template.Layers.Aggregate(template, (t, l) => t.SetLook(l.Id, Look(("picture.blur", "Picture"))));

        Assert.Equal(CardEvaluator.Evaluate(template, Unit).Pictures().Count, CardEvaluator.Evaluate(looked, Unit).Pictures().Count);
    }

    [Fact]
    public void Pictures_and_art_a_look_uses_are_found_with_the_layer_they_are_for()
    {
        var layer = _t.Template.Layers[0];
        var file = new LookNode(NodeId.New(), "picture.file", default, [new NodeSetting("File", new AssetSetting("paper.png")), new NodeSetting("Fit", new ChoiceSetting("tile")), new NodeSetting("Size", new LengthSetting(Length.Millimetre(12)))]);
        var (art, blend, output) = (new LookNode(NodeId.New(), "picture.art", default), new LookNode(NodeId.New(), "picture.blend", default), new LookNode(NodeId.New(), Looks.NodeCatalogue.LookOut, default));
        var look = new LookGraph([file, art, blend, output],
            [new LookLink(file.Id, "Picture", blend.Id, "Below"), new LookLink(art.Id, "Picture", blend.Id, "Above"), new LookLink(blend.Id, "Picture", output.Id, "Look")]);
        var (before, after) = (CardEvaluator.Evaluate(_t.Template, Unit), CardEvaluator.Evaluate(_t.Template.SetLook(layer.Id, look), Unit));

        var picture = Assert.Single(after.Pictures(), p => p.Look is not null);
        Assert.Equal((layer.Id, "paper.png", Length.Millimetre(12)), (picture.Look, picture.Picture.Asset, picture.Picture.Width)); // Read as large as one tile.
        Assert.Equal(before.Pictures().Count + 1, after.Pictures().Count);

        var laid = Assert.Single(after.Arts(), a => a.InLook);
        var box = LayerGeometry.LocalBounds(layer);
        Assert.Equal((layer.Id, Unit.Id), (laid.Art.Layer, laid.Art.Card));
        Assert.Equal((box.Width, box.Height), (laid.Art.Width.Points, laid.Art.Height.Points));
        Assert.Equal(LayerGeometry.ToCard(_t.Template, layer.Id).Apply(new PointD(box.X, box.Y)), laid.Placement.Apply(new PointD(0, 0)));
    }
}
