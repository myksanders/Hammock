using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Model.Units;
using Hammock.Services.Editing;
using Hammock.Services.Snapshots;

namespace Hammock.Services.Tests;

public sealed class SymbolCommandsTests
{
    private static readonly Length Four = Length.Millimetre(4);

    private readonly Sample _s = new();
    private readonly TemplateSample _t;
    private readonly SymbolCommands _c;

    public SymbolCommandsTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
        _c = new SymbolCommands(_s.Document);
    }

    private Project P => _s.Document.Current;

    [Fact]
    public void A_picture_becomes_a_symbol_at_its_natural_size_in_one_undo_step()
    {
        var id = _c.AddPicture("mana.png", "Mana", Four, Length.Millimetre(2));

        var symbol = P.FindSymbol(id)!;
        Assert.Equal("Mana", symbol.Name);
        Assert.Equal(new PictureArt("mana.png"), symbol.Art);
        Assert.Equal((Four, Length.Millimetre(2)), (symbol.Width, symbol.Height));
        Assert.Equal((SymbolPlacement.Baseline, 1.0, false), (symbol.Placement, symbol.Scale, symbol.Tint));
        Assert.Same(symbol, P.FindSymbol("MANA"));
        Assert.Equal(EditLabels.AddSymbol, _s.Document.UndoLabel);

        _s.Document.Undo();
        Assert.Empty(P.Symbols);
    }

    [Fact]
    public void A_new_symbol_gets_a_free_name_without_braces()
    {
        _c.AddPicture("a.png", "Mana", Four, Four);

        Assert.Equal("mana 2", _c.FreeName("mana"));
        Assert.Equal("Tap", _c.FreeName("{Tap}"));
        Assert.Equal("two lines", _c.FreeName("two\nlines"));
        Assert.Equal("Symbol", _c.FreeName(" {} "));
    }

    [Fact]
    public void A_drawing_becomes_a_symbol_in_plain_colours()
    {
        var gold = Swatch.Create("Gold", new RgbColour(200, 160, 0));
        _s.Document.Edit("Add swatch", t => t.AddSwatch(gold));
        var dot = EllipseLayer.Create("Dot", Length.Zero, Length.Zero, Four, Four, new SolidPaint(new SwatchColour(gold.Id)));

        var id = _c.AddDrawing(GroupLayer.Create("tap.svg", dot), "Tap", Four, Four);

        var drawn = Assert.IsType<DrawnArt>(P.FindSymbol(id)!.Art);
        var layer = Assert.IsType<EllipseLayer>(Assert.Single(drawn.Layers));
        Assert.Equal(new SolidPaint(new RgbColour(200, 160, 0)), layer.Fill);
    }

    [Fact]
    public void Selected_shapes_become_a_symbol_in_a_box_just_around_them_and_the_template_is_unchanged()
    {
        var a = EllipseLayer.Create("A", Length.Millimetre(10), Length.Millimetre(20), Four, Four, new SolidPaint(RgbColour.Black));
        var b = RectangleLayer.Create("B", Length.Millimetre(16), Length.Millimetre(22), Four, Four, new SolidPaint(RgbColour.Black));
        _s.Document.Edit("Add", t => t.UpdateTemplate(_t.Template.Id, x => x.AddLayer(a).AddLayer(b)));
        var before = P.Templates[_t.Template.Id];

        Assert.True(_c.CanMakeFrom(_t.Template.Id, [a.Id, b.Id]));
        var id = _c.FromLayers(_t.Template.Id, [a.Id, b.Id], "Pair");

        var symbol = P.FindSymbol(id)!;
        Assert.Equal(10, symbol.Width.Millimetres, 6);
        Assert.Equal(6, symbol.Height.Millimetres, 6);
        var layers = Assert.IsType<DrawnArt>(symbol.Art).Layers;
        Assert.Equal(2, layers.Count);
        Assert.Equal((0.0, 0.0), (layers[0].Transform.X.Millimetres, layers[0].Transform.Y.Millimetres));
        Assert.Equal((6.0, 2.0), (layers[1].Transform.X.Millimetres, layers[1].Transform.Y.Millimetres));
        Assert.DoesNotContain(layers, l => l.Id == a.Id || l.Id == b.Id);
        Assert.Same(before, P.Templates[_t.Template.Id]);
    }

    [Fact]
    public void A_shape_in_a_group_keeps_its_groups_placement()
    {
        var dot = EllipseLayer.Create("Dot", Length.Millimetre(1), Length.Millimetre(1), Four, Four, new SolidPaint(RgbColour.Black));
        var group = GroupLayer.Create("G", dot) with { Transform = Transform.At(Length.Millimetre(30), Length.Millimetre(40)) };
        _s.Document.Edit("Add", t => t.UpdateTemplate(_t.Template.Id, x => x.AddLayer(group)));

        var id = _c.FromLayers(_t.Template.Id, [dot.Id], "Dot");

        var outer = Assert.IsType<GroupLayer>(Assert.Single(Assert.IsType<DrawnArt>(P.FindSymbol(id)!.Art).Layers));
        Assert.Equal((-1.0, -1.0), (outer.Transform.X.Millimetres, outer.Transform.Y.Millimetres));
        Assert.Equal(Length.Millimetre(1), Assert.Single(outer.Layers).Transform.X);
    }

    [Fact]
    public void Text_frames_cant_become_symbols()
    {
        Assert.False(_c.CanMakeFrom(_t.Template.Id, [_t.Title.Id]));
        Assert.False(_c.CanMakeFrom(_t.Template.Id, []));
        Assert.Throws<ArgumentException>(() => _c.FromLayers(_t.Template.Id, [_t.Title.Id], "Title"));
    }

    [Fact]
    public void A_symbol_is_renamed_placed_sized_tinted_moved_and_deleted_one_undo_step_each()
    {
        var mana = _c.AddPicture("mana.png", "Mana", Four, Four);
        var tap = _c.AddPicture("tap.png", "Tap", Four, Four);

        _c.Rename(mana, " Energy ");
        _c.SetPlacement(mana, SymbolPlacement.Centred);
        _c.SetScale(mana, 1.25);
        _c.SetTint(mana, true);
        var symbol = P.FindSymbol(mana)!;
        Assert.Equal(("Energy", SymbolPlacement.Centred, 1.25, true), (symbol.Name, symbol.Placement, symbol.Scale, symbol.Tint));

        _c.Move(tap, 0);
        Assert.Equal([tap, mana], P.Symbols.Select(s => s.Id));

        _c.Delete(mana);
        Assert.Null(P.FindSymbol(mana));
        Assert.Equal(EditLabels.DeleteSymbol, _s.Document.UndoLabel);
        _s.Document.Undo();
        Assert.NotNull(P.FindSymbol(mana));
    }

    [Fact]
    public void A_change_that_changes_nothing_isnt_an_edit()
    {
        var mana = _c.AddPicture("mana.png", "Mana", Four, Four);

        _c.SetScale(mana, 1);

        Assert.Equal(EditLabels.AddSymbol, _s.Document.UndoLabel);
    }

    [Fact]
    public void A_name_another_symbol_has_is_refused()
    {
        _c.AddPicture("mana.png", "Mana", Four, Four);
        var tap = _c.AddPicture("tap.png", "Tap", Four, Four);

        Assert.Throws<InvalidEditException>(() => _c.Rename(tap, "mana"));
        Assert.Equal("Tap", P.FindSymbol(tap)!.Name);
    }

    [Fact]
    public void A_snapshot_summary_says_the_symbols_changed()
    {
        var before = P;
        _c.AddPicture("mana.png", "Mana", Four, Four);

        Assert.True(ChangeSummary.Between(before, P).SymbolsChanged);
    }
}
