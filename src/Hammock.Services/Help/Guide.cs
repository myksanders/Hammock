namespace Hammock.Services.Help;

/// <summary>A section of the guide a search found: the page, the heading (null for the page's start) and the words around the find.</summary>
public sealed record GuideMatch(GuidePage Page, GuideHeading? Section, string Excerpt)
{
    public GuideLink Link => new(Page.Id, Section?.Anchor);
}

/// <summary>
/// The user guide: the pages of docs/guide, in the order of the table on its first page (README.md), which is the one
/// place that says what's in the guide.
/// </summary>
public sealed class Guide
{
    /// <summary>The page that lists the others.</summary>
    public const string ContentsPage = "README";

    private const int ExcerptLength = 110;
    private readonly Dictionary<string, GuidePage> _byId;

    private Guide(IReadOnlyList<GuidePage> pages)
    {
        Pages = pages;
        _byId = pages.ToDictionary(p => p.Id, StringComparer.Ordinal);
    }

    /// <summary>Every page, the contents page first.</summary>
    public IReadOnlyList<GuidePage> Pages { get; }

    /// <param name="read">Gives the Markdown of a page, by its file name.</param>
    public static Guide Load(Func<string, string> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        var contents = Page(ContentsPage);
        var table = contents.Blocks.OfType<GuideTable>().FirstOrDefault() ?? throw new InvalidDataException("The guide's first page lists no pages.");
        var listed = table.Rows.Select(row => row[0] is [{ Link: { } link }] ? link.Page : throw new InvalidDataException("Each row of the guide's list starts with a page."));
        return new Guide([contents, .. listed.Select(Page)]);

        GuidePage Page(string id) => GuideReader.Read(id, read(id + ".md"));
    }

    /// <summary>The page a link leads to, or null when the guide has no such page.</summary>
    public GuidePage? Find(string page) => _byId.GetValueOrDefault(page);

    /// <summary>Whether a link leads somewhere: its page exists, and so does its heading if it names one.</summary>
    public bool Has(GuideLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return Find(link.Page) is { } page && (link.Anchor is null || page.Has(link.Anchor));
    }

    /// <summary>
    /// The sections that hold every word of <paramref name="query"/>, in their heading or their text, whole or as the start
    /// of a longer word. Those with the words in the heading come first; otherwise they are in the guide's order.
    /// </summary>
    public IReadOnlyList<GuideMatch> Search(string query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            return [];
        }

        var found = new List<(int Rank, GuideMatch Match)>();
        foreach (var page in Pages.Where(p => p.Id != ContentsPage))
        {
            foreach (var (heading, text) in Sections(page))
            {
                var title = heading?.Text ?? page.Title;
                if (!words.All(w => At(title, w) >= 0 || At(text, w) >= 0))
                {
                    continue;
                }

                var inTitle = words.Count(w => At(title, w) >= 0);
                found.Add((words.Length - inTitle, new GuideMatch(page, heading, Excerpt(text, words))));
            }
        }

        return [.. found.OrderBy(f => f.Rank).Select(f => f.Match)];
    }

    // A page cut at its headings: each heading with the text up to the next one.
    private static IEnumerable<(GuideHeading? Heading, string Text)> Sections(GuidePage page)
    {
        GuideHeading? heading = null;
        var text = new List<string>();
        foreach (var block in page.Blocks)
        {
            if (block is GuideHeading { Level: > 1 } next)
            {
                yield return (heading, string.Join(' ', text));
                heading = next;
                text.Clear();
            }
            else if (block is not GuideHeading)
            {
                text.Add(block.PlainText);
            }
        }

        yield return (heading, string.Join(' ', text));
    }

    // Where a word starts in the text (so "art" finds "art" and "artboard", not "start"), or -1.
    private static int At(string text, string word)
    {
        for (var i = 0; (i = text.IndexOf(word, i, StringComparison.CurrentCultureIgnoreCase)) >= 0; i++)
        {
            if (i == 0 || !char.IsLetterOrDigit(text[i - 1]) || !char.IsLetterOrDigit(word[0]))
            {
                return i;
            }
        }

        return -1;
    }

    private static string Excerpt(string text, string[] words)
    {
        var at = words.Select(w => At(text, w)).Where(i => i >= 0).DefaultIfEmpty(0).Min();
        var start = at <= ExcerptLength / 3 ? 0 : text.LastIndexOf(' ', at - (ExcerptLength / 3)) + 1;
        var end = text.Length <= start + ExcerptLength ? text.Length : text.LastIndexOf(' ', start + ExcerptLength);
        end = end <= at ? Math.Min(text.Length, start + ExcerptLength) : end;
        return (start > 0 ? "…" : "") + text[start..end].Trim() + (end < text.Length ? "…" : "");
    }
}
