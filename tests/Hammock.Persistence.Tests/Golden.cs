using System.Collections.Immutable;
using Hammock.Model;
using Hammock.Model.Printing;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Persistence.Tests;

/// <summary>
/// Projects with fixed IDs and every kind of value and layer, each saved once in TestData/format-v&lt;n&gt;. If a
/// code change makes Hammock write these files differently, a test fails: changing the format needs a new
/// format version and a migration, never a silent change. Older formats' folders stay, so they keep opening.
/// </summary>
internal static class Golden
{
    public static readonly FieldDef Name = new(new FieldId(Id(1)), "Name", FieldType.Text, []);
    public static readonly FieldDef Cost = new(new FieldId(Id(2)), "Cost", FieldType.Number, []);
    public static readonly FieldDef Type = new(new FieldId(Id(3)), "Type", FieldType.Choice, ["Unit", "Spell"]);
    public static readonly FieldDef Keywords = new(new FieldId(Id(4)), "Keywords", FieldType.MultiChoice, ["Fast", "Flying", "Guard"]);
    public static readonly FieldDef Rules = new(new FieldId(Id(5)), "Rules", FieldType.MultilineText, []);
    public static readonly FieldDef Rare = new(new FieldId(Id(6)), "Rare", FieldType.YesNo, []);

    /// <summary>The golden project in the current format.</summary>
    public static string Folder => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v20");

    public static string FolderV19 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v19");

    public static string FolderV18 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v18");

    public static string FolderV17 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v17");

    public static string FolderV16 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v16");

    public static string FolderV15 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v15");

    public static string FolderV14 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v14");

    public static string FolderV13 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v13");

    public static string FolderV12 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v12");

    public static string FolderV11 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v11");

    public static string FolderV10 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v10");

    public static string FolderV9 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v9");

    public static string FolderV8 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v8");

    public static string FolderV7 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v7");

    public static string FolderV6 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v6");

    public static string FolderV5 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v5");

    public static string FolderV4 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v4");

    public static string FolderV3 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v3");

    public static string FolderV2 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v2");

    /// <summary>The format 1 golden project, as Hammock wrote it before templates.</summary>
    public static string FolderV1 => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v1");

    public static readonly LayerId Background = new(Id(40));
    public static readonly LayerId Header = new(Id(41));
    public static readonly LayerId Swirl = new(Id(44));
    public static readonly LayerId Title = new(Id(46));
    public static readonly LayerId Gem = new(Id(48));

    /// <summary>The golden project with templates: every layer, paint, colour and rule test (format 2).</summary>
    public static readonly SwatchId Gold = new(Id(50));
    public static readonly SwatchId Ink = new(Id(51));

    public static readonly LayerId Cost47 = new(Id(47));

    public static readonly LayerId Decorations = new(Id(49));

    public static readonly LayerId RulesBox = new(Id(54));

    public static readonly ParagraphStyleId Body = new(Id(60));
    public static readonly ParagraphStyleId Flavour = new(Id(61));

    public static readonly SymbolId Mana = new(Id(70));
    public static readonly SymbolId Tap = new(Id(71));

    public static readonly KeywordId Flying = new(Id(80));
    public static readonly KeywordId FirstStrike = new(Id(81));

    public static readonly TextRuleId Brackets = new(Id(90));
    public static readonly TextRuleId Numbers = new(Id(91));

    public static readonly TemplateId CardBack = new(Id(32));
    public static readonly PrintSetupId ShopSheets = new(Id(100));
    public static readonly PrintSetupId PerCard = new(Id(101));

    public static readonly NodeId LayerIn = new(Id(110));
    public static readonly NodeId Shadow = new(Id(111));
    public static readonly NodeId Behind = new(Id(112));
    public static readonly NodeId LookOut = new(Id(113));
    public static readonly NodeId ShadowIn = new(Id(114));
    public static readonly NodeId Blur = new(Id(115));
    public static readonly NodeId Fill = new(Id(116));
    public static readonly NodeId ShadowOut = new(Id(117));
    public static readonly NodeId Distance = new(Id(118));
    public static readonly NodeId Future = new(Id(119));

    /// <summary>
    /// The current golden project: format 19's, with raised gold foil on the unit frame's swirl, varnish on its header, a title that lets
    /// finishes through, a rule that takes the swirl's foil away again, foil and height wired in the header art's look, and holographic foil of its own
    /// (format 20).
    /// </summary>
    public static Project Project()
    {
        var v19 = ProjectV19();
        var unit = v19.Templates[new TemplateId(Id(30))];
        var look = unit.LookOf(new LayerId(Id(43)))!;
        var output = look.Nodes.Single(n => n.Kind == "look.out").Id;
        unit = unit
            .UpdateLayer(Swirl, l => l with { Finish = LayerFinish.Foil | LayerFinish.Raised })
            .UpdateLayer(Header, l => l with { Finish = LayerFinish.Gloss })
            .UpdateLayer(Title, l => l with { LetsFinishesThrough = true })
            .SetLook(new LayerId(Id(43)), look with
            {
                Links = [.. look.Links, new LookLink(new NodeId(Id(174)), "Studs", output, "Foil"), new LookLink(new NodeId(Id(171)), "Picture", output, "Height")],
            });
        unit = unit with
        {
            Rules = unit.Rules.Add(new VariantRule(Condition.Where(Clause.Is(Rare.Id, new YesNoValue(false))),
                [new SetFinish(Swirl, LayerFinish.None), new SetFinish(Background, LayerFinish.Foil | LayerFinish.Gloss)])),
        };
        return v19 with
        {
            Templates = v19.Templates.SetItem(unit.Id, unit),
            Finishes = new ProjectFinishes(FoilKind.Holographic, new RgbColour(0xB8, 0x73, 0x33), FoilPattern.Cracked, Length.Millimetre(0.45m))
            {
                Corners = Length.Millimetre(2.5m),
                Thickness = Length.Millimetre(0.32m),
            },
        };
    }

