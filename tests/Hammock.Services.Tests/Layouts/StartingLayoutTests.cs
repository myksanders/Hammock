using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Layouts;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests.Layouts;

/// <summary>Starting layouts leaving one project and becoming templates of another (ADR 0056).</summary>
public sealed class StartingLayoutTests : IDisposable
{
    private static readonly byte[] Bytes = [1, 2, 3];

    private readonly TempFolder _temp = new();
    private readonly FieldDef _name = FieldDef.Create("Name", FieldType.Text);
    private readonly FieldDef _cost = FieldDef.Create("Cost", FieldType.Number);
    private readonly FieldDef _realm = FieldDef.Create("Realm", FieldType.Choice, "Ember", "Tide");
    private readonly FieldDef _rules = FieldDef.Create("Rules", FieldType.MultilineText);
    private readonly FieldDef _secret = FieldDef.Create("Secret", FieldType.Text);
    private readonly Swatch _ember = Swatch.Create("Ember", RgbColour.FromHex("#C0392B"));
    private readonly Swatch _tide = Swatch.Create("Tide", RgbColour.FromHex("#2471A3"));
    private readonly Swatch _ink = Swatch.Create("Ink", RgbColour.FromHex("#202030"));
    private readonly Swatch _spare = Swatch.Create("Spare", RgbColour.FromHex("#FF00FF"));

    public void Dispose() => _temp.Dispose();

    private static Length Mm(double mm) => Length.From(mm, LengthUnit.Millimetre);

    // A frame with bleed coloured from Realm, art, a name, rules, and a cost badge that hides without a cost.
    private (Project Project, Template Front) Source()
    {
        var mount = RectangleLayer.Create("Mount", Mm(-3), Mm(-3), Mm(69), Mm(94), new SolidPaint(new SwatchColour(_ember.Id)));
        var art = ArtFrameLayer.Create("Art", Mm(-3), Mm(-3), Mm(69), Mm(50));
        var name = TextLayer.Create("Name", Mm(8), Mm(50), Mm(47), Mm(8), [new FieldText(_name.Id)], TextStyle.Default with { Colour = new SwatchColour(_ink.Id) });
        var rules = TextLayer.Create("Rules", Mm(8), Mm(60), Mm(47), Mm(20), [new FieldText(_rules.Id)]);
        var seal = EllipseLayer.Create("Seal", Mm(4), Mm(4), Mm(10), Mm(10), new SolidPaint(new SwatchColour(_ink.Id)));
        var number = TextLayer.Create("Cost", Mm(4), Mm(5), Mm(10), Mm(8), [new FieldText(_cost.Id)]);
        var badge = GroupLayer.Folder("Cost", seal, number);
        var front = Template.Create("Unit", PhysicalSize.Cards.Poker) with { Layers = [mount, art, name, rules, badge] };
        front = front.Bind(mount.Id, BoundProperty.Fill, _realm.Id).ShowWhen(badge.Id, Condition.Where(new Clause(_cost.Id, Test.IsNotEmpty, [])));
        var project = Project.Create("Mine", "Core") with
        {
            Schema = new Schema([_name, _cost, _realm, _rules, _secret]),
            Swatches = [_ember, _tide, _ink, _spare],
            Templates = Project.Create("x", "x").Templates.Add(front.Id, front),
        };
        var card = Card.Create(project.Sets[0].Id).With(_name.Id, new TextValue("Goblin")).With(_secret.Id, new TextValue("private"));
        return (project with { Cards = project.Cards.Add(card.Id, card) }, front);
    }

    private StartingLayout Make(Func<Template, Template>? change = null)
    {
        var (project, front) = Source();
        project = project with { Templates = project.Templates.SetItem(front.Id, change?.Invoke(front) ?? front) };
        return StartingLayout.Make(project, front.Id, "Bookplate", [KeyValuePair.Create("Marcellus.ttf", Bytes)], _ => null);
    }

    private static Project Other(params FieldDef[] fields) => Project.Create("Other", "Set") with { Schema = new Schema([.. fields]) };

