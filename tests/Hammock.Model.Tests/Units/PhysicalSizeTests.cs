using Hammock.Model.Units;

namespace Hammock.Model.Tests;

public sealed class PhysicalSizeTests
{
    [Fact]
    public void Poker_cards_are_63_by_88_mm_and_portrait()
    {
        var poker = PhysicalSize.Cards.Poker;

        Assert.Equal(Length.Millimetre(63), poker.Width);
        Assert.Equal(Length.Millimetre(88), poker.Height);
        Assert.True(poker.IsPortrait);
        Assert.False(poker.Rotated.IsPortrait);
    }

    [Fact]
    public void Sizes_must_be_positive()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhysicalSize(Length.Zero, Length.Millimetre(88)));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PhysicalSize(Length.Millimetre(63), Length.Millimetre(-1)));
    }

    [Fact]
    public void Sizes_compare_by_value()
    {
        Assert.Equal(PhysicalSize.Cards.Poker, new PhysicalSize(Length.From(6.3m, LengthUnit.Centimetre), Length.From(8.8m, LengthUnit.Centimetre)));
    }
}
