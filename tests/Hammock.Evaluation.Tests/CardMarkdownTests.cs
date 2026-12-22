using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;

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
    [InlineData("+ 2 Movement")]
    [InlineData("* See the rules")]
    [InlineData("\\- Discard your hand")]
    [InlineData("# 3 targets")]
    [InlineData("> Quoted")]
    [InlineData("<b>Bold?</b>")]
    [InlineData("---")]
    public void Block_syntax_and_html_show_as_typed(string typed)
    {
        Assert.Equal(typed.TrimStart('\\'), Plain(typed));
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
        // A run of its own, marked, so keywords are never looked for in it (ADR 0031).
        Assert.Equal([new TextRun("Type ", N), new TextRun("**this**", N) { Verbatim = true }], CardMarkdown.Read("Type `**this**`"));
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
    public void Each_line_typed_is_a_paragraph_and_a_blank_line_an_empty_one()
    {
        Assert.Equal(
            [new TextRun("Rules.", N), TextRun.Paragraph(ParagraphMark.Paragraph), TextRun.Paragraph(ParagraphMark.Paragraph), new TextRun("Flavour.", N), TextRun.Paragraph(ParagraphMark.Paragraph), new TextRun("More.", N)],
            CardMarkdown.Read("Rules.\n\nFlavour.\nMore."));
        Assert.Equal(CardMarkdown.Read("Rules.\n\nFlavour.\nMore."), CardMarkdown.Read("Rules.\r\n\r\nFlavour.\r\nMore."));
    }

    [Theory]
    [InlineData("one\\\ntwo")]
    [InlineData("one  \ntwo")]
    [InlineData("one\\\r\ntwo")] // as Shift+Enter types it on Windows
    public void A_backslash_or_two_spaces_at_a_line_end_break_the_line_inside_the_paragraph(string typed)
    {
        Assert.Equal([new TextRun("one\ntwo", N)], CardMarkdown.Read(typed));
    }

    [Fact]
    public void Emphasis_carries_across_a_line_break_and_a_new_paragraph()
    {
        Assert.Equal([new TextRun("one\ntwo", I)], CardMarkdown.Read("*one\\\ntwo*"));
        Assert.Equal([new TextRun("one", I), TextRun.Paragraph(ParagraphMark.Paragraph), new TextRun("two", I)], CardMarkdown.Read("*one\ntwo*"));
    }

    [Fact]
    public void Dash_lines_are_bullets_and_a_line_after_one_a_plain_paragraph()
    {
        Assert.Equal(
            [
                new TextRun("Choose one:", N),
                TextRun.Paragraph(ParagraphMark.Bullet), new TextRun("Draw a card", N),
                TextRun.Paragraph(ParagraphMark.Bullet), new TextRun("Gain ", N), new TextRun("2", B),
                TextRun.Paragraph(ParagraphMark.Paragraph), new TextRun("Then discard.", N),
            ],
            CardMarkdown.Read("Choose one:\n- Draw a card\n- Gain **2**\nThen discard."));
    }

    [Fact]
    public void A_bullet_first_in_the_text_is_marked_and_an_empty_one_stays()
    {
        Assert.Equal(
            [TextRun.Paragraph(ParagraphMark.Bullet), new TextRun("One", N), TextRun.Paragraph(ParagraphMark.Bullet)],
            CardMarkdown.Read("- One\n-"));
    }

    private static string Plain(string markdown) => string.Concat(CardMarkdown.Read(markdown).Select(r => r.Text));

    private static readonly InlineSymbol Mana = new("Mana", "symbols/mana.png", [], Length.Millimetre(4), Length.Millimetre(4), SymbolPlacement.Baseline, 1, false);

    private static InlineSymbol? Library(string name) => string.Equals(name, "mana", StringComparison.OrdinalIgnoreCase) ? Mana : null;

    [Fact]
    public void A_name_in_braces_is_a_symbol_whose_run_keeps_the_typed_text()
    {
        Assert.Equal(
            [new("Pay ", N), new("{Mana}", N) { Symbol = Mana }, new(" twice.", N)],
            CardMarkdown.Read("Pay {Mana} twice.", Library));
    }

    [Fact]
    public void Symbols_next_to_each_other_are_runs_of_their_own()
    {
        Assert.Equal([new("{mana}", N) { Symbol = Mana }, new("{ Mana }", N) { Symbol = Mana }], CardMarkdown.Read("{mana}{ Mana }", Library));
    }

    [Fact]
    public void A_symbol_takes_the_emphasis_around_it()
    {
        Assert.Equal([new("Pay ", B), new("{Mana}", B) { Symbol = Mana }], CardMarkdown.Read("**Pay {Mana}**", Library));
    }

    [Fact]
    public void A_name_no_symbol_has_is_flagged_as_typed()
    {
        Assert.Equal([new("Has ", N), new("{Flying}", N) { Unknown = true }, new(".", N)], CardMarkdown.Read("Has {Flying}.", Library));
    }

    [Fact]
    public void An_escaped_brace_is_only_text()
    {
        Assert.Equal("Pay {Mana}.", string.Concat(CardMarkdown.Read(@"Pay \{Mana}.", Library).Select(r => r.Text)));
        Assert.All(CardMarkdown.Read(@"Pay \{Mana}.", Library), r => Assert.True(r.Symbol is null && !r.Unknown));
    }

    [Fact]
    public void Without_a_library_braces_are_plain_text()
    {
        Assert.Equal([new TextRun("Pay {Mana}.", N)], CardMarkdown.Read("Pay {Mana}.", null));
    }

    [Fact]
    public void Braces_in_code_are_not_symbols()
    {
        Assert.All(CardMarkdown.Read("`{Mana}`", Library), r => Assert.Null(r.Symbol));
    }
}