    private static Template Fit(Project project, StartingLayout layout, PhysicalSize? size = null) =>
        LayoutFit.Fit(project, project.Sets[0] with { CardSize = size ?? PhysicalSize.Cards.Poker }, layout, FieldMatching.Suggest(layout, project.Schema), "New").Front;

    // --- Making one ---

    [Fact]
    public void A_layout_holds_only_what_its_template_uses_and_none_of_the_cards()
    {
        var layout = Make();

        Assert.Equal("Bookplate", layout.Name);
        Assert.Equal(["Name", "Cost", "Realm", "Rules"], layout.Fields.Select(f => f.Name));
        Assert.Equal(["Ember", "Tide", "Ink"], layout.Project.Swatches.Select(s => s.Name));
        Assert.Empty(layout.Project.Cards);
        Assert.Equal(["fonts/Marcellus.ttf"], layout.Files.Keys);
    }

    [Fact]
    public void A_layout_survives_its_file_with_its_back_and_sample_card()
    {
        var (project, front) = Source();
        var back = Template.Create("Unit back", front.Size);
        project = project with { Templates = project.Templates.SetItem(front.Id, front with { Back = back.Id }).Add(back.Id, back) };

        var layout = StartingLayout.Read(StartingLayout.Make(
            project, front.Id, "Bookplate", [], _ => null, project.Cards.Values.Single(), KeyValuePair.Create("Goblin.JPG", Bytes)).Write());

        Assert.Equal((front.Id, back.Id), (layout.Front.Id, layout.Back?.Id));
        Assert.Equal("sample.jpg", layout.SampleArt);
        Assert.Equal(new TextValue("Goblin"), layout.Sample?.Get(_name.Id));
        Assert.Null(layout.Sample?.Get(_secret.Id));
    }

    // --- Matching fields ---

    [Fact]
    public void Fields_match_by_name_first_then_by_other_words_for_the_same_thing()
    {
        var title = FieldDef.Create("Card Title", FieldType.Text);
        var mana = FieldDef.Create("MANA", FieldType.Text);
        var element = FieldDef.Create("Element", FieldType.Text);
        var text = FieldDef.Create("Text", FieldType.MultilineText);

        var matches = FieldMatching.Suggest(Make(), new Schema([element, title, mana, text]));

        Assert.Equal([title.Id, mana.Id, element.Id, text.Id], matches.Select(m => m.To));
        var cost = FieldDef.Create("cost", FieldType.Number);
        Assert.Equal(cost.Id, FieldMatching.Suggest(Make(), new Schema([mana, cost]))[1].To);
    }

    [Fact]
    public void The_first_text_field_stands_for_the_name_and_the_only_long_text_for_the_rules()
    {
        var hero = FieldDef.Create("Hero", FieldType.Text);
        var story = FieldDef.Create("Story so far", FieldType.MultilineText);

        var matches = FieldMatching.Suggest(Make(), new Schema([hero, story]));

        Assert.Equal([hero.Id, null, null, story.Id], matches.Select(m => m.To));
        Assert.Equal(MatchKind.LeftOut, matches[1].Kind);
    }

    [Fact]
    public void A_field_that_colours_a_layer_is_never_matched_with_numbers()
    {
        var number = FieldDef.Create("Realm", FieldType.Number);

        Assert.Equal(MatchKind.LeftOut, FieldMatching.Suggest(Make(), new Schema([_name, number])).Single(m => m.Field.Name == "Realm").Kind);
    }

    [Fact]
    public void A_project_without_fields_gets_the_layouts()
    {
        var project = Other();
        var layout = Make();
        var fitted = LayoutFit.Fit(project, project.Sets[0], layout, FieldMatching.Suggest(layout, project.Schema), "New");

        Assert.Equal(["Name", "Cost", "Realm", "Rules"], fitted.Fields.Select(f => f.Name));
        Assert.Equal(["Ember", "Tide"], fitted.Fields[2].Choices);
        Assert.Equal(5, fitted.Front.Layers.Count);
    }

    // --- Fitting ---

