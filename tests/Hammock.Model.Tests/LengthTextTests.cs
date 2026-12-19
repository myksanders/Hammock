using System.Globalization;
using Hammock.Model.Units;

namespace Hammock.Model.Tests;

public sealed class LengthTextTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    [Theory]
    [InlineData("63 mm", 63_000)]
    [InlineData("63mm", 63_000)]
    [InlineData("  63  MM ", 63_000)]
    [InlineData("6.3 cm", 63_000)]
    [InlineData("1 in", 25_400)]
    [InlineData("1\"", 25_400)]
    [InlineData("72pt", 25_400)]
    [InlineData("6 pc", 25_400)]
    [InlineData("-3 mm", -3_000)]
    [InlineData(".5 mm", 500)]
    [InlineData("63", 63_000)]
    public void Parses_what_designers_type(string text, long micrometres)
    {
        Assert.True(LengthText.TryParse(text, English, LengthUnit.Millimetre, out var length));
        Assert.Equal(Length.FromEmu(micrometres * 36), length);
    }

    [Fact]
    public void A_bare_number_uses_the_default_unit()
    {
        Assert.True(LengthText.TryParse("2.5", English, LengthUnit.Inch, out var length));
        Assert.Equal(Length.Inch(2.5m), length);
    }

    [Fact]
    public void Decimal_commas_work_in_cultures_that_use_them()
    {
        Assert.True(LengthText.TryParse("2,5 mm", German, LengthUnit.Millimetre, out var length));
        Assert.Equal(Length.Millimetre(2.5m), length);
    }

    [Theory]
    [InlineData("1,5 mm")] // in English a comma would be a thousands separator: refused, never read as 15 mm
    [InlineData("1,000 mm")]
    [InlineData("12 px")] // pixels are not physical
    [InlineData("12 furlongs")]
    [InlineData("mm")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("1.2.3 mm")]
    [InlineData("99999999999999999999 mm")]
    [InlineData(null)]
    public void Refuses_anything_that_is_not_a_clear_length(string? text)
    {
        Assert.False(LengthText.TryParse(text, English, LengthUnit.Millimetre, out _));
    }

    [Theory]
    [InlineData(LengthUnit.Millimetre, "63 mm")]
    [InlineData(LengthUnit.Centimetre, "6.3 cm")]
    [InlineData(LengthUnit.Inch, "2.4803 in")]
    [InlineData(LengthUnit.Point, "178.58 pt")]
    [InlineData(LengthUnit.Pica, "14.88 pc")]
    public void Formats_for_display_in_any_unit(LengthUnit unit, string expected)
    {
        Assert.Equal(expected, LengthText.Format(Length.Millimetre(63), unit, English));
    }

    [Fact]
    public void Display_follows_the_culture()
    {
        Assert.Equal("2,5 mm", LengthText.Format(Length.Millimetre(2.5m), LengthUnit.Millimetre, German));
    }

    [Fact]
    public void Exact_text_round_trips_every_length()
    {
        var random = new Random(11);
        for (var i = 0; i < 100_000; i++)
        {
            var original = Length.FromEmu(random.NextInt64(-1_000_000_000_000, 1_000_000_000_000));
            Assert.True(LengthText.TryParse(LengthText.FormatExact(original), CultureInfo.InvariantCulture, LengthUnit.Millimetre, out var parsed));
            Assert.Equal(original, parsed);
        }
    }

    [Fact]
    public void Exact_text_is_readable_for_ordinary_values()
    {
        Assert.Equal("63mm", LengthText.FormatExact(Length.Millimetre(63)));
        Assert.Equal("25.4mm", LengthText.FormatExact(Length.Inch(1)));
        Assert.Equal("0.352778mm", LengthText.FormatExact(Length.Point(1)));
    }
}
