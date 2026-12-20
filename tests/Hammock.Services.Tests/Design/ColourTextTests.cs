using System.Globalization;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Services.Design;

namespace Hammock.Services.Tests.Design;

public sealed class ColourTextTests
{
    private static readonly CultureInfo En = CultureInfo.GetCultureInfo("en-GB");
    private static readonly CultureInfo Fr = CultureInfo.GetCultureInfo("fr-FR");
    private readonly Sample _s = new();

    private Colour? Parse(string text, CultureInfo culture, RgbSpace space = RgbSpace.Srgb) =>
        ColourText.TryParse(text, _s.Document.Current, culture, space, out var c) ? c : null;

    [Fact]
    public void Hex_is_rgb_in_the_space_of_the_colour_being_edited()
    {
        Assert.Equal(RgbColour.FromHex("#FF8800"), Parse("#ff8800", En));
        Assert.Equal(RgbColour.FromHex("#FF8800", RgbSpace.AdobeRgb), Parse("#FF8800", En, RgbSpace.AdobeRgb));
    }

    [Fact]
    public void Four_numbers_are_cmyk_inks_in_the_users_culture()
    {
        Assert.Equal(new CmykColour(0, 20, 80, 10.5m), Parse("0 20 80 10.5", En));
        Assert.Equal(new CmykColour(0, 20, 80, 10.5m), Parse("0; 20; 80; 10,5", Fr));
        Assert.Equal(new CmykColour(0, 20, 80, 10), Parse("0%, 20%, 80%, 10%", En));
    }

    [Theory]
    [InlineData("")]
    [InlineData("#FF88")]
    [InlineData("0 20 80")]
    [InlineData("0 20 80 120")]
    [InlineData("orange")]
    public void Anything_else_is_refused(string text) => Assert.Null(Parse(text, En));

    [Fact]
    public void A_swatch_name_is_that_swatch_and_formats_back_to_its_name()
    {
        var gold = Swatch.Create("Gold", RgbColour.Black);
        _s.Document.Edit("Gold", t => t.AddSwatch(gold));

        Assert.Equal(new SwatchColour(gold.Id), Parse("gold", En));
        Assert.Equal("Gold", ColourText.Format(new SwatchColour(gold.Id), _s.Document.Current, En));
        Assert.Equal("0 20 80 10,5", ColourText.Format(new CmykColour(0, 20, 80, 10.5m), _s.Document.Current, Fr));
        Assert.Equal("#FF8800", ColourText.Format(RgbColour.FromHex("#FF8800"), _s.Document.Current, En));
    }
}
