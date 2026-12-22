using Avalonia.Headless.XUnit;
using Hammock.Evaluation;
using Hammock.Model.Templates;
using static Hammock.Text.Tests.Fonts;

namespace Hammock.Text.Tests;

public sealed class TextEngineTests
{
    [AvaloniaFact]
    public void Text_in_a_project_font_becomes_outlines_inside_its_frame()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var laid = engine.Layout(Frame("Hello", Style(), 200, 40));

        Assert.False(laid.FontMissing);
        Assert.False(laid.Overset);
        Assert.NotEmpty(laid.Glyphs.Figures);
        var (left, top, right, bottom) = Bounds(laid.Glyphs);
        Assert.InRange(left, 0, 5);
        Assert.InRange(top, 0, 12);
        Assert.InRange(right, 20, 200);
        Assert.InRange(bottom, top, 40);
    }

    [AvaloniaFact]
    public void The_text_is_really_set_in_the_styles_font()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        // IBM Plex Mono is monospaced: thin and wide letters take the same room. A stand-in font wouldn't.
        var thin = Bounds(engine.Layout(Frame("iiiiiiiiii.", Style(), 300, 40)).Glyphs);
        var wide = Bounds(engine.Layout(Frame("MMMMMMMMMM.", Style(), 300, 40)).Glyphs);

        Assert.Equal(wide.Right, thin.Right, 1);
    }

    [AvaloniaFact]
    public void A_font_found_nowhere_is_reported_missing_and_a_stand_in_is_used()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var laid = engine.Layout(Frame("Hello", Style("No Such Font Anywhere"), 200, 40));

        Assert.True(laid.FontMissing);
        Assert.False(fonts.Has("No Such Font Anywhere"));
        Assert.True(fonts.Has(PlexMono));
    }

    [AvaloniaFact]
    public void The_project_fonts_are_listed_first_with_their_faces()
    {
        using var fonts = Library();

        var families = fonts.Families();

        var mono = Assert.Single(families, f => f.Name == PlexMono);
        Assert.True(mono.InProject);
        Assert.Contains(new FontFace(400, false), mono.Faces);
        Assert.Contains(new FontFace(700, false), mono.Faces);
        Assert.Contains(new FontFace(400, true), mono.Faces);
        Assert.Contains(new FontFace(500, false), mono.Faces);
        Assert.Equal([Petch, PlexMono], families.TakeWhile(f => f.InProject).Select(f => f.Name).Order(StringComparer.Ordinal));
    }

    [AvaloniaFact]
    public void Each_weight_is_set_in_its_own_file_of_the_family()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var text = "Mmmm";

        var medium = engine.Layout(Frame(text, Style(Petch) with { Weight = 500 }, 300, 40));
        var semibold = engine.Layout(Frame(text, Style(Petch) with { Weight = 600 }, 300, 40));
        var bold = engine.Layout(Frame(text, Style(Petch) with { Weight = TextStyle.Bold }, 300, 40));

        Assert.False(medium.FontMissing);
        Assert.NotEqual(medium.Glyphs, semibold.Glyphs);
        Assert.NotEqual(semibold.Glyphs, bold.Glyphs);
        Assert.Equal([new FontFace(500, false), new FontFace(600, false), new FontFace(700, false)], fonts.Families().Single(f => f.Name == Petch).Faces);
    }

    [AvaloniaFact]
    public void Bold_and_italic_choose_other_faces()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var text = "Mmmm";

        var regular = engine.Layout(Frame(text, Style(), 300, 40)).Glyphs;
        var bold = engine.Layout(Frame(text, Style() with { Weight = TextStyle.Bold }, 300, 40)).Glyphs;
        var italic = engine.Layout(Frame(text, Style() with { Italic = true }, 300, 40)).Glyphs;

        Assert.NotEqual(regular, bold);
        Assert.NotEqual(regular, italic);
    }

    [AvaloniaFact]
    public void Long_text_wraps_onto_more_lines()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var one = Bounds(engine.Layout(Frame("word", Style(), 100, 200)).Glyphs);
        var many = Bounds(engine.Layout(Frame(string.Join(' ', Enumerable.Repeat("word", 12)), Style(), 100, 200)).Glyphs);

        // Twelve words of four letters at 12 pt don't go on fewer than three lines 100 pt wide; a line is 14.4 pt.
        Assert.True(many.Bottom >= one.Bottom + (2 * 14.4) - 0.01, $"{many.Bottom} should be two lines or more below {one.Bottom}");
        Assert.True(many.Right <= 100.01);
    }

    [AvaloniaFact]
    public void Alignment_places_the_lines_across_and_down_the_frame()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var left = Bounds(engine.Layout(Frame("Hi", Style(), 200, 100)).Glyphs);
        var centred = Bounds(engine.Layout(Frame("Hi", Style() with { Alignment = TextAlignment.Centre }, 200, 100)).Glyphs);
        var right = Bounds(engine.Layout(Frame("Hi", Style() with { Alignment = TextAlignment.Right }, 200, 100)).Glyphs);
        var bottom = Bounds(engine.Layout(Frame("Hi", Style(), 200, 100, new TextFit(VerticalAlignment.Bottom))).Glyphs);
        var middle = Bounds(engine.Layout(Frame("Hi", Style(), 200, 100, new TextFit(VerticalAlignment.Middle))).Glyphs);

        Assert.InRange((centred.Left + centred.Right) / 2, 98, 102);
        Assert.InRange(right.Right, 190, 200.01);
        Assert.True(left.Left < 5);
        Assert.InRange(bottom.Bottom, 85, 100.01);
        Assert.InRange((middle.Top + middle.Bottom) / 2, 40, 60);
    }

    [AvaloniaFact]
    public void A_space_at_the_end_of_a_line_does_not_push_right_aligned_text_in_from_the_edge()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var style = Style() with { Alignment = TextAlignment.Right };

        // Wraps after "bbbb ", leaving the space at the end of the first line.
        var laid = engine.Layout(Frame("aaaa bbbb cccc", style, 75, 100)).Glyphs;
        var firstLine = new PathGeometry([.. laid.Figures.Where(f => f.Start.Y.Points < 14)]);

        Assert.InRange(Bounds(firstLine).Right, 70, 75.01);
    }

    [AvaloniaFact]
    public void Text_that_does_not_fit_shrinks_but_never_below_its_smallest_size()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var fit = new TextFit(ShrinkTo: 0.5);

        var shrunk = engine.Layout(Frame("A rather long card name", Style(size: 12), 100, 16, fit));

        Assert.False(shrunk.Overset);
        Assert.InRange(shrunk.FittedScale, 0.5, 0.996);
        Assert.True(Bounds(shrunk.Glyphs).Right <= 100.01);

        var tooMuch = engine.Layout(Frame(string.Join(' ', Enumerable.Repeat("words", 60)), Style(size: 12), 100, 16, fit));
        Assert.True(tooMuch.Overset);
        Assert.Equal(0.5, tooMuch.FittedScale, 3);
    }

    [AvaloniaFact]
    public void Where_each_paragraph_starts_is_known_so_a_click_finds_its_paragraph()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var laid = engine.Layout(Paragraphs(200, 200, null, ("First", Style()), ("Second, which wraps onto more than one line here", Style()), ("Third", Style())));

        Assert.Equal(3, laid.ParagraphTops.Count);
        Assert.Equal(0, laid.ParagraphTops[0].Points, 3);
        Assert.True(laid.ParagraphTops[1] < laid.ParagraphTops[2]);
        Assert.Equal(0, laid.ParagraphAt(Pt(1)));
        Assert.Equal(1, laid.ParagraphAt(laid.ParagraphTops[1] + Pt(1)));
        Assert.Equal(2, laid.ParagraphAt(Pt(199)));

        // A paragraph pushed out of a frame that's too short has no place.
        Assert.Single(engine.Layout(Paragraphs(200, 14, null, ("First", Style()), ("Second", Style()))).ParagraphTops);
    }

    [AvaloniaFact]
    public void Text_that_does_not_fit_and_may_not_shrink_is_overset_and_only_whole_lines_are_drawn()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var laid = engine.Layout(Frame("one two three four five six seven eight nine ten", Style(), 60, 30));

        Assert.True(laid.Overset);
        Assert.Equal(1, laid.FittedScale, 3);
        Assert.True(Bounds(laid.Glyphs).Bottom <= 30.01);
    }

    [AvaloniaFact]
    public void A_frame_is_laid_out_once_however_often_it_is_drawn()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var first = engine.Layout(Frame("Same", Style(), 100, 40));
        var second = engine.Layout(Frame("Same", Style(), 100, 40) with { Transform = Transform.At(Pt(50), Pt(50)) });

        Assert.Same(first, second);
    }

    [AvaloniaFact]
    public void Empty_text_draws_nothing_and_fits()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var laid = engine.Layout(Frame("", Style(), 100, 40));

        Assert.Empty(laid.Glyphs.Figures);
        Assert.False(laid.Overset);
    }

    [AvaloniaFact]
    public void Strong_and_italic_runs_are_set_in_the_bold_and_italic_faces()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        Assert.Equal(engine.Layout(Frame("Mmmm", Style() with { Weight = TextStyle.Bold }, 300, 40)).Glyphs, engine.Layout(Markdown("**Mmmm**", Style(), 300, 40)).Glyphs);
        Assert.Equal(engine.Layout(Frame("Mmmm", Style() with { Italic = true }, 300, 40)).Glyphs, engine.Layout(Markdown("*Mmmm*", Style(), 300, 40)).Glyphs);
    }

    [AvaloniaFact]
    public void Emphasis_in_an_italic_frame_stands_upright()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var upright = engine.Layout(Frame("Mmmm", Style(), 300, 40)).Glyphs;
        var emphasised = engine.Layout(Markdown("*Mmmm*", Style() with { Italic = true }, 300, 40)).Glyphs;

        Assert.Equal(upright, emphasised);
    }

    [AvaloniaFact]
    public void Runs_of_different_faces_share_their_lines()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        // Plex Mono's faces all have the same advance, so mixed faces end where plain text does, on one line (the
        // italic m's ink reaches a little further than the upright one's).
        var plain = Bounds(engine.Layout(Frame("Mm Mm Mm", Style(), 300, 40)).Glyphs);
        var mixed = engine.Layout(Markdown("Mm **Mm** *Mm*", Style(), 300, 40));

        Assert.InRange(Bounds(mixed.Glyphs).Right, plain.Right - 0.5, plain.Right + 0.5);
        Assert.InRange(Bounds(mixed.Glyphs).Bottom, plain.Bottom - 0.5, plain.Bottom + 0.5);
        Assert.False(mixed.FontMissing);
    }

    [AvaloniaFact]
    public void Struck_words_get_a_line_through_their_middle()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var plain = engine.Layout(Frame("Mmmm", Style(), 300, 40)).Glyphs;
        var struck = engine.Layout(Markdown("~~Mmmm~~", Style(), 300, 40)).Glyphs;

        Assert.Equal(plain.Figures.Count + 1, struck.Figures.Count);
        var line = Bounds(new PathGeometry([struck.Figures[^1]]));
        var letters = Bounds(plain);
        // The line runs the words' whole width, side bearings included.
        Assert.InRange(line.Left, 0, letters.Left);
        Assert.InRange(line.Right, letters.Right - 1, letters.Right + 2);
        Assert.InRange((line.Top + line.Bottom) / 2, letters.Top, letters.Bottom);
        Assert.InRange(line.Bottom - line.Top, 0.3, 2);
    }

    [AvaloniaFact]
    public void Emphasised_text_shrinks_to_fit_with_the_rest()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var words = "**Gain +5 ATK** and *1 Movement*, or gain +5 Movement and +1 ATK.";

        var laid = engine.Layout(Markdown(words, Style(), 120, 30, new TextFit(ShrinkTo: 0.3)));

        Assert.False(laid.Overset);
        Assert.True(laid.FittedScale < 1, $"{laid.FittedScale} should be less than 1");
    }

    [AvaloniaFact]
    public void The_same_words_with_other_emphasis_are_laid_out_again()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        Assert.NotEqual(engine.Layout(Frame("Mmmm", Style(), 300, 40)).Glyphs, engine.Layout(Markdown("**Mmmm**", Style(), 300, 40)).Glyphs);
    }

    private static double Height(PathGeometry glyphs) => Bounds(glyphs).Bottom - Bounds(glyphs).Top;

    [AvaloniaFact]
    public void Paragraphs_stack_down_the_frame_each_in_its_own_look_and_colour()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var red = new RgbColour(255, 0, 0);

        var laid = engine.Layout(Paragraphs(200, 100, null, ("Big", Style(size: 20)), ("small", Style(size: 8) with { Colour = red })));

        Assert.Equal(2, laid.Pieces.Count);
        Assert.Equal(RgbColour.Black, laid.Pieces[0].Colour);
        Assert.Equal(red, laid.Pieces[1].Colour);
        var (big, small) = (Bounds(laid.Pieces[0].Outline), Bounds(laid.Pieces[1].Outline));
        Assert.True(small.Top >= big.Bottom - 0.01, $"{small.Top} should be below {big.Bottom}");
        Assert.True(Height(laid.Pieces[0].Outline) > 2 * Height(laid.Pieces[1].Outline));
    }

    [AvaloniaFact]
    public void Space_between_paragraphs_is_the_larger_of_the_space_after_one_and_before_the_next()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        double SecondTop(TextStyle first, TextStyle second) =>
            Bounds(engine.Layout(Paragraphs(200, 200, null, ("One", first), ("Two", second))).Pieces[1].Outline).Top;

        var none = SecondTop(Style(), Style());
        var after = SecondTop(Style() with { SpaceAfter = Pt(10) }, Style());
        var both = SecondTop(Style() with { SpaceAfter = Pt(10) }, Style() with { SpaceBefore = Pt(4) });
        var before = SecondTop(Style() with { SpaceAfter = Pt(4) }, Style() with { SpaceBefore = Pt(10) });

        Assert.Equal(none + 10, after, 2);
        Assert.Equal(after, both, 2);
        Assert.Equal(after, before, 2);
    }

    [AvaloniaFact]
    public void Paragraphs_of_one_value_are_parted_by_the_space_between_with_no_divider_and_count_as_one_when_clicked()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var rule = new RgbColour(0, 0, 255);
        var style = Style() with { SpaceBefore = Pt(10), SpaceAfter = Pt(10), SpaceBetween = Pt(3), Divider = new ParagraphDivider(rule, Pt(1), Pt(0)) };
        var plain = Style();
        TextOp Op(params ParagraphOp[] paragraphs) => new(Transform.Identity, 1, [.. paragraphs], TextFit.Default, Pt(200), Pt(200));
        ParagraphOp P(string words, TextStyle s, bool continues = false) => new(new RichText([new TextRun(words, Emphasis.None)]), s) { Continues = continues };

        var tight = engine.Layout(Op(P("One", plain), P("Two", plain, continues: true)));
        var spaced = engine.Layout(Op(P("One", style), P("Two", style, continues: true), P("Three", style)));

        double Top(LaidOutText laid, int i) => Bounds(laid.Pieces.Where(p => p.Colour != rule).ElementAt(i).Outline).Top;
        Assert.Equal(Top(tight, 1) + 3, Top(spaced, 1), 2);
        Assert.Single(spaced.Pieces, p => p.Colour == rule); // above "Three" only
        Assert.Equal(2, spaced.ParagraphTops.Count);
        Assert.Equal(0, spaced.ParagraphAt(Pt(Top(spaced, 1) + 1)));
        Assert.Equal(1, spaced.ParagraphAt(Pt(Top(spaced, 2) + 1)));
    }

    [AvaloniaFact]
    public void A_bullet_hangs_at_the_edge_and_its_lines_start_in_by_the_indent()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var bulletInk = new RgbColour(0, 0, 255);
        var words = string.Join(' ', Enumerable.Repeat("word", 12));
        LaidOutText Bulleted(TextStyle style) => engine.Layout(new TextOp(
            Transform.Identity, 1, [new ParagraphOp(new RichText([new TextRun(words, Emphasis.None)]), style) { Bulleted = true }], TextFit.Default, Pt(100), Pt(200)));

        var automatic = Bulleted(Style() with { Colour = bulletInk, Bullet = "—" });
        var set = Bulleted(Style() with { Colour = bulletInk, BulletIndent = Pt(30) });

        // IBM Plex Mono at 12 pt: every character is 7.2 pt wide, so the automatic indent is the bullet and a space.
        foreach (var (laid, indent) in new[] { (automatic, 14.4), (set, 30.0) })
        {
            Assert.False(laid.Overset);
            var pieces = laid.Pieces.Select(p => Bounds(p.Outline)).ToList();
            Assert.Equal(2, pieces.Count);
            var (text, bullet) = (pieces[0], pieces[1]);
            Assert.InRange(bullet.Left, 0, 3);
            Assert.True(bullet.Right < indent, $"bullet ends at {bullet.Right}");
            Assert.InRange(text.Left, indent, indent + 2);
            Assert.InRange(text.Right, indent + 50, 100);
            Assert.True(bullet.Bottom < text.Top + 20, "the bullet sits on the first line");
        }
    }

    [AvaloniaFact]
    public void Space_before_the_first_paragraph_and_after_the_last_is_not_added()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var plain = Bounds(engine.Layout(Frame("One", Style(), 200, 100)).Glyphs);
        var spaced = Bounds(engine.Layout(Frame("One", Style() with { SpaceBefore = Pt(20), SpaceAfter = Pt(20) }, 200, 100, new TextFit(VerticalAlignment.Bottom))).Glyphs);
        var bottom = Bounds(engine.Layout(Frame("One", Style(), 200, 100, new TextFit(VerticalAlignment.Bottom))).Glyphs);

        Assert.True(plain.Top < 15);
        Assert.Equal(bottom.Bottom, spaced.Bottom, 2);
    }

    [AvaloniaFact]
    public void A_line_above_a_paragraph_sits_in_the_middle_of_the_space_before_it_but_never_above_the_first()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var rule = new RgbColour(0, 0, 255);
        var divided = Style() with { SpaceBefore = Pt(10), Divider = new ParagraphDivider(rule, Pt(1), Pt(5)) };

        var laid = engine.Layout(Paragraphs(200, 200, null, ("One", divided), ("Two", divided)));

        var line = Assert.Single(laid.Pieces, p => p.Colour == rule);
        var (left, top, right, bottom) = Bounds(line.Outline);
        var words = laid.Pieces.Where(p => p.Colour != rule).ToList();
        Assert.Equal(2, words.Count);
        var (one, two) = (Bounds(words[0].Outline), Bounds(words[1].Outline));
        Assert.Equal(5, left, 2);
        Assert.Equal(195, right, 2);
        Assert.Equal(1, bottom - top, 2);
        Assert.True(top > one.Bottom && bottom < two.Top, $"line {top}–{bottom}, first paragraph ends {one.Bottom}, second starts {two.Top}");
    }

    [AvaloniaFact]
    public void Paragraphs_shrink_together_keeping_their_proportions()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);
        var words = string.Join(' ', Enumerable.Repeat("words", 12));

        var full = engine.Layout(Paragraphs(400, 400, null, ("Title", Style(size: 20)), (words, Style(size: 10))));
        var shrunk = engine.Layout(Paragraphs(100, 60, new TextFit(ShrinkTo: 0.2), ("Title", Style(size: 20)), (words, Style(size: 10))));

        Assert.False(shrunk.Overset);
        Assert.InRange(shrunk.FittedScale, 0.2, 0.99);
        var ratio = Height(shrunk.Pieces[0].Outline) / Height(full.Pieces[0].Outline);
        Assert.Equal(shrunk.FittedScale, ratio, 1);
        Assert.True(Bounds(shrunk.Glyphs).Bottom <= 60.01);
    }

    [AvaloniaFact]
    public void A_frame_with_no_paragraphs_to_show_draws_nothing()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var laid = engine.Layout(Paragraphs(100, 50, null));

        Assert.Empty(laid.Glyphs.Figures);
        Assert.False(laid.Overset);
    }

    private static InlineSymbol Square(SymbolPlacement placement = SymbolPlacement.Baseline, double scale = 1) =>
        new("Sq", null, [], Pt(10), Pt(10), placement, scale, false);

    private static TextOp WithSymbols(string text, TextStyle style, double width, double height, InlineSymbol symbol, TextFit? fit = null) =>
        TextOp.Of(Transform.Identity, new RichText([.. CardMarkdown.Read(text, name => name == symbol.Name ? symbol : null)]), style, Pt(width), Pt(height), fit);

    [AvaloniaFact]
    public void A_symbol_is_as_tall_as_the_type_times_its_scale_and_takes_its_room_in_the_line()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var without = Bounds(engine.Layout(Frame("MM", Style(), 300, 40)).Glyphs);
        var laid = engine.Layout(WithSymbols("M{Sq}M", Style(), 300, 40, Square(scale: 1.5)));

        var placed = Assert.Single(laid.Symbols);
        Assert.Equal(18, placed.Height.Points, 3);
        Assert.Equal(18, placed.Width.Points, 3);
        Assert.Equal(without.Right + 18, Bounds(laid.Glyphs).Right, 1);
        Assert.Equal(RgbColour.Black, placed.Ink);
        Assert.False(laid.HasUnknownSymbols);
    }

    [AvaloniaFact]
    public void A_symbol_stands_on_the_baseline_or_centres_on_the_lowercase_letters()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var standing = engine.Layout(WithSymbols("M{Sq}", Style(), 300, 40, Square()));
        var baseline = Bounds(standing.Glyphs).Bottom; // M has no descender
        var onBaseline = Assert.Single(standing.Symbols);
        Assert.Equal(baseline, (onBaseline.Y + onBaseline.Height).Points, 0);

        var centred = engine.Layout(WithSymbols("x{Sq}", Style(), 300, 40, Square(SymbolPlacement.Centred)));
        var x = Bounds(centred.Glyphs);
        var middle = Assert.Single(centred.Symbols);
        Assert.Equal((x.Top + x.Bottom) / 2, (middle.Y + middle.Height / 2).Points, 0);
    }

    [AvaloniaFact]
    public void A_symbol_shrinks_with_the_text_to_fit()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var laid = engine.Layout(WithSymbols("{Sq} Draw a card, then draw another.", Style(), 100, 20, Square(), new TextFit(VerticalAlignment.Top, 0.3)));

        Assert.True(laid.FittedScale < 1);
        Assert.Equal(12 * laid.FittedScale, Assert.Single(laid.Symbols).Height.Points, 1);
    }

    [AvaloniaFact]
    public void A_name_no_symbol_has_shows_as_typed_in_the_flagged_colour()
    {
        using var fonts = Library();
        var engine = new TextEngine(fonts);

        var laid = engine.Layout(WithSymbols("Has {Flying}.", Style(), 300, 40, Square()));

        Assert.True(laid.HasUnknownSymbols);
        Assert.Empty(laid.Symbols);
        Assert.Contains(laid.Pieces, p => p.Colour == TextEngine.FlaggedColour && p.Outline.Figures.Count > 0);
        Assert.Contains(laid.Pieces, p => p.Colour == RgbColour.Black && p.Outline.Figures.Count > 0);
    }
}