    [Fact]
    public void Layers_without_a_field_go_with_the_badge_they_sat_on()
    {
        var fitted = Fit(Other(_name), Make());

        Assert.Equal(["Mount", "Art", "Name"], fitted.Layers.Select(l => l.Name));
        Assert.Empty(fitted.Bindings);
        Assert.Empty(fitted.ShowConditions);
    }

    [Fact]
    public void What_showed_only_while_a_field_was_empty_stays_when_there_is_no_such_field()
    {
        var layout = Make(t => t.ShowWhen(t.Layers[1].Id, Condition.Where(Clause.IsEmpty(_cost.Id))));

        Assert.Contains(Fit(Other(_name), layout).Layers, l => l.Name == "Art");
    }

    [Fact]
    public void A_line_of_two_fields_keeps_the_one_it_has_without_the_words_between()
    {
        ValueList<TextPart> line = [new FieldText(_name.Id), new LiteralText(" · "), new FieldText(_cost.Id)];
        var layout = Make(t => t.UpdateLayer(t.Layers[2].Id, l => ((TextLayer)l) with { Paragraphs = [new TextParagraph(line, TextStyle.Default)] }));

        var text = Assert.IsType<TextLayer>(Fit(Other(_name), layout).Layers.Single(l => l.Name == "Name"));
        Assert.Equal([new FieldText(_name.Id)], text.Parts);

        ValueList<TextPart> other = [new FieldText(_cost.Id), new LiteralText(" · "), new FieldText(_name.Id)];
        layout = Make(t => t.UpdateLayer(t.Layers[2].Id, l => ((TextLayer)l) with { Paragraphs = [new TextParagraph(other, TextStyle.Default)] }));
        text = Assert.IsType<TextLayer>(Fit(Other(_name), layout).Layers.Single(l => l.Name == "Name"));
        Assert.Equal([new FieldText(_name.Id)], text.Parts);
    }

    [Fact]
    public void A_swatch_the_project_has_by_name_keeps_the_projects_colour_and_the_others_are_added()
    {
        var mine = Swatch.Create("ember", RgbColour.FromHex("#FF6600"));
        var project = Other(_name, _realm) with { Swatches = [mine] };
        var layout = Make();

        var fitted = LayoutFit.Fit(project, project.Sets[0], layout, FieldMatching.Suggest(layout, project.Schema), "New");

        Assert.Equal(["Tide", "Ink"], fitted.Swatches.Select(s => s.Name));
        Assert.Equal(new SolidPaint(new SwatchColour(mine.Id)), ((RectangleLayer)fitted.Front.Layers[0]).Fill);
        Assert.Equal(["Ink"], LayoutFit.Fit(Other(_name) with { Swatches = [mine] }, project.Sets[0], layout, FieldMatching.Suggest(layout, new Schema([_name])), "New").Swatches.Select(s => s.Name));
    }

    [Fact]
    public void A_paragraph_style_is_linked_only_where_it_looks_the_same()
    {
        var style = ParagraphStyle.Create("Title", TextStyle.Default with { Size = Length.Point(14) });
        var (project, front) = Source();
        front = front.UpdateLayer(front.Layers[2].Id, l => ((TextLayer)l) with { Paragraphs = [new TextParagraph([new FieldText(_name.Id)], style.Style) { Linked = style.Id }] });
        project = project with { ParagraphStyles = [style], Templates = project.Templates.SetItem(front.Id, front) };
        var layout = StartingLayout.Make(project, front.Id, "Bookplate", [], _ => null);
        ParagraphStyleId? LinkIn(Project into, out FittedLayout fitted)
        {
            fitted = LayoutFit.Fit(into, into.Sets[0], layout, FieldMatching.Suggest(layout, into.Schema), "New");
            return fitted.Front.Paragraphs().First().Linked;
        }

        Assert.Equal(LinkIn(Other(_name), out var added), Assert.Single(added.Styles).Id);
        var same = style with { Id = ParagraphStyleId.New() };
        Assert.Equal(same.Id, LinkIn(Other(_name) with { ParagraphStyles = [same] }, out added));
        Assert.Empty(added.Styles);
        Assert.Null(LinkIn(Other(_name) with { ParagraphStyles = [same with { Style = TextStyle.Default }] }, out added));
        Assert.Equal(14, added.Front.Paragraphs().First().Style.Size.Points);
    }

