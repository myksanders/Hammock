using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;

namespace Hammock.Model.Tests.Templates;

public sealed class SwatchTests
{
    private readonly Sample _s = new();
    private readonly TemplateSample _t;
    private readonly List<ChangeSet> _changes = [];
    private readonly Swatch _gold = Swatch.Create("Gold", new CmykColour(0, 20, 80, 10));

    public SwatchTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
        _s.Document.Changed += (_, c) => _changes.Add(c);
    }

    private Document Doc => _s.Document;

    private void AddGoldAndUseIt() => Doc.Edit("Gold", t =>
    {
        t.AddSwatch(_gold);
        t.UpdateTemplate(_t.Template.Id, x => x.UpdateLayer(_t.Background.Id, l => ((RectangleLayer)l) with { Fill = new SolidPaint(new SwatchColour(_gold.Id)) }));
    });

    private Paint? BackgroundFill => ((RectangleLayer)Doc.Current.Templates[_t.Template.Id].FindLayer(_t.Background.Id)!).Fill;

    [Fact]
    public void Adding_a_swatch_is_reported_and_undone()
    {
        Doc.Edit("Gold", t => t.AddSwatch(_gold));

        Assert.True(_changes[^1].SwatchesChanged);
        Assert.Equal([_gold], Doc.Current.Swatches);
        Doc.Undo();
        Assert.Empty(Doc.Current.Swatches);
    }

    [Fact]
    public void A_swatch_colour_resolves_to_the_swatch_and_follows_it_when_it_changes()
    {
        AddGoldAndUseIt();
        Assert.Equal(_gold.Colour, Doc.Current.Resolve(new SwatchColour(_gold.Id)));

        var red = RgbColour.FromHex("#C0392B");
        Doc.Edit("Red", t => t.UpdateSwatch(_gold with { Colour = red }));

        Assert.Equal(red, Doc.Current.Resolve(new SwatchColour(_gold.Id)));
        Assert.Empty(_changes[^1].Templates.Changed); // the layers didn't change: the swatch did
    }

    [Fact]
    public void Deleting_a_used_swatch_leaves_its_colour_on_the_layers_that_used_it()
    {
        AddGoldAndUseIt();

        Doc.Edit("Delete", t => t.RemoveSwatch(_gold.Id));

        Assert.Empty(Doc.Current.Swatches);
        Assert.Equal(new SolidPaint(_gold.Colour), BackgroundFill);
        Doc.Undo();
        Assert.Equal(new SolidPaint(new SwatchColour(_gold.Id)), BackgroundFill);
    }

    [Fact]
    public void A_colour_from_a_swatch_that_does_not_exist_is_refused()
    {
        var e = Assert.Throws<InvalidEditException>(() => Doc.Edit("Ghost", t =>
            t.UpdateTemplate(_t.Template.Id, x => x.UpdateLayer(_t.Background.Id, l => ((RectangleLayer)l) with { Fill = new SolidPaint(new SwatchColour(SwatchId.New())) }))));

        Assert.Contains(e.Problems, p => p.Contains("doesn't exist", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" Gold")]
    public void A_swatch_needs_a_tidy_name(string name)
    {
        Assert.Throws<InvalidEditException>(() => Doc.Edit("Bad", t => t.AddSwatch(Swatch.Create(name, RgbColour.Black))));
    }

    [Fact]
    public void Two_swatches_cannot_share_a_name()
    {
        Doc.Edit("Gold", t => t.AddSwatch(_gold));

        Assert.Throws<InvalidEditException>(() => Doc.Edit("Again", t => t.AddSwatch(Swatch.Create("gold", RgbColour.Black))));
    }

    [Fact]
    public void A_swatch_cannot_be_made_of_another_swatch()
    {
        Doc.Edit("Gold", t => t.AddSwatch(_gold));

        Assert.Throws<InvalidEditException>(() => Doc.Edit("Nested", t => t.AddSwatch(Swatch.Create("Copy", new SwatchColour(_gold.Id)))));
    }

    [Fact]
    public void Moving_a_swatch_changes_the_order_only()
    {
        var ink = Swatch.Create("Ink", RgbColour.Black);
        Doc.Edit("Two", t =>
        {
            t.AddSwatch(_gold);
            t.AddSwatch(ink);
        });

        Doc.Edit("Move", t => t.MoveSwatch(ink.Id, 0));

        Assert.Equal([ink, _gold], Doc.Current.Swatches);
        Assert.True(_changes[^1].SwatchesChanged);
    }

    [Fact]
    public void Mapping_colours_that_stay_the_same_keeps_the_very_same_template()
    {
        var template = Doc.Current.Templates[_t.Template.Id];

        Assert.Same(template, template.MapColours(c => c));
    }

    [Fact]
    public void Every_colour_of_a_template_is_found_including_its_rules()
    {
        var template = Doc.Current.Templates[_t.Template.Id];
        var swatch = new SwatchColour(SwatchId.New());
        var withRule = template with { Rules = [new VariantRule(Condition.Always, [new SetTextColour(_t.Title.Id, swatch)])] };

        Assert.Contains(swatch, withRule.Colours());
        Assert.Contains(RgbColour.White, withRule.Colours());
    }
}