    /// <summary>
    /// The format 19 golden project: format 18's, with a look on the unit frame's header art: one of the project's pictures, and a
    /// gradient map with a row of colours between its ends, a swatch among them; and a group that takes points and a row of colours on
    /// wires, one of them with its own (format 19).
    /// </summary>
    public static Project ProjectV19()
    {
        var v18 = ProjectV18();
        var unit = v18.Templates[new TemplateId(Id(30))];
        NodeId file = new(Id(170)), map = new(Id(171)), look = new(Id(172)), edge = new(Id(173)), studs = new(Id(174)), both = new(Id(175));
        NodeId studsIn = new(Id(176)), copies = new(Id(177)), studsOut = new(Id(178));
        var inner = new LookGraph(
            [
                new LookNode(studsIn, LookGraph.GroupInputKind, new PanelPoint(0, 0)),
                new LookNode(copies, "shape.fill-copies", new PanelPoint(250, 0), [new NodeSetting("Colour by", new ChoiceSetting("blended"))]),
                new LookNode(studsOut, LookGraph.GroupOutputKind, new PanelPoint(500, 0)),
            ],
            [
                new LookLink(studsIn, "At", copies, "Points"), new LookLink(studsIn, "Colours", copies, "Colours"), new LookLink(copies, "Picture", studsOut, "Studs"),
            ])
        {
            Ports =
            [
                new GroupPort("At", PortType.Points, PortDirection.Input), new GroupPort("Colours", PortType.Colours, PortDirection.Input),
                new GroupPort("Studs", PortType.Picture, PortDirection.Output),
            ],
        };
        unit = unit.SetLook(new LayerId(Id(43)), new LookGraph(
            [
                new LookNode(file, "picture.file", new PanelPoint(0, 0), [new NodeSetting("File", new AssetSetting("textures/worn paper.png")), new NodeSetting("Fit", new ChoiceSetting("tile"))]),
                new LookNode(map, "colour.gradient-map", new PanelPoint(250, 0),
                [
                    new NodeSetting("Shadows", new ColourSetting(new SwatchColour(Ink))),
                    new NodeSetting("More colours", new ColoursSetting(
                    [
                        new PlacedColour(0.25, new SwatchColour(Ink)), new PlacedColour(0.5, new CmykColour(0, 20, 90, 0)), new PlacedColour(0.725, RgbColour.White),
                    ])),
                ]),
                new LookNode(edge, "points.edge", new PanelPoint(0, 240), [new NodeSetting("Count", new NumberSetting(8)), new NodeSetting("On corners", new YesNoSetting(true))]),
                new LookNode(studs, LookGraph.GroupKind, new PanelPoint(250, 240),
                    [new NodeSetting("Colours", new ColoursSetting([new PlacedColour(0, new SwatchColour(Ink)), new PlacedColour(1, new RgbColour(0xF2, 0xC9, 0x4C))]))]) { Label = "Studs", Inner = inner },
                new LookNode(both, "picture.blend", new PanelPoint(500, 0)),
                new LookNode(look, "look.out", new PanelPoint(750, 0)),
            ],
            [
                new LookLink(file, "Picture", map, "Picture"), new LookLink(map, "Picture", both, "Below"), new LookLink(edge, "Points", studs, "At"),
                new LookLink(studs, "Studs", both, "Above"), new LookLink(both, "Picture", look, "Look"),
            ]));
        return v18 with { Templates = v18.Templates.SetItem(unit.Id, unit) };
    }

    /// <summary>
    /// The format 18 golden project: format 17's, with a shop that allows less ink than usual, and a setup that isn't checked for
    /// it (format 18).
    /// </summary>
    public static Project ProjectV18()
    {
        var v17 = ProjectV17();
        return v17 with { PrintSetups = [v17.PrintSetups[0] with { InkLimit = 280 }, v17.PrintSetups[1] with { InkLimit = null }] };
    }

    /// <summary>
    /// The format 17 golden project: format 16's, with symmetrical paths on the back: half a gem, half a banner about a level
    /// axis, and a quarter of a frame (format 17).
    /// </summary>
    public static Project ProjectV17()
    {
        var v16 = ProjectV16();
        var back = v16.Templates[new TemplateId(Id(31))];
        var mm = Length.Millimetre;
        PathLayer Symmetrical(int id, string name, decimal x, decimal y, PathGeometry path, PathMirror mirror) =>
            new(new LayerId(Id(id)), name, Transform.At(mm(x), mm(y)), 1, true, false, new SolidPaint(RgbColour.White), null, path) { Mirror = mirror };
        back = back with
        {
            Layers =
            [
                .. back.Layers,
                Symmetrical(160, "Gem", 5, 75, new PathGeometry([new PathFigure(LengthPoint.Mm(4, 0),
                    [new CubicSegment(LengthPoint.Mm(6, 0), LengthPoint.Mm(8, 2), LengthPoint.Mm(8, 4)), new LineSegment(LengthPoint.Mm(4, 9))], false)]), new PathMirror(mm(4), null)),
                Symmetrical(161, "Banner", 20, 75, new PathGeometry([new PathFigure(LengthPoint.Mm(0, 4),
                    [new LineSegment(LengthPoint.Mm(1, 0)), new LineSegment(LengthPoint.Mm(12, 0))], false)]), new PathMirror(null, mm(4))),
                Symmetrical(162, "Frame", 3, 3, new PathGeometry([new PathFigure(LengthPoint.Mm(20, 0),
                    [new LineSegment(LengthPoint.Mm(2, 0)), new LineSegment(LengthPoint.Mm(0, 2)), new LineSegment(LengthPoint.Mm(0, 30))], false)]), new PathMirror(mm(20), mm(30))),
            ],
        };
        return v16 with { Templates = v16.Templates.SetItem(back.Id, back) };
    }