    // --- Card sizes ---

    [Fact]
    public void A_layout_for_cards_of_its_own_size_is_not_touched()
    {
        var layout = Make();
        var fitted = Fit(Other(_name, _cost, _realm, _rules), layout);

        Assert.Equal(layout.Front.Layers.Select(l => l.Transform), fitted.Layers.Select(l => l.Transform));
        Assert.Equal(layout.Front.Paragraphs().Select(p => p.Style.Size), fitted.Paragraphs().Select(p => p.Style.Size));
    }

    [Fact]
    public void On_a_tarot_card_it_is_scaled_and_centred_with_backgrounds_and_art_reaching_the_edges()
    {
        var fitted = Fit(Other(_name, _cost, _realm, _rules), Make(), PhysicalSize.Cards.Tarot);
        RectD Box(string name) => LayerGeometry.CardBounds(fitted, fitted.Layers.Single(l => l.Name == name).Id);
        static double Pt(double mm) => mm * 72 / 25.4;

        // 63 to 70 mm wide is 10/9; the 88 mm height becomes 97.8, so 11.1 mm of the card is left above and below.
        Assert.Equal(PhysicalSize.Cards.Tarot, fitted.Size);
        var mount = Box("Mount");
        Assert.True(mount.X <= Pt(-3) + 0.01 && mount.Y <= Pt(-3) + 0.01 && mount.Right >= Pt(73) - 0.01 && mount.Bottom >= Pt(123) - 0.01, $"{mount}");
        var art = Box("Art");
        Assert.True(art.Y <= Pt(-3) + 0.01 && art.Right >= Pt(73) - 0.01, $"{art}");
        Assert.Equal(Pt(11.11 + (47 * 10.0 / 9)), art.Bottom, 0.1);
        Assert.Equal(Pt(8 * 10.0 / 9), Box("Name").X, 0.1);
        Assert.Equal(10, fitted.Paragraphs().First().Style.Size.Points);
    }

    [Fact]
    public void On_a_US_poker_card_the_background_fills_the_eighth_of_an_inch_its_printers_ask_for()
    {
        var fitted = Fit(Other(_name, _cost, _realm, _rules), Make(), PhysicalSize.Cards.UsPoker);

        Assert.Equal(Length.Inch(0.125m), fitted.Bleed);
        var mount = LayerGeometry.CardBounds(fitted, fitted.Layers.Single(l => l.Name == "Mount").Id);
        Assert.True(mount.X <= -9 + 0.01 && mount.Y <= -9 + 0.01 && mount.Right >= 180 + 9 - 0.01 && mount.Bottom >= 252 + 9 - 0.01, $"{mount}");
        Assert.Equal(Template.StandardBleed, Fit(Other(_name), Make(), PhysicalSize.Cards.Tarot).Bleed);
    }

    [Fact]
    public void A_sideways_layout_stays_sideways_in_an_upright_set()
    {
        var layout = Make(t => t with { Size = t.Size.Rotated });

        Assert.Equal(PhysicalSize.Cards.Poker.Rotated, Fit(Other(_name), layout).Size);
        Assert.Equal(PhysicalSize.Cards.Tarot.Rotated, Fit(Other(_name), layout, PhysicalSize.Cards.Tarot).Size);
        Assert.False(LayoutFit.IsScaled(layout, CardSet.Create("Set")));
        Assert.True(LayoutFit.IsScaled(layout, CardSet.Create("Set", PhysicalSize.Cards.Tarot)));
    }

    // --- Into a project ---

