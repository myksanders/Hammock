using Hammock.Model.Conversion;

namespace Hammock.Model.Tests.Conversion;

public sealed class ChoiceSuggestionsTests
{
    [Theory]
    [InlineData("Unit", " unit ")]
    [InlineData("Unit", "Únit")]
    [InlineData("Unit", "Unit.")]
    [InlineData("Fire Elemental", "fire  elemental")]
    [InlineData("Creature", "Creatrue")]
    [InlineData("Creature", "Creatures")]
    public void Spellings_of_the_same_choice_are_grouped(string a, string b)
    {
        var merge = Assert.Single(ChoiceSuggestions.Find([new(a, 5), new(b, 1)]));

        Assert.Equal(a, merge.Into);
        Assert.Equal([b], merge.From);
    }

    [Theory]
    [InlineData("Unit", "Unity")] // short words: one letter apart is often a different word
    [InlineData("Fire", "Ice")]
    [InlineData("Creature", "Feature")]
    public void Different_choices_are_left_alone(string a, string b) =>
        Assert.Empty(ChoiceSuggestions.Find([new(a, 1), new(b, 1)]));

    [Fact]
    public void The_most_used_spelling_is_suggested()
    {
        var merge = Assert.Single(ChoiceSuggestions.Find([new("unit", 1), new("Unit", 9), new("UNIT", 2)]));

        Assert.Equal("Unit", merge.Into);
        Assert.Equal(["unit", "UNIT"], merge.From);
    }
}
