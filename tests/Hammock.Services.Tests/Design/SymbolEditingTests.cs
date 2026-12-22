using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests.Design;

/// <summary>Editing drawn symbols in place (decision Q, canvas batch step 10, ADR 0038).</summary>
public sealed class SymbolEditingTests
{
    private const double Reach = 2;

    private readonly Sample _s = new();
    private readonly TemplateCommands _c;
    private readonly SymbolCommands _symbols;
    private readonly DesignSession _template;
    private readonly SymbolId _symbol;

    public SymbolEditingTests()
    {
        _c = new TemplateCommands(_s.Document);
        _symbols = new SymbolCommands(_s.Document);
        var id = _c.NewTemplate(_s.Set, "Frame");
        _template = new DesignSession(_c, id, Names);
        var square = Draw(_template, DesignTool.Rectangle, 40, 40, 10, 10);
        _symbol = _symbols.FromLayers(id, [square], "Gem");
    }

    private static LayerNames Names => new("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text");

    private Symbol Symbol => _s.Document.Current.FindSymbol(_symbol)!;

    private ValueList<Layer> Drawing => ((DrawnArt)Symbol.Art).Layers;

    private static LayerId Draw(DesignSession d, DesignTool tool, double x, double y, double w, double h)
    {
        d.Tool = tool;
        d.Press(new PointD(x, y), DragKeys.None, Reach);
        d.DragTo(new PointD(x + w, y + h), DragKeys.None, Reach);
        d.Release();
        return d.Selection.Count > 0 ? d.Selection[^1] : default;
    }

    [Fact]
    public void A_drawn_symbol_opens_as_a_template_of_its_own_box_and_layers()
    {
        var d = new DesignSession(_c, SymbolDrawings.ViewOf(_symbol), Names);

        Assert.Equal("Gem", d.Template.Name);
        Assert.Equal((Symbol.Width, Symbol.Height, Length.Zero), (d.Template.Size.Width, d.Template.Size.Height, d.Template.Bleed));
        Assert.Equal(Drawing, d.Template.Layers);
    }

    [Fact]
    public void Drawing_moving_and_undoing_in_a_symbol_change_the_symbol_itself()
    {
        var d = new DesignSession(_c, SymbolDrawings.ViewOf(_symbol), Names);
        var square = Drawing.Single().Id;

        Draw(d, DesignTool.Ellipse, 2, 2, 4, 4);
        Assert.Equal(2, Drawing.Count);
        Assert.IsType<EllipseLayer>(Drawing[1]);

        d.Tool = DesignTool.Select;
        d.Select([square]);
        d.Nudge(1, 0);
        Assert.Equal(1, Drawing.Single(l => l.Id == square).Transform.X.Points, 6);

        _s.Document.Undo();
        _s.Document.Undo();
        Assert.Single(Drawing);
    }

    [Fact]
    public void Swatches_become_plain_colours_and_text_card_data_or_guides_are_refused()
    {
        var d = new DesignSession(_c, SymbolDrawings.ViewOf(_symbol), Names);
        var square = Drawing.Single().Id;
        var gold = Swatch.Create("Gold", new CmykColour(0, 20, 80, 10));
        _s.Document.Edit("Gold", t => t.AddSwatch(gold));
        d.Select([square]);

        d.SetFill(new SolidPaint(new SwatchColour(gold.Id)));
        Assert.Equal(new SolidPaint(new CmykColour(0, 20, 80, 10)), ((ShapeLayer)Drawing.Single()).Fill);

        Draw(d, DesignTool.Text, 1, 1, 5, 5);
        Assert.DoesNotContain(Drawing, l => l is TextLayer);

        Assert.Throws<InvalidEditException>(() => _c.Bind(d.TemplateId, square, BoundProperty.Opacity, _s.Cost.Id));
        Assert.Throws<InvalidEditException>(() => _c.Apply(EditLabels.AddGuide, d.TemplateId, t => t with { Guides = [new Guide(GuideAxis.Vertical, Length.Point(2))] }));
    }

    [Fact]
    public void A_picture_symbol_has_no_drawing_to_open()
    {
        var picture = _symbols.AddPicture("icons/gem.png", "Gem picture", Length.Point(10), Length.Point(10));

        Assert.Null(SymbolDrawings.View(_s.Document.Current, SymbolDrawings.ViewOf(picture)));
        Assert.Throws<KeyNotFoundException>(() => _c.Get(SymbolDrawings.ViewOf(picture)));
    }
}