    [Fact]
    public async Task Adding_a_layout_brings_its_files_and_is_one_undo_step()
    {
        var picture = ImageLayer("oak.png");
        var (project, front) = Source();
        front = front.AddLayer(picture) with { Back = null };
        project = project with { Templates = project.Templates.SetItem(front.Id, front) };
        var layout = StartingLayout.Make(project, front.Id, "Bookplate", [KeyValuePair.Create("Marcellus.ttf", Bytes)], _ => Bytes);
        await using var session = ProjectSession.Create(_temp.Sub("game"), "Game", "Core");
        session.Assets.Add("oak.png", [9, 9]);
        var before = session.Document.Current;

        var added = session.AddLayout(before.Sets[0].Id, layout, FieldMatching.Suggest(layout, before.Schema), "Unit");

        Assert.True(added.FontsAdded);
        Assert.Equal("Marcellus.ttf", Path.GetFileName(Assert.Single(session.Fonts.Files())));
        var template = session.Templates.Get(added.Template);
        Assert.Equal("oak (2).png", template.AllLayers().OfType<ImageLayer>().Single().Asset);
        Assert.Equal(added.Template, session.Document.Current.Sets[0].Template);
        Assert.False(session.AddLayout(before.Sets[0].Id, layout, FieldMatching.Suggest(layout, session.Document.Current.Schema), "Unit").FontsAdded);
        Assert.Equal(["Unit", "Unit 2"], session.Document.Current.Templates.Values.Select(t => t.Name));
        Assert.Equal(3, session.Document.Current.Swatches.Count);

        session.Document.Undo();
        session.Document.Undo();
        Assert.Same(before, session.Document.Current);
    }

    private static ImageLayer ImageLayer(string asset) => new(LayerId.New(), "Frame", Transform.Identity, 1, true, false, asset, Mm(10), Mm(10));

    [Fact]
    public async Task A_template_kept_as_a_layout_comes_back_the_same_in_its_own_project()
    {
        var (project, front) = Source();
        await using var session = ProjectSession.Create(_temp.Sub("game"), "Game", "Core");
        session.Document.Edit("Test", t => t.ReplaceProject(project));

        var layout = StartingLayout.Read(session.MakeLayout(front.Id, "Bookplate", []).Write());
        var added = session.AddLayout(project.Sets[0].Id, layout, FieldMatching.Suggest(layout, project.Schema), "Again");

        var copy = session.Templates.Get(added.Template);
        Assert.Equal(front.AllLayers().Select(l => l with { Id = default }).Where(l => l is not GroupLayer), copy.AllLayers().Select(l => l with { Id = default }).Where(l => l is not GroupLayer));
        Assert.Equal(project.Swatches, session.Document.Current.Swatches);
        Assert.Equal(project.Schema, session.Document.Current.Schema);
    }

    // --- The library ---

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_library_keeps_layouts_by_name_and_replaces_one_of_the_same_name(bool onDisk)
    {
        var folder = onDisk ? _temp.Sub("layouts") : null;
        var library = new LayoutLibrary(folder, () => [Make().Named("Classic").Write()]);
        Assert.Empty(library.Own());

        library.Save(Make().Named("v1.2: gold/silver"));
        library.Save(Make());
        library.Save(Make(t => t with { Reminders = false }).Named("BOOKPLATE"));

        Assert.Equal(["BOOKPLATE", "v1.2: gold/silver"], library.Own().Select(l => l.Layout.Name));
        Assert.False(library.Find(" bookplate ")!.Layout.Front.Reminders);
        Assert.Equal("Classic", Assert.Single(library.Shipped).Layout.Name);
        Assert.Throws<ArgumentException>(() => library.Remove(library.Shipped[0]));

        library.Remove(library.Find("Bookplate")!);
        Assert.Equal("v1.2: gold/silver", Assert.Single(library.Own()).Layout.Name);
        if (folder is not null)
        {
            File.WriteAllText(Path.Combine(folder, "broken" + LayoutLibrary.Extension), "no");
            Assert.Single(library.Own());
            Assert.Equal(1, library.Unreadable);
        }
    }

    [Fact]
    public void A_file_that_is_not_a_layout_says_why()
    {
        Assert.False(Assert.Throws<LayoutUnreadableException>(() => LayoutLibrary.Load(_temp.Sub("missing"))).IsNewer);
        Assert.Throws<LayoutUnreadableException>(() => StartingLayout.Read([1, 2, 3]));
    }
}
