using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

public sealed class SwatchCommandsTests
{
    private readonly Sample _s = new();
    private readonly SwatchCommands _c;

    public SwatchCommandsTests() => _c = new SwatchCommands(_s.Document);

    [Fact]
    public void A_new_swatch_gets_a_free_name_and_undoes_in_one_step()
    {
        _c.Add("Gold", RgbColour.Black);
        var second = _c.Add("gold", RgbColour.White);

        Assert.Equal("gold 2", _s.Document.Current.FindSwatch(second)!.Name);
        _s.Document.Undo();
        Assert.Single(_s.Document.Current.Swatches);
    }

    [Fact]
    public void A_swatch_made_from_a_swatch_colour_takes_its_colour()
    {
        var gold = _c.Add("Gold", new CmykColour(0, 20, 80, 0));

        var copy = _c.Add("Copy", new SwatchColour(gold));

        Assert.Equal(new CmykColour(0, 20, 80, 0), _s.Document.Current.FindSwatch(copy)!.Colour);
    }

    [Fact]
    public void Renaming_recolouring_moving_and_deleting_each_undo()
    {
        var gold = _c.Add("Gold", RgbColour.Black);
        var ink = _c.Add("Ink", RgbColour.Black);

        _c.Rename(gold, " Amber ");
        _c.Recolour(gold, RgbColour.White);
        _c.Move(ink, 0);
        _c.Delete(gold);

        Assert.Equal([ink], _s.Document.Current.Swatches.Select(s => s.Id));
        _s.Document.Undo();
        _s.Document.Undo();
        Assert.Equal(new Swatch(gold, "Amber", RgbColour.White), _s.Document.Current.FindSwatch(gold));
    }
}