    /// <summary>
    /// The format 16 golden project: format 15's, with a blend mode of every kind, an outline around the title's letters,
    /// and header art and card art with hard-edged pixels (format 16).
    /// </summary>
    public static Project ProjectV16()
    {
        var v15 = ProjectV15();
        var unit = v15.Templates[new TemplateId(Id(30))];
        unit = unit
            .UpdateLayer(Title, l => ((TextLayer)l) with { Stroke = new Stroke(new SolidPaint(new SwatchColour(Ink)), Length.Millimetre(0.35m), LineJoin.Round) })
            .UpdateLayer(new LayerId(Id(43)), l => ((ImageLayer)l) with { Scaling = PictureScaling.Pixels, Blend = LayerBlend.Overlay })
            .UpdateLayer(new LayerId(Id(45)), l => ((ArtFrameLayer)l) with { Scaling = PictureScaling.Pixels })
            .UpdateLayer(Header, l => l with { Blend = LayerBlend.Multiply });
        var modes = Enum.GetValues<LayerBlend>();
        var back = v15.Templates[new TemplateId(Id(31))];
        back = back with
        {
            Layers = [.. back.Layers, .. modes.Select((mode, i) =>
                new EllipseLayer(new LayerId(Id(130 + i)), $"Blend {i}", Transform.At(Length.Millimetre(i * 2), Length.Millimetre(70)), 1, true, false,
                    new SolidPaint(RgbColour.White), null, Length.Millimetre(2), Length.Millimetre(2)) { Blend = mode })],
        };
        return v15 with { Templates = v15.Templates.SetItem(unit.Id, unit).SetItem(back.Id, back) };
    }

    /// <summary>The format 15 golden project: format 14's, with a light of its own (format 15).</summary>
    public static Project ProjectV15() => ProjectV14() with { Light = new GlobalLight(135, 22.5m) };

    /// <summary>
    /// The format 14 golden project: format 13's, with a look on the unit frame's title: a drop shadow group (blur and
    /// fill inside, with every kind of setting) behind the title, a card field, a muted node, and a node of a kind
    /// this Hammock doesn't know (format 14).
    /// </summary>
    public static Project ProjectV14()
    {
        var v13 = ProjectV13();
        var unit = v13.Templates[new TemplateId(Id(30))];
        var inner = new LookGraph(
            [
                new LookNode(ShadowIn, LookGraph.GroupInputKind, new PanelPoint(-200, 0)),
                new LookNode(Blur, "picture.blur", new PanelPoint(0, 0), [new NodeSetting("Radius", new LengthSetting(Length.Millimetre(0.8m)))]),
                new LookNode(Fill, "picture.fill", new PanelPoint(200, 0), [
                    new NodeSetting("Colour", new ColourSetting(new SwatchColour(Ink))),
                    new NodeSetting("Opacity", new NumberSetting(75)),
                    new NodeSetting("Keep shape", new YesNoSetting(true)),
                ]),
                new LookNode(ShadowOut, LookGraph.GroupOutputKind, new PanelPoint(400, 0)),
            ],
            [
                new LookLink(ShadowIn, "Picture", Blur, "Picture"),
                new LookLink(Blur, "Picture", Fill, "Picture"),
                new LookLink(Fill, "Picture", ShadowOut, "Shadow"),
            ])
        {
            Ports = [new GroupPort("Picture", PortType.Picture, PortDirection.Input), new GroupPort("Shadow", PortType.Picture, PortDirection.Output)],
        };
        var look = new LookGraph(
            [
                new LookNode(LayerIn, "layer.in", new PanelPoint(0, 0)),
                new LookNode(Shadow, LookGraph.GroupKind, new PanelPoint(250, 120.5m)) { Label = "Drop shadow", Inner = inner },
                new LookNode(Distance, "card.field", new PanelPoint(0, 240), [new NodeSetting("Field", new FieldSetting(Cost.Id))]) { Label = "Cost — “shadow” distance" },
                new LookNode(Behind, "picture.blend", new PanelPoint(500, 0), [new NodeSetting("Mode", new ChoiceSetting("behind")), new NodeSetting("Note", new TextSetting("Größe 🙂"))]) { Muted = true },
                new LookNode(Future, "picture.from-a-newer-hammock", new PanelPoint(500, 240)),
                new LookNode(LookOut, "look.out", new PanelPoint(750, 0)),
            ],
            [
                new LookLink(LayerIn, "Picture", Shadow, "Picture"),
                new LookLink(Shadow, "Shadow", Behind, "Below"),
                new LookLink(LayerIn, "Picture", Behind, "Above"),
                new LookLink(Behind, "Picture", LookOut, "Look"),
            ]);
        unit = unit.SetLook(Title, look);
        return v13 with { Templates = v13.Templates.SetItem(unit.Id, unit) };
    }

