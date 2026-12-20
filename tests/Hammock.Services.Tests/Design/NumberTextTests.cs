using System.Globalization;
using Hammock.Services.Design;

namespace Hammock.Services.Tests.Design;

public sealed class NumberTextTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-GB");

    [Theory]
    [InlineData("20 mm", 1, "21 mm")]
    [InlineData("20.37 mm", 1, "21.37 mm")]
    [InlineData("20 mm", 0.1, "20.1 mm")]
    [InlineData("20 mm", -10, "10 mm")]
    [InlineData("45", 15, "60")]
    [InlineData("0.25in", 0.1, "0.35in")]
    [InlineData("-3", 1, "-2")]
    [InlineData("-0.1", 0.1, "0")]
    public void The_first_number_steps_and_the_unit_stays(string text, double by, string expected) =>
        Assert.Equal(expected, NumberText.Step(text, by, double.MinValue, double.MaxValue, English));

    [Fact]
    public void The_number_stays_within_its_limits()
    {
        Assert.Equal("100", NumberText.Step("98", 10, 0, 100, English));
        Assert.Equal("0", NumberText.Step("3", -10, 0, 100, English));
    }

    [Fact]
    public void A_comma_decimal_is_read_and_written_as_the_culture_writes_it()
    {
        var german = CultureInfo.GetCultureInfo("de-DE");

        Assert.Equal("20,6 mm", NumberText.Step("20,5 mm", 0.1, double.MinValue, double.MaxValue, german));
        Assert.Equal("20.6 mm", NumberText.Step("20,5 mm", 0.1, double.MinValue, double.MaxValue, English));
    }

    [Theory]
    [InlineData("")]
    [InlineData("mm")]
    [InlineData(null)]
    public void Text_without_a_number_gives_nothing(string? text) =>
        Assert.Null(NumberText.Step(text, 1, double.MinValue, double.MaxValue, English));
}
