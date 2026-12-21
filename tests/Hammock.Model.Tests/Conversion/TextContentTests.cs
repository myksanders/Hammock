using Hammock.Model.Conversion;
using Hammock.Model.Templates;

namespace Hammock.Model.Tests.Conversion;

public sealed class TextContentTests
{
    private static readonly FieldDef Name = FieldDef.Create("Name", FieldType.Text);
    private static readonly FieldDef Cost = FieldDef.Create("Cost", FieldType.Number);
    private static readonly Schema Schema = new([Name, Cost]);

    [Fact]
    public void Fields_in_braces_become_the_cards_fields()
    {
        var reading = TextContent.Parse("{Name} costs {Cost}.", Schema);

        Assert.True(reading.Succeeded);
        Assert.Equal([new FieldText(Name.Id), new LiteralText(" costs "), new FieldText(Cost.Id), new LiteralText(".")], reading.Parts);
    }

    [Fact]
    public void Field_names_match_whatever_their_case_and_spacing()
    {
        Assert.Equal([new FieldText(Cost.Id)], TextContent.Parse("{ cost }", Schema).Parts);
    }

    [Fact]
    public void Doubled_braces_are_braces()
    {
        Assert.Equal([new LiteralText("{Name} is }")], TextContent.Parse("{{Name}} is }", Schema).Parts);
    }

    [Fact]
    public void A_field_that_does_not_exist_is_named_in_the_problem()
    {
        var reading = TextContent.Parse("Power: {Strength}", Schema);

        Assert.False(reading.Succeeded);
        Assert.Equal(TextContentProblem.UnknownField, reading.Problem);
        Assert.Equal("Strength", reading.Field);
    }

    [Fact]
    public void A_brace_left_open_is_a_problem()
    {
        Assert.Equal(TextContentProblem.Unclosed, TextContent.Parse("Cost {Cost", Schema).Problem);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Plain words")]
    [InlineData("{Name}{Cost}")]
    [InlineData("Sets {{braces}} and {Name}")]
    [InlineData("Line one\nline two")]
    public void Typing_back_what_was_shown_gives_the_same_parts(string text)
    {
        var parts = TextContent.Parse(text, Schema).Parts;

        Assert.Equal(parts, TextContent.Parse(TextContent.Format(parts, Schema), Schema).Parts);
        Assert.Equal(text, TextContent.Format(parts, Schema));
    }

    [Fact]
    public void A_field_is_shown_by_its_current_name()
    {
        var renamed = new Schema([Name with { Name = "Title" }, Cost]);

        Assert.Equal("{Title}!", TextContent.Format([new FieldText(Name.Id), new LiteralText("!")], renamed));
    }

    private static bool IsSymbol(string name) => name is "Mana" or "Cost";

    [Fact]
    public void A_symbols_name_in_braces_is_fixed_words_that_show_the_symbol_and_reads_back_the_same()
    {
        var reading = TextContent.Parse("Pay {Mana}: {Name}", Schema, IsSymbol);

        Assert.Equal([new LiteralText("Pay {Mana}: "), new FieldText(Name.Id)], reading.Parts);
        Assert.Equal("Pay {Mana}: {Name}", TextContent.Format(reading.Parts, Schema, IsSymbol));
    }

    [Fact]
    public void A_field_wins_over_a_symbol_of_the_same_name()
    {
        Assert.Equal([new FieldText(Cost.Id)], TextContent.Parse("{Cost}", Schema, IsSymbol).Parts);
        Assert.Equal("{{Cost}}", TextContent.Format([new LiteralText("{Cost}")], Schema, IsSymbol));
    }

    [Fact]
    public void Braces_around_a_name_no_symbol_has_stay_doubled()
    {
        Assert.Equal("{{Fly}} {Mana}", TextContent.Format([new LiteralText("{Fly} {Mana}")], Schema, IsSymbol));
        Assert.Equal(TextContentProblem.UnknownField, TextContent.Parse("{Fly}", Schema, IsSymbol).Problem);
    }
}
