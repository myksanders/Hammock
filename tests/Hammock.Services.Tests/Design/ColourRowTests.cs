using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;

namespace Hammock.Services.Tests.Design;

public sealed class ColourRowTests
{
    private static readonly Project Empty = Project.Create("Test", "Set");
    private static readonly RgbColour Red = new(255, 0, 0);

    [Fact]
    public void A_colour_added_to_the_bar_is_the_one_already_there()
    {
        var row = new ColourRow(RgbColour.Black, null, new RgbColour(200, 100, 0), []);

        var (between, at) = row.Adding(0.25, Empty);

        Assert.Equal(0, at);
        Assert.Equal([new PlacedColour(0.25, new RgbColour(50, 25, 0))], between);
    }

    [Fact]
    public void Colours_stay_in_order_wherever_one_is_put()
    {
        ValueList<PlacedColour> row = [new PlacedColour(0.2, Red), new PlacedColour(0.8, Red)];

        Assert.Equal(1, ColourRow.Put(row, new PlacedColour(0.5, RgbColour.White)).At);
        Assert.Equal(2, ColourRow.Put(row, new PlacedColour(4, RgbColour.White)).At);
        Assert.Equal([0.2, 0.8, 1], ColourRow.Put(row, new PlacedColour(4, RgbColour.White)).Between.Select(c => c.Place));
    }

    [Fact]
    public void Adding_the_first_colour_to_a_gradient_map_keeps_its_midtones()
    {
        var tinted = new ColourRow(RgbColour.Black, Red, RgbColour.White, []);
        var (between, at) = tinted.Adding(0.75, Empty);
        Assert.Equal([new PlacedColour(0.5, Red), new PlacedColour(0.75, new RgbColour(255, 128, 128))], between);
        Assert.Equal(1, at);

        // A middle grey between black and white changes nothing, so it isn't kept.
        var grey = new ColourRow(RgbColour.Black, new RgbColour(0x80, 0x80, 0x80), RgbColour.White, []);
        Assert.Single(grey.Adding(0.75, Empty).Between);
    }

    [Fact]
    public void Between_ink_and_a_screen_colour_the_nearer_one_is_added()
    {
        var ink = new CmykColour(0, 100, 100, 0);
        Assert.Equal(ink, new ColourRow(ink, null, Red, []).At(0.3, Empty));
        Assert.Equal(Red, new ColourRow(ink, null, Red, []).At(0.7, Empty));
    }

    [Fact]
    public void A_row_without_ends_keeps_its_last_colour_and_reaches_to_both_sides()
    {
        var row = ColourRow.Only([new PlacedColour(0.25, Red), new PlacedColour(0.75, RgbColour.White)]);
        Assert.False(row.HasEnds);
        Assert.True(row.CanRemove);
        Assert.False(ColourRow.Only([new PlacedColour(0.5, Red)]).CanRemove);
        Assert.Equal(Red, row.At(0, Empty));
        Assert.Equal(RgbColour.White, row.At(1, Empty));
        Assert.Equal(1, row.Adding(0.5, Empty).Added);
        Assert.Equal(RgbColour.Black, ColourRow.Only([]).At(0.5, Empty));
    }

    [Fact]
    public void Colours_used_one_by_one_show_side_by_side()
    {
        var row = ColourRow.Only([new PlacedColour(0, Red), new PlacedColour(0.5, RgbColour.White), new PlacedColour(1, RgbColour.Black)]);
        Assert.Equal([(0, 0.25, Red), (0.25, 0.75, RgbColour.White), (0.75, 1, RgbColour.Black)], row.Bands());
    }
}
