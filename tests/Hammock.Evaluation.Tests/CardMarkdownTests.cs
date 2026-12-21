using Hammock.Evaluation;

namespace Hammock.Evaluation.Tests;

public sealed class CardMarkdownTests
{
    private const Emphasis I = Emphasis.Italic;
    private const Emphasis B = Emphasis.Strong;
    private const Emphasis S = Emphasis.Strikethrough;
    private const Emphasis N = Emphasis.None;

    [Fact]
    public void Plain_words_are_one_plain_run()
    {
        Assert.Equal([new TextRun("Draw an extra card.", N)], CardMarkdown.Read("Draw an extra card."));
    }

    [Fact]
    public void Nothing_gives_no_runs()
    {
        Assert.Empty(CardMarkdown.Read(string.Empty));
    }

    [Fact]
    public void Stars_and_underscores_make_italic_and_bold()
    {
        Assert.Equal(
            [new("Gain ", N), new("+5 ATK", B), new(", then ", N), new("discard", I), new(" or ", N), new("draw", I), new(".", N)],
            CardMarkdown.Read("Gain **+5 ATK**, then *discard* or _draw_."));
    }

    [Fact]
    public void Three_stars_make_bold_italic()
    {
        Assert.Equal([new TextRun("Both", B | I)], CardMarkdown.Read("***Both***"));
    }

    [Fact]
    public void Emphasis_nests()
    {
        Assert.Equal(
            [new("Flying ", I), new("and", I | B), new(" more", I)],
            CardMarkdown.Read("*Flying **and** more*"));
    }

    [Fact]
    public void Two_tildes_strike_words_through()
    {
        Assert.Equal([new("Cost ", N), new("3", S), new(" 2", N)], CardMarkdown.Read("Cost ~~3~~ 2"));
    }

    [Theory]
    [InlineData("snake_case_name")] // underscores inside a word aren't emphasis
    [InlineData("2 * 3 * 4")] // stars with spaces around them aren't either
    [InlineData("a * lone star")]
    [InlineData("**not closed")]
    [InlineData("{Flying}")] // symbols are left for the symbol rules
    [InlineData("Add 3 attack (x).")]
    public void What_isnt_emphasis_shows_as_typed(string typed)
    {
        Assert.Equal([new TextRun(typed, N)], CardMarkdown.Read(typed));
    }

    [Theory]
    [InlineData("1. Draw a card")]
    [InlineData("- Discard your hand")]
    [InlineData("+ 2 Movement")]
    [InlineData("# 3 targets")]
    [InlineData("> Quoted")]
    [InlineData("<b>Bold?</b>")]
    [InlineData("---")]
    public void Block_syntax_and_html_show_as_typed(string typed)
    {
        Assert.Equal(typed, Plain(typed));
    }

    [Fact]
    public void Leading_spaces_dont_make_code()
    {
        Assert.Equal([new TextRun("Indented words", N)], CardMarkdown.Read("    Indented words"));
    }

    [Fact]
    public void An_underline_of_dashes_doesnt_make_a_heading()
    {
        Assert.Equal("Rules\n---", Plain("Rules\n---"));
    }

    [Fact]
    public void A_backslash_shows_the_character_after_it()
    {
        Assert.Equal([new TextRun("*Not italic* and 2*3", N)], CardMarkdown.Read(@"\*Not italic\* and 2\*3"));
    }

    [Fact]
    public void Code_spans_show_their_words_unread()
    {
        Assert.Equal([new TextRun("Type **this**", N)], CardMarkdown.Read("Type `**this**`"));
    }

    [Fact]
    public void Character_references_become_their_characters()
    {
        Assert.Equal("Fish & Chips ©", Plain("Fish &amp; Chips &copy;"));
    }

    [Fact]
    public void Links_show_their_text()
    {
        Assert.Equal([new("See ", N), new("the rules", I)], CardMarkdown.Read("See [*the rules*](https://example.com)"));
        Assert.Equal("Go to https://example.com", Plain("Go to <https://example.com>"));
    }

    [Theory]
    [InlineData("Line one\nLine two")]
    [InlineData("Line one\r\nLine two")]
    [InlineData("Line one\rLine two")]
    public void A_line_break_typed_in_a_cell_stays(string typed)
    {
        Assert.Equal("Line one\nLine two", Plain(typed));
    }

    [Fact]
    public void A_blank_line_starts_a_new_paragraph()
    {
        Assert.Equal("Rules.\n\nFlavour.", Plain("Rules.\n\n\nFlavour."));
    }

    [Fact]
    public void Emphasis_carries_across_a_line_break()
    {
        Assert.Equal([new TextRun("one\ntwo", I)], CardMarkdown.Read("*one\ntwo*"));
    }

    private static string Plain(string markdown) => string.Concat(CardMarkdown.Read(markdown).Select(r => r.Text));
}