    /// <summary>
    /// The format 13 golden project: format 12's, with a back for the unit frame, and two print setups of its own, one
    /// with every setting changed and one Hammock's "One card per page" copied (format 13).
    /// </summary>
    public static Project ProjectV13()
    {
        var v12 = ProjectV12();
        var unit = v12.Templates[new TemplateId(Id(30))] with { Back = CardBack };
        var back = Template.Create("Card back", unit.Size) with { Id = CardBack };
        var shop = new PrintSetup(ShopSheets, "Shop sheets — SRA3")
        {
            Paper = PhysicalSize.Papers.Sra3,
            Orientation = SheetOrientation.Landscape,
            Margins = new PageMargins(Length.Millimetre(10), Length.Millimetre(12.5m), Length.Millimetre(10), Length.Inch(0.5m)),
            Columns = 6,
            Rows = null,
            Spacing = CardSpacing.Gaps,
            Gutter = Length.Millimetre(6),
            Bleed = Length.Millimetre(2),
            Marks = new CropMarks(true, Length.Millimetre(4), Length.Millimetre(2.5m), Length.Point(0.5m)),
            Backs = BackPrinting.LongEdge,
            BackOffsetX = Length.Millimetre(0.4m),
            BackOffsetY = Length.Millimetre(-0.2m),
            Profile = "PSO Coated v3.icc",
            PictureResolution = 350,
            Sets = [v12.Sets[0].Id],
            Only = Condition.Where(Clause.Is(Type.Id, new ChoiceValue("Unit")), new Clause(Cost.Id, Test.LessThan, [new NumberValue(5)])),
            Copies = Cost.Id,
            Slug = true,
        };
        var perCard = PrintSetup.Starting[2] with { Id = PerCard, Name = "Per card (copy)" };
        return v12 with
        {
            Templates = v12.Templates.SetItem(unit.Id, unit).Add(back.Id, back),
            PrintSetups = [shop, perCard],
        };
    }

    /// <summary>
    /// The format 12 golden project: format 11's, with two ruler guides on the unit template, and the background's gradient
    /// blending from its first colour to its second sooner than halfway (format 12).
    /// </summary>
    public static Project ProjectV12()
    {
        var v11 = ProjectV11();
        var unit = v11.Templates[new TemplateId(Id(30))];
        unit = unit with { Guides = [new Guide(GuideAxis.Vertical, Length.Millimetre(5)), new Guide(GuideAxis.Horizontal, Length.Millimetre(12.5m))] };
        unit = unit.UpdateLayer(Background, l =>
        {
            var background = (RectangleLayer)l;
            var gradient = (LinearGradient)background.Fill!;
            return background with { Fill = gradient with { Stops = gradient.Stops.SetItem(0, gradient.Stops[0] with { Midpoint = 0.3 }) } };
        });
        return v11 with { Templates = v11.Templates.SetItem(unit.Id, unit) };
    }

    /// <summary>
    /// The format 11 golden project: format 10's, with space between the paragraphs of the Body style's values, and the
    /// Flavour style's bullets a triangle hanging in a set indent (format 11).
    /// </summary>
    public static Project ProjectV11()
    {
        var v10 = ProjectV10();
        TextStyle Spaced(ParagraphStyleId? id, TextStyle style) =>
            id == Body ? style with { SpaceBetween = Length.Millimetre(1) }
            : id == Flavour ? style with { Bullet = "▸", BulletIndent = Length.Millimetre(2.5m) }
            : style;
        var unit = v10.Templates[new TemplateId(Id(30))].MapParagraphs(p => p with { Style = Spaced(p.Linked, p.Style) });
        return v10 with
        {
            Templates = v10.Templates.SetItem(unit.Id, unit),
            ParagraphStyles = [.. v10.ParagraphStyles.Select(s => s with { Style = Spaced(s.Id, s.Style) })],
        };
    }

    /// <summary>
    /// The format 10 golden project: format 9's, with a glossary of two keywords (one bold in a swatch with another spelling
    /// and a reminder after its first use; one in its own face and colour, never reminded), a grey italic reminder style,
    /// the Body paragraph style as rules text, the unit template showing no reminders, and two text rules (one with its
    /// defaults; one switched off, ignoring capitals, for the unit template only, in a swatch) (format 10).
    /// </summary>
    public static Project ProjectV10()
    {
        var v9 = ProjectV9();
        var unit = v9.Templates[new TemplateId(Id(30))];
        unit = unit.MapParagraphs(p => p.Linked == Body ? p with { Style = p.Style with { RulesText = true } } : p) with { Reminders = false };
        return v9 with
        {
            Templates = v9.Templates.SetItem(unit.Id, unit),
            ParagraphStyles = [.. v9.ParagraphStyles.Select(s => s.Id == Body ? s with { Style = s.Style with { RulesText = true } } : s)],
            Keywords =
            [
                new Keyword(Flying, "Flying", new CharacterStyle(Weight: TextStyle.Bold, Colour: new SwatchColour(Gold)))
                {
                    Spellings = ["flies"],
                    Reminder = "This can't be blocked except by *Flying* or {Mana}.",
                },
                new Keyword(FirstStrike, "First strike", new CharacterStyle("IBM Plex Mono", 900, false, new CmykColour(0, 100, 100, 0)))
                {
                    ShowReminder = ReminderUse.Never,
                },
            ],
            ReminderStyle = new CharacterStyle(Italic: true, Colour: new CmykColour(0, 0, 0, 60)),
            TextRules =
            [
                new TextRule(Brackets, "Text in brackets", @"\([^)]*\)", CharacterStyle.ItalicText),
                new TextRule(Numbers, "Plus and minus numbers", @"[+−-]\d+", new CharacterStyle(Weight: 900, Colour: new SwatchColour(Gold)))
                {
                    IgnoreCase = true,
                    Enabled = false,
                    Templates = [unit.Id],
                },
            ],
        };
    }

