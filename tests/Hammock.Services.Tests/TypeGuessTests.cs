using System.Globalization;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Services.Csv;

namespace Hammock.Services.Tests;

public sealed class TypeGuessTests
{
    private static FieldType Guess(params string[] values) => TypeGuess.Guess(values, CultureInfo.GetCultureInfo("en-US"), YesNoWords.English);

    [Fact]
    public void Unique_names_are_text() => Assert.Equal(FieldType.Text, Guess("Goblin", "Orc", "Troll", "Elf", "Wolf", "Bear"));

    [Fact]
    public void Numbers_with_a_few_placeholders_are_numbers() => Assert.Equal(FieldType.Number, Guess("1", "2", "(x)", "4", "", "3"));

    [Fact]
    public void Mostly_words_are_not_numbers() => Assert.Equal(FieldType.Text, Guess("1", "lots", "some", "few", "none"));

    [Fact]
    public void A_few_repeated_words_are_a_choice() => Assert.Equal(FieldType.Choice, Guess("Unit", "Spell", "Unit", "Unit", "Spell", "Relic"));

    [Fact]
    public void Lists_from_a_small_vocabulary_are_several_choices() =>
        Assert.Equal(FieldType.MultiChoice, Guess("Fast, Guard", "Guard", "Fast", "Fast, Flying", "Guard, Flying", "Flying", "Fast", "Guard", "Fast, Guard"));

    [Fact]
    public void Lists_that_repeat_are_several_choices_not_one() =>
        Assert.Equal(FieldType.MultiChoice, Guess("Fast, Guard", "", "Guard", "Fast", "Fast, Guard"));

    [Fact]
    public void Yes_and_no_are_yes_no() => Assert.Equal(FieldType.YesNo, Guess("yes", "no", "", "x", "No"));

    [Fact]
    public void Only_ones_and_zeros_are_numbers() => Assert.Equal(FieldType.Number, Guess("1", "0", "1", "1"));

    [Fact]
    public void Text_with_line_breaks_is_multi_line() => Assert.Equal(FieldType.MultilineText, Guess("Draw.\nDiscard.", "Hit."));

    [Fact]
    public void An_empty_column_is_text() => Assert.Equal(FieldType.Text, Guess("", " "));
}
