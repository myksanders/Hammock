using Hammock.Model.Templates;
using Hammock.Services.Design;

namespace Hammock.Services.Tests.Design;

public sealed class ColourModelTests
{
    [Theory]
    [InlineData(255, 0, 0, 0, 1, 1)]
    [InlineData(0, 255, 0, 120, 1, 1)]
    [InlineData(0, 0, 255, 240, 1, 1)]
    [InlineData(255, 255, 255, 0, 0, 1)]
    [InlineData(0, 0, 0, 0, 0, 0)]
    [InlineData(128, 64, 64, 0, 0.5, 0.502)]
    public void Rgb_reads_as_hue_saturation_and_brightness(byte r, byte g, byte b, double hue, double saturation, double brightness)
    {
        var hsb = ColourModel.ToHsb(new RgbColour(r, g, b));

        Assert.Equal(hue, hsb.Hue, 1);
        Assert.Equal(saturation, hsb.Saturation, 2);
        Assert.Equal(brightness, hsb.Brightness, 2);
    }

    [Fact]
    public void Every_rgb_colour_survives_a_trip_through_hue_saturation_and_brightness()
    {
        for (var r = 0; r < 256; r += 17)
        {
            for (var g = 0; g < 256; g += 17)
            {
                for (var b = 0; b < 256; b += 17)
                {
                    var colour = new RgbColour((byte)r, (byte)g, (byte)b, RgbSpace.AdobeRgb);
                    Assert.Equal(colour, ColourModel.ToRgb(ColourModel.ToHsb(colour), RgbSpace.AdobeRgb));
                }
            }
        }
    }

    [Theory]
    [InlineData("#000000", 0, 0, 0, 100)]
    [InlineData("#FFFFFF", 0, 0, 0, 0)]
    [InlineData("#FF0000", 0, 100, 100, 0)]
    [InlineData("#00A0E0", 100, 29, 0, 12)]
    public void Rgb_becomes_the_inks_that_show_as_it(string hex, int c, int m, int y, int k) =>
        Assert.Equal(new CmykColour(c, m, y, k), ColourModel.ToCmyk(RgbColour.FromHex(hex)));

    [Fact]
    public void Inks_show_as_the_screen_shows_them()
    {
        Assert.Equal(RgbColour.FromHex("#FF0000"), ColourModel.ToRgb(new CmykColour(0, 100, 100, 0)));
        Assert.Equal(RgbColour.FromHex("#000000"), ColourModel.ToRgb(new CmykColour(0, 0, 0, 100)));
        Assert.Equal(new RgbColour(230, 184, 46), ColourModel.ToRgb(new CmykColour(0, 20, 80, 10)));
    }
}
