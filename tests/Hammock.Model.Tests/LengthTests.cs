using Hammock.Model.Units;

namespace Hammock.Model.Tests;

public sealed class LengthTests
{
    [Fact]
    public void Millimetres_points_picas_and_inches_agree_exactly()
    {
        Assert.Equal(Length.Inch(1), Length.Millimetre(25.4m));
        Assert.Equal(Length.Inch(1), Length.Point(72));
        Assert.Equal(Length.Point(12), Length.From(1, LengthUnit.Pica));
        Assert.Equal(Length.From(1, LengthUnit.Centimetre), Length.Millimetre(10));
    }

    [Fact]
    public void Converting_back_and_forth_never_drifts()
    {
        // With doubles, 1 mm → inches → mm gives 0.9999999999999999 mm.
        var oneMm = Length.Millimetre(1);
        var viaInches = Length.Inch(oneMm.In(LengthUnit.Inch));

        Assert.Equal(oneMm, viaInches);
        Assert.Equal(1m, viaInches.In(LengthUnit.Millimetre));
    }

    [Theory]
    [InlineData("0.1")]
    [InlineData("63")]
    [InlineData("88.9")]
    [InlineData("0.001")]
    public void Decimal_millimetres_are_stored_exactly(string mm)
    {
        var value = decimal.Parse(mm, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(value, Length.Millimetre(value).In(LengthUnit.Millimetre));
    }

    [Fact]
    public void Adding_and_subtracting_is_exact()
    {
        var bleed = Length.Millimetre(3);
        var trim = Length.Millimetre(63);

        Assert.Equal(Length.Millimetre(69), trim + bleed + bleed);
        Assert.Equal(trim, trim + bleed - bleed);
        Assert.Equal(Length.Millimetre(-3), -bleed);
    }

    [Fact]
    public void Scaling_rounds_to_the_nearest_emu()
    {
        var third = Length.Millimetre(1) / 3;

        Assert.Equal(12_000, third.Emu);
        Assert.Equal(Length.Millimetre(1.5m), Length.Millimetre(1) * 1.5);
        Assert.Equal(Length.Millimetre(1.5m), 1.5 * Length.Millimetre(1));
    }

    [Fact]
    public void Ratio_of_two_lengths_is_a_plain_number()
    {
        var sheet = Length.Millimetre(297);
        var cardWithGutter = Length.Millimetre(66);

        Assert.Equal(4, (int)(sheet / cardWithGutter));
    }

    [Fact]
    public void Comparisons_follow_the_physical_length()
    {
        Assert.True(Length.Inch(1) > Length.Millimetre(25));
        Assert.True(Length.Point(72) >= Length.Inch(1));
        Assert.Equal(Length.Millimetre(25), Length.Min(Length.Inch(1), Length.Millimetre(25)));
        Assert.Equal(Length.Inch(1), Length.Max(Length.Inch(1), Length.Millimetre(25)));
        Assert.Equal(Length.Millimetre(2), Length.Millimetre(-2).Abs());
        Assert.Equal([Length.Millimetre(1), Length.Point(5), Length.Inch(1)], new[] { Length.Inch(1), Length.Millimetre(1), Length.Point(5) }.Order());
    }

    [Fact]
    public void Unusable_values_are_refused()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.From(double.NaN, LengthUnit.Millimetre));
        Assert.Throws<ArgumentOutOfRangeException>(() => Length.Millimetre(1) * double.PositiveInfinity);
        Assert.Throws<DivideByZeroException>(() => Length.Millimetre(1) / 0.0);
        Assert.Throws<DivideByZeroException>(() => Length.Millimetre(1) / Length.Zero);
        Assert.Throws<OverflowException>(() => Length.FromEmu(long.MaxValue) + Length.FromEmu(1));
    }

    [Fact]
    public void Equal_lengths_have_equal_hash_codes()
    {
        Assert.Equal(Length.Inch(1).GetHashCode(), Length.Point(72).GetHashCode());
        Assert.Single(new HashSet<Length> { Length.Inch(1), Length.Point(72), Length.Millimetre(25.4m) });
    }

    [Fact]
    public void Rendering_values_in_points_are_close_to_exact()
    {
        Assert.Equal(178.582677, Length.Millimetre(63).Points, 6);
        Assert.Equal(63.0, Length.Millimetre(63).Millimetres);
    }
}