    /// <summary>
    /// The format 9 golden project: format 8's, with a picture symbol at its defaults and a drawn one, centred, larger and
    /// tinted, with a shape and a picture inside (format 9).
    /// </summary>
    public static Project ProjectV9()
    {
        var v8 = ProjectV8();
        var mm = (decimal v) => Length.Millimetre(v);
        var arrow = new PathLayer(new LayerId(Id(72)), "Arrow", Transform.Identity, 1, true, false, new SolidPaint(new RgbColour(20, 20, 20)), null,
            new PathGeometry([new PathFigure(LengthPoint.Mm(0, 0), [new LineSegment(LengthPoint.Mm(3, 1.5m)), new LineSegment(LengthPoint.Mm(0, 3))], Closed: true)]));
        var shine = new ImageLayer(new LayerId(Id(73)), "Shine", Transform.At(mm(1), mm(1)), 0.5, true, false, "symbols/shine.png", mm(1), mm(1), ImageFit.Fit);
        return v8 with
        {
            Symbols =
            [
                new Symbol(Mana, "Mana", new PictureArt("symbols/mana.png"), mm(4), mm(4)),
                new Symbol(Tap, "Tap — turn", new DrawnArt([arrow, shine]), mm(3), mm(3)) { Placement = SymbolPlacement.Centred, Scale = 1.25, Tint = true },
            ],
        };
    }

    /// <summary>
    /// The format 8 golden project: format 7's, with paragraph styles and a text frame of three paragraphs, two of them in
    /// a style, with space between them, a line above one and shrinking down to 70% (format 8).
    /// </summary>
    public static Project ProjectV8()
    {
        var v7 = ProjectV7();
        var unit = v7.Templates[new TemplateId(Id(30))];
        var mm = (decimal v) => Length.Millimetre(v);
        var body = new TextStyle("IBM Plex Mono", Length.Point(7.5m), new SwatchColour(Ink), TextAlignment.Justify, 1.25) { SpaceAfter = Length.Point(3) };
        var flavour = new TextStyle("IBM Plex Mono", Length.Point(7), new CmykColour(0, 0, 0, 80), Italic: true)
        {
            SpaceBefore = Length.Point(4.5m),
            Divider = new ParagraphDivider(new SwatchColour(Gold), Length.Point(0.5m), mm(2)),
        };
        var rules = new TextLayer(RulesBox, "Rules", Transform.At(mm(6), mm(60)), 1, true, false,
        [
            new TextParagraph([new FieldText(Keywords.Id)], body with { Weight = TextStyle.Bold, SpaceAfter = Length.Point(1) }),
            new TextParagraph([new FieldText(Rules.Id)], body) { Linked = Body },
            new TextParagraph([new LiteralText("“"), new FieldText(Name.Id), new LiteralText(" was here.”")], flavour) { Linked = Flavour },
        ], new TextFit(VerticalAlignment.Bottom, 0.7), mm(57), mm(28));
        unit = unit.AddLayer(rules);
        return v7 with
        {
            Templates = v7.Templates.SetItem(unit.Id, unit),
            ParagraphStyles = [new ParagraphStyle(Body, "Body", body), new ParagraphStyle(Flavour, "Flavour — italic", flavour)],
        };
    }

    /// <summary>The format 7 golden project: format 6's, with a folder and a layer and a folder shown only on some cards.</summary>
    public static Project ProjectV7()
    {
        var v6 = ProjectV6();
        var unit = v6.Templates[new TemplateId(Id(30))];
        var star = new EllipseLayer(new LayerId(Id(53)), "Star", Transform.At(Length.Millimetre(55), Length.Millimetre(80)), 1, true, false,
            new SolidPaint(new SwatchColour(Gold)), null, Length.Millimetre(4), Length.Millimetre(4));
        unit = unit.AddLayer(GroupLayer.Folder("Decorations", star) with { Id = Decorations });
        unit = unit
            .ShowWhen(Decorations, Condition.Where(new Clause(Type.Id, Test.IsOneOf, [new ChoiceValue("Unit"), new ChoiceValue("Spell")])))
            .ShowWhen(Swirl, Condition.Where(new Clause(Cost.Id, Test.GreaterThan, [new NumberValue(2)])));
        return v6 with { Templates = v6.Templates.SetItem(unit.Id, unit) };
    }

