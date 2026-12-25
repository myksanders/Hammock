using System.Text;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hammock.Services.Help;

/// <summary>
/// Reads a page of the user guide (docs/guide, written in Markdown so it also reads well on GitHub) into blocks the
/// app can show. It knows the Markdown the guide uses; anything else is an error, so a page that would show wrongly
/// fails the tests rather than reaching a reader.
/// </summary>
internal static class GuideReader
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();

    public static GuidePage Read(string id, string markdown)
    {
        var anchors = new Dictionary<string, int>(StringComparer.Ordinal);
        var blocks = Blocks(Markdown.Parse(markdown, Pipeline), id, anchors);

        // The link back to the contents that starts each page is for GitHub: the app shows the contents beside it.
        blocks.RemoveAll(b => b is GuideParagraph { Spans: [{ Link.Page: Guide.ContentsPage }] });
        var title = blocks.OfType<GuideHeading>().FirstOrDefault(h => h.Level == 1)?.Text ?? throw Unreadable(id, "no title");
        return new GuidePage(id, title, blocks);
    }

    /// <summary>The anchor GitHub gives a heading: lower case, spaces as hyphens, other punctuation dropped.</summary>
    internal static string Anchor(string heading)
    {
        var anchor = new StringBuilder(heading.Length);
        foreach (var c in heading.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(c) || c is '-' or '_')
            {
                anchor.Append(c);
            }
            else if (c == ' ')
            {
                anchor.Append('-');
            }
        }

        return anchor.ToString();
    }

    private static List<GuideBlock> Blocks(ContainerBlock container, string page, Dictionary<string, int> anchors)
    {
        var blocks = new List<GuideBlock>();
        foreach (var block in container)
        {
            switch (block)
            {
                case HeadingBlock heading:
                    var text = GuideBlock.Plain(Spans(heading.Inline!, page));
                    var anchor = Anchor(text);
                    var seen = anchors.GetValueOrDefault(anchor);
                    anchors[anchor] = seen + 1;
                    blocks.Add(new GuideHeading(heading.Level, text, seen == 0 ? anchor : $"{anchor}-{seen}"));
                    break;
                case ParagraphBlock { Inline: { } inline }:
                    blocks.Add(inline is { FirstChild: LinkInline { IsImage: true, NextSibling: null } picture }
                        ? new GuidePicture(picture.Url ?? "", GuideBlock.Plain(Spans(picture, page)))
                        : new GuideParagraph(Spans(inline, page)));
                    break;
                case ListBlock list:
                    blocks.Add(new GuideList(list.IsOrdered, [.. list.Cast<ListItemBlock>().Select(item => Blocks(item, page, anchors))]));
                    break;
                case Table table:
                    blocks.Add(Read(table, page));
                    break;
                case QuoteBlock quote:
                    blocks.Add(new GuideNote(Blocks(quote, page, anchors)));
                    break;
                case CodeBlock code:
                    blocks.Add(new GuideCode(code.Lines.ToString()));
                    break;
                case LinkReferenceDefinitionGroup:
                    break;
                default:
                    throw Unreadable(page, block.GetType().Name);
            }
        }

        return blocks;
    }

    private static GuideTable Read(Table table, string page)
    {
        var rows = table.Cast<TableRow>()
            .Select(row => (IReadOnlyList<IReadOnlyList<GuideSpan>>)[.. row.Cast<TableCell>().Select(cell => Cell(cell, page))])
            .ToList();
        var width = rows[0].Count;
        return new GuideTable(rows[0], [.. rows.Skip(1).Select(row => row.Count == width ? row : throw Unreadable(page, "a table row of another length"))]);
    }

    private static List<GuideSpan> Cell(TableCell cell, string page) =>
        cell.Count == 0 ? [] : cell is [ParagraphBlock { Inline: { } inline }] ? Spans(inline, page) : throw Unreadable(page, "a table cell with more than words");

    private static List<GuideSpan> Spans(ContainerInline inline, string page)
    {
        var spans = new List<GuideSpan>();
        Add(inline, new GuideSpan(""));
        return spans;

        void Add(ContainerInline container, GuideSpan style)
        {
            foreach (var child in container)
            {
                switch (child)
                {
                    case LiteralInline literal:
                        Append(style with { Text = literal.Content.ToString() });
                        break;
                    case CodeInline code:
                        Append(style with { Text = code.Content, Code = true });
                        break;
                    case LineBreakInline:
                        Append(style with { Text = " " });
                        break;
                    case HtmlEntityInline entity:
                        Append(style with { Text = entity.Transcoded.ToString() });
                        break;
                    case EmphasisInline emphasis:
                        Add(emphasis, emphasis.DelimiterCount == 2 ? style with { Bold = true } : style with { Italic = true });
                        break;
                    case LinkInline { IsImage: false, Url: { } url } link:
                        Add(link, style with { Link = Link(url, page) });
                        break;
                    case DelimiterInline delimiter:
                        // A bracket or star that turned out to be only that.
                        Append(style with { Text = delimiter.ToLiteral() });
                        Add(delimiter, style);
                        break;
                    default:
                        throw Unreadable(page, child.GetType().Name);
                }
            }
        }

        void Append(GuideSpan span)
        {
            if (spans.Count > 0 && spans[^1] with { Text = "" } == span with { Text = "" })
            {
                spans[^1] = span with { Text = spans[^1].Text + span.Text };
            }
            else if (span.Text.Length > 0)
            {
                spans.Add(span);
            }
        }
    }

    // A link within the page starts with "#". The guide only links to itself, so it works without the internet.
    private static GuideLink Link(string url, string page) =>
        url.StartsWith('#') ? new GuideLink(page, url[1..])
        : url.Contains(".md", StringComparison.Ordinal) && !url.Contains('/', StringComparison.Ordinal) ? GuideLink.Parse(url)
        : throw Unreadable(page, $"a link out of the guide ({url})");

    private static InvalidDataException Unreadable(string page, string what) => new($"The guide's page \"{page}\" can't be read: {what}.");
}
