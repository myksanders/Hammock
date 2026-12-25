using Hammock.Services.Help;
using Hammock.Tests.Shared;

namespace Hammock.Services.Tests;

/// <summary>The user guide as Help shows it (ADR 0053): the real pages of docs/guide, and how they're read.</summary>
public sealed class GuideTests
{
    private static readonly string Folder = Path.Combine(Repo.Root, "docs", "guide");

    private static Guide Real { get; } = Guide.Load(file => File.ReadAllText(Path.Combine(Folder, file)));

    private static GuidePage Page(string markdown) => GuideReader.Read("page", "# Title\n\n" + markdown);

    [Fact]
    public void Every_page_in_the_folder_is_in_the_guide() =>
        Assert.Equal(Directory.GetFiles(Folder, "*.md").Select(Path.GetFileNameWithoutExtension).Order(), Real.Pages.Select(p => p.Id).Order());

    [Fact]
    public void Every_link_leads_to_a_heading_that_is_there()
    {
        var links = Real.Pages.SelectMany(p => p.Blocks.SelectMany(Spans).Select(s => (Page: p.Id, s.Link))).Where(l => l.Link is not null).ToList();

        Assert.NotEmpty(links);
        Assert.Empty(links.Where(l => !Real.Has(l.Link!)).Select(l => $"{l.Page}: {l.Link}"));
    }

    [Fact]
    public void Every_picture_is_there_and_every_picture_there_is_used()
    {
        var used = Real.Pages.SelectMany(p => p.Blocks.OfType<GuidePicture>()).Select(p => p.File).Order(StringComparer.Ordinal);
        var there = Directory.GetFiles(Path.Combine(Folder, "images")).Select(f => "images/" + Path.GetFileName(f)).Order(StringComparer.Ordinal);

        Assert.Equal(there, used.Distinct());
    }

    [Fact]
    public void The_way_back_to_the_contents_is_left_out() =>
        Assert.Equal([new GuideHeading(1, "Title", "title")], Page("[← Hammock guide](README.md)").Blocks);

    [Fact]
    public void Words_keep_their_styles_and_links()
    {
        var paragraph = Assert.IsType<GuideParagraph>(Page("Press **Ctrl+Z** in\n*any* [page](printing.md#preflight), `{Name}` too.").Blocks[1]);

        Assert.Equal(
            [
                new("Press "), new("Ctrl+Z", Bold: true), new(" in "), new("any", Italic: true), new(" "),
                new("page", Link: new("printing", "preflight")), new(", "), new("{Name}", Code: true), new(" too."),
            ],
            paragraph.Spans);
    }

    [Fact]
    public void Lists_tables_and_pictures_are_read()
    {
        var blocks = Page("1. One\n   - Inside\n2. Two\n\n| Keys | Does |\n|---|---|\n| A | Pick |\n\n![A card](images/card.png)").Blocks;

        var list = Assert.IsType<GuideList>(blocks[1]);
        Assert.True(list.Numbered);
        Assert.IsType<GuideList>(list.Items[0][1]);
        var table = Assert.IsType<GuideTable>(blocks[2]);
        Assert.Equal("Pick", Assert.Single(Assert.Single(table.Rows)[1]).Text);
        Assert.Equal(new GuidePicture("images/card.png", "A card"), blocks[3]);
    }

    [Fact]
    public void Headings_get_the_anchors_github_gives_them()
    {
        var page = Page("## Fields: your card data's columns\n\n## Again\n\n## Again");

        Assert.Equal(["fields-your-card-datas-columns", "again", "again-1"], page.Sections.Select(s => s.Anchor));
    }

    [Theory]
    [InlineData("[out](https://example.com)")]
    [InlineData("[up](../roadmap.md)")]
    [InlineData("<b>bold</b>")]
    public void A_page_with_something_the_app_cant_show_is_refused(string markdown) =>
        Assert.Throws<InvalidDataException>(() => Page(markdown));

    [Fact]
    public void Search_puts_sections_named_for_the_words_first()
    {
        var found = Real.Search("clipping mask");
        Assert.NotEmpty(found);

        Assert.Equal("Snapshots", Real.Search("snapshots")[0].Section?.Text);
        Assert.Equal("Card backs", Real.Search("card BACKS")[0].Section?.Text);
    }

    [Fact]
    public void Search_finds_the_start_of_a_word_but_not_its_middle()
    {
        Assert.NotEmpty(Real.Search("scissor"));
        Assert.Empty(Real.Search("cissors"));
        Assert.Empty(Real.Search("scissors nonsenseword"));
        Assert.Empty(Real.Search("  "));
    }

    [Fact]
    public void A_find_shows_the_words_around_it() =>
        Assert.All(Real.Search("scissors").Where(m => m.Section?.Text != "Scissors"), m => Assert.Contains("scissors", m.Excerpt, StringComparison.OrdinalIgnoreCase));

    private static IEnumerable<GuideSpan> Spans(GuideBlock block) => block switch
    {
        GuideParagraph p => p.Spans,
        GuideList l => l.Items.SelectMany(i => i).SelectMany(Spans),
        GuideTable t => t.Header.Concat(t.Rows.SelectMany(r => r)).SelectMany(c => c),
        GuideNote n => n.Blocks.SelectMany(Spans),
        _ => [],
    };
}