    /// <summary>
    /// The format 6 golden project as Hammock opens it now: format 5's, with a binding of every kind of property. Its
    /// "visible" binding (the gem, on Rare) is a show condition since format 7, and the gem, hidden by its eye but shown by
    /// the binding, has its eye switched on so it still shows on rare cards.
    /// </summary>
    public static Project ProjectV6()
    {
        var v5 = ProjectV5();
        var unit = v5.Templates[new TemplateId(Id(30))] with
        {
            Bindings =
            [
                new Binding(Background, BoundProperty.Fill, Type.Id),
                new Binding(Swirl, BoundProperty.StrokeColour, Name.Id),
                new Binding(Title, BoundProperty.TextColour, Type.Id),
                new Binding(Header, BoundProperty.Opacity, Cost.Id),
            ],
            ShowConditions = [new ShowCondition(Gem, Condition.Where(Clause.Is(Rare.Id, new YesNoValue(true))))],
        };
        unit = unit.UpdateLayer(Gem, l => l with { Visible = true });
        return v5 with { Templates = v5.Templates.SetItem(unit.Id, unit) };
    }

    /// <summary>The format 5 golden project: format 4's, with card art linked by pattern, by hand and placed by hand.</summary>
    public static Project ProjectV5()
    {
        var v4 = ProjectV4();
        var goblin = v4.Cards[new CardId(Id(20))].WithArt(new CardArt(
            new ArtFile("promos/goblin – foil.png", InArtFolder: true), new ArtCrop(LengthPoint.Mm(-2.5m, 0), 0.8)));
        var fireball = v4.Cards[new CardId(Id(21))].WithArt(new CardArt(new ArtFile(@"D:\Other art\fireball.tif", InArtFolder: false)));
        var empty = v4.Cards[new CardId(Id(22))].WithArt(new CardArt(Crop: new ArtCrop(LengthPoint.Mm(0, 1), 1.5)));
        return v4 with
        {
            Art = new ArtSource(@"C:\Users\Lead\Art\Golden game", [new LiteralText("cards/"), new FieldText(Name.Id), new LiteralText(".png")]),
            Cards = v4.Cards.SetItem(goblin.Id, goblin).SetItem(fireball.Id, fireball).SetItem(empty.Id, empty),
        };
    }

    /// <summary>The format 4 golden project: format 3's, with a bold title and an italic cost.</summary>
    public static Project ProjectV4()
    {
        var v3 = ProjectV3();
        var unit = v3.Templates[new TemplateId(Id(30))];
        unit = unit
            .UpdateLayer(Title, l => ((TextLayer)l).WithStyles(s => s with { Weight = TextStyle.Bold }))
            .UpdateLayer(Cost47, l => ((TextLayer)l).WithStyles(s => s with { Weight = 500, Italic = true }));
        return v3 with { Templates = v3.Templates.SetItem(unit.Id, unit) };
    }

    /// <summary>The format 3 golden project: format 2's, plus swatches and layers that use them.</summary>
    public static Project ProjectV3()
    {
        var v2 = ProjectV2();
        var unit = v2.Templates[new TemplateId(Id(30))];
        unit = unit.UpdateLayer(Gem, l => ((RectangleLayer)l) with { Fill = new SolidPaint(new SwatchColour(Gold)) }) with
        {
            Rules = unit.Rules.Add(new VariantRule(Condition.Always, [new SetTextColour(Title, new SwatchColour(Ink))])),
        };
        return v2 with
        {
            Templates = v2.Templates.SetItem(unit.Id, unit),
            Swatches = [new Swatch(Gold, "Gold", new CmykColour(0, 20, 80, 10)), new Swatch(Ink, "Ink — dark", RgbColour.FromHex("#1A1A2E", RgbSpace.AdobeRgb))],
        };
    }

    /// <summary>The format 2 golden project: format 1's, plus templates.</summary>
    public static Project ProjectV2()
    {
        var v1 = ProjectV1();
        var mm = (decimal v) => Length.Millimetre(v);
        var red = new SolidPaint(RgbColour.FromHex("#C0392B"));

        Layer[] layers =
        [
            new RectangleLayer(Background, "Background", new Transform(mm(-3), mm(-3)), 1, true, true,
                new LinearGradient(LengthPoint.Mm(0, 0), LengthPoint.Mm(0, 94),
                    [new GradientStop(0, RgbColour.FromHex("#1A2B3C")), new GradientStop(0.6, RgbColour.FromHex("#00FF80", RgbSpace.AdobeRgb), 0.5), new GradientStop(1, new CmykColour(0, 0, 0, 100))]),
                new Stroke(new SolidPaint(new CmykColour(12.5m, 0, 100, 0)), mm(0.25m), LineJoin.Miter, LineCap.Butt, [mm(1), mm(0.5m)]),
                mm(69), mm(94), mm(3.5m)),
            new GroupLayer(Header, "Header", new Transform(mm(5), mm(4), 15, 1.5, 0.75), 0.8, true, false,
            [
                new EllipseLayer(new LayerId(Id(42)), "Mask", Transform.Identity, 1, true, false, red, null, mm(53), mm(12)),
                new ImageLayer(new LayerId(Id(43)), "Header art", Transform.Identity, 1, true, false, "frames/header.png", mm(53), mm(12), ImageFit.Fill),
            ], Clips: true),
            new PathLayer(Swirl, "Swirl", Transform.At(mm(10), mm(60)), 1, true, false,
                new RadialGradient(LengthPoint.Mm(5, 5), mm(5), [new GradientStop(0, RgbColour.White), new GradientStop(1, RgbColour.Black, 0)]),
                new Stroke(red, mm(0.5m), LineJoin.Round, LineCap.Round),
                new PathGeometry(
                [
                    new PathFigure(LengthPoint.Mm(0, 0), [new LineSegment(LengthPoint.Mm(10, 0)), new CubicSegment(LengthPoint.Mm(12.5m, 0), LengthPoint.Mm(14, 2.25m), LengthPoint.Mm(14, 4))], Closed: true),
                    new PathFigure(LengthPoint.Mm(-1.000001m, 3), [new LineSegment(LengthPoint.Mm(2, 3))], Closed: false),
                ], FillRule.EvenOdd)),
            new ArtFrameLayer(new LayerId(Id(45)), "Art", Transform.At(mm(5), mm(18)), 1, true, false, mm(53), mm(38), ImageFit.Manual, LengthPoint.Mm(-2, 1.5m), 1.25),
            new TextLayer(Title, "Title", Transform.At(mm(6), mm(5)), 1, true, false,
                [new TextParagraph([new FieldText(Name.Id)], new TextStyle("Chakra Petch", Length.Point(10.5m), RgbColour.Black))], TextFit.Default, mm(40), mm(8)),
            new TextLayer(new LayerId(Id(47)), "Cost", Transform.At(mm(50), mm(5)), 1, true, false,
                [new TextParagraph([new LiteralText("Cost: "), new FieldText(Cost.Id), new LiteralText(" ⚡")], new TextStyle("IBM Plex Mono", Length.Point(9), new CmykColour(0, 100, 100, 0), TextAlignment.Centre, 1.15))],
                new TextFit(VerticalAlignment.Middle, 6.0 / 9), mm(8), mm(8)),
            new RectangleLayer(Gem, "Rare gem", Transform.At(mm(30), mm(80)), 1, false, false, red, null, mm(3), mm(3)),
        ];

        VariantRule[] rules =
        [
            new(Condition.Where(Clause.Is(Type.Id, new ChoiceValue("Spell"))),
                [new SetFill(Background, red), new SetTextColour(Title, RgbColour.White)]),
            new(Condition.Where(Clause.Is(Rare.Id, new YesNoValue(true))), [new ShowLayer(Gem, true)]),
            new(Condition.Where(new Clause(Keywords.Id, Test.Contains, [new ChoiceValue("Flying")]), new Clause(Cost.Id, Test.GreaterThan, [new NumberValue(3)])),
                [new SetOpacity(Header, 0.5), new SetStrokePaint(Swirl, new SolidPaint(RgbColour.White)), new SetFill(Swirl, null)]),
            new(Condition.Where(
                    new Clause(Name.Id, Test.IsOneOf, [new TextValue("Goblin"), new TextValue("Fireball")]),
                    new Clause(Cost.Id, Test.IsNot, [new PlaceholderValue("(x)")]),
                    new Clause(Rules.Id, Test.Contains, [new TextValue("draw")]),
                    new Clause(Rules.Id, Test.IsNotEmpty, []),
                    new Clause(Cost.Id, Test.LessThan, [new NumberValue(10)]),
                    new Clause(Cost.Id, Test.LessOrEqual, [new NumberValue(2.50m)]),
                    new Clause(Cost.Id, Test.GreaterOrEqual, [new NumberValue(-1)])),
                [new ShowLayer(Gem, false)]),
            new(Condition.Always, []),
        ];

        var unit = new Template(new TemplateId(Id(30)), "Unit frame", PhysicalSize.Cards.Poker, Template.StandardBleed, Length.Millimetre(4), [.. layers], [.. rules]);
        var spell = Template.Create("Spell frame", PhysicalSize.Cards.Poker) with { Id = new TemplateId(Id(31)) };
        var core = v1.Sets[0] with
        {
            Template = unit.Id,
            TemplateRules = [new TemplateRule(Condition.Where(Clause.Is(Type.Id, new ChoiceValue("Spell")), Clause.IsEmpty(Keywords.Id)), spell.Id)],
        };
        return v1 with
        {
            Sets = v1.Sets.SetItem(0, core),
            Templates = new[] { unit, spell }.ToImmutableSortedDictionary(t => t.Id, t => t),
        };
    }

    /// <summary>The format 1 golden project: fields, sets and cards, no templates.</summary>
    public static Project ProjectV1()
    {
        var core = new CardSet(new SetId(Id(10)), "Core set", PhysicalSize.Cards.Poker);
        var mini = new CardSet(new SetId(Id(11)), "Été — mini", new PhysicalSize(Length.Millimetre(44), Length.Millimetre(67.5m)));
        var goblin = new Card(new CardId(Id(20)), core.Id, ImmutableDictionary<FieldId, FieldValue>.Empty)
            .With(Name.Id, new TextValue("Goblin \"Grin\" Ragà"))
            .With(Cost.Id, new NumberValue(1.50m))
            .With(Type.Id, new ChoiceValue("Unit"))
            .With(Keywords.Id, new MultiChoiceValue(["Guard", "Fast"]))
            .With(Rules.Id, new TextValue("When this enters, draw a card.\nFlavour: 🗡️ sharp."))
            .With(Rare.Id, new YesNoValue(false));
        var fireball = new Card(new CardId(Id(21)), mini.Id, ImmutableDictionary<FieldId, FieldValue>.Empty)
            .With(Name.Id, new TextValue("Fireball"))
            .With(Cost.Id, new PlaceholderValue("(x)"))
            .With(Type.Id, new ChoiceValue("Spell"))
            .With(Rare.Id, new YesNoValue(true));
        var empty = new Card(new CardId(Id(22)), core.Id, ImmutableDictionary<FieldId, FieldValue>.Empty).With(Cost.Id, new NumberValue(-0.25m));
        return new Project(
            "Golden game",
            new Schema([Name, Cost, Type, Keywords, Rules, Rare]),
            [core, mini],
            new[] { goblin, fireball, empty }.ToImmutableSortedDictionary(c => c.Id, c => c));
    }

    /// <summary>
    /// The reference look recipe (ADR 0045): a glow made of a blur and a fill with a carried swatch, a card field read by
    /// name, a note, ports both ways, and a node of a kind this Hammock doesn't know. TestData/recipe-v1 holds it.
    /// </summary>
    public static LookRecipe Recipe()
    {
        var glow = Swatch.Create("Glow", new CmykColour(0, 20, 90, 0)) with { Id = new SwatchId(Id(130)) };
        var power = new RecipeField(new FieldId(Id(131)), "Power", FieldType.Number);
        NodeId inside = new(Id(120)), blur = new(Id(121)), fill = new(Id(122)), field = new(Id(123)), future = new(Id(124)), outside = new(Id(125));
        var graph = new LookGraph(
            [
                new LookNode(inside, LookGraph.GroupInputKind, new PanelPoint(-200, 0)),
                new LookNode(blur, "picture.blur", new PanelPoint(0, 0), [new NodeSetting("Radius", new LengthSetting(Length.Millimetre(1.5m)))]),
                new LookNode(fill, "picture.fill", new PanelPoint(200, 0), [new NodeSetting("Colour", new ColourSetting(new SwatchColour(glow.Id))), new NodeSetting("Opacity", new NumberSetting(80))]),
                new LookNode(field, "card.field", new PanelPoint(0, 160), [new NodeSetting("Field", new FieldSetting(power.Id))]) { Label = "Power — brighter" },
                new LookNode(future, "picture.shimmer", new PanelPoint(400, 160), [new NodeSetting("Speed", new TextSetting("fast"))]) { Muted = true },
                new LookNode(outside, LookGraph.GroupOutputKind, new PanelPoint(600, 0)),
            ],
            [
                new LookLink(inside, "Picture", blur, "Picture"),
                new LookLink(blur, "Picture", fill, "Picture"),
                new LookLink(field, "Number", fill, "Opacity"),
                new LookLink(fill, "Picture", outside, "Glow"),
            ])
        {
            Ports = [new GroupPort("Picture", PortType.Picture, PortDirection.Input), new GroupPort("Glow", PortType.Picture, PortDirection.Output)],
        };
        return new LookRecipe("Golden glow", graph) { Note = "A warm glow, brighter with more power.", Swatches = [glow], Fields = [power] };
    }

    /// <summary>
    /// The reference recipe of format 2: <see cref="Recipe"/> with settings on the group itself, one of them a swatch,
    /// for ports wired inside.
    /// </summary>
    public static LookRecipe RecipeV2()
    {
        var recipe = Recipe();
        var inside = recipe.Graph.Nodes.Single(n => n.Kind == LookGraph.GroupInputKind).Id;
        var (blur, fill) = (recipe.Graph.Nodes.Single(n => n.Kind == "picture.blur").Id, recipe.Graph.Nodes.Single(n => n.Kind == "picture.fill").Id);
        var graph = recipe.Graph with
        {
            Links = [.. recipe.Graph.Links, new LookLink(inside, "Softness", blur, "Radius"), new LookLink(inside, "Tint", fill, "Colour")],
            Ports =
            [
                .. recipe.Graph.Ports.Take(1),
                new GroupPort("Softness", PortType.Length, PortDirection.Input),
                new GroupPort("Tint", PortType.Colour, PortDirection.Input),
                .. recipe.Graph.Ports.Skip(1),
            ],
        };
        return recipe with
        {
            Graph = graph,
            Settings = [new NodeSetting("Softness", new LengthSetting(Length.Millimetre(2))), new NodeSetting("Tint", new ColourSetting(new SwatchColour(recipe.Swatches[0].Id)))],
        };
    }

    /// <summary>
    /// The reference recipe of format 3: <see cref="RecipeV2"/> whose fill is coloured from a picture through a row of colours, and which also takes
    /// points and a row of colours on wires.
    /// </summary>
    public static LookRecipe RecipeV3()
    {
        var recipe = RecipeV2();
        var glow = new SwatchColour(recipe.Swatches[0].Id);
        NodeId paper = new(Id(126)), map = new(Id(127));
        return recipe with
        {
            Graph = recipe.Graph
                .AddNode(new LookNode(paper, "picture.file", new PanelPoint(0, 320), [new NodeSetting("File", new AssetSetting("paper.png"))]))
                .AddNode(new LookNode(map, "colour.gradient-map", new PanelPoint(200, 320),
                    [new NodeSetting("More colours", new ColoursSetting([new PlacedColour(0.3, glow), new PlacedColour(0.6, new RgbColour(0x80, 0x20, 0x10))]))]))
                .Connect(new LookLink(paper, "Picture", map, "Picture")) with
            {
                Ports = [.. recipe.Graph.Ports, new GroupPort("Places", PortType.Points, PortDirection.Input), new GroupPort("Colours", PortType.Colours, PortDirection.Input)],
            },
        };
    }

    private static Guid Id(int n) => Guid.Parse($"01900000-0000-7000-8000-{n:000000000000}");
}
