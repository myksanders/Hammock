using System.Text;
using System.Text.RegularExpressions;
using Hammock.Model;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Parsers;
using Markdig.Parsers.Inlines;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Hammock.Evaluation;

/// <summary>
/// Reads the Markdown in a card's text (decision N, ADR 0028) with Markdig, a CommonMark parser, so emphasis follows
/// CommonMark's rules exactly: <c>*italic*</c> and <c>_italic_</c>, <c>**bold**</c>, <c>~~struck~~</c> (GitHub's
/// extension), backslash escapes and character references.
/// </summary>
/// <remarks>
/// Card text is a few lines in a frame, so only what styles words is read:
/// <list type="bullet">
/// <item>Each line typed in a cell is a paragraph (decision S, ADR 0035), as a return is in InDesign, so a paragraph style's
/// space between paragraphs comes between them. A blank line between them is an empty paragraph, as two returns are. A
/// line break inside a paragraph is Markdown's: a backslash at the end of the line (or two spaces).</item>
/// <item>A bulleted list (lines starting <c>- </c>; <c>\-</c> types a plain dash there) is a paragraph per item, each marked as a
/// bullet; a line straight after an item, not itself an item, is a plain paragraph.</item>
/// <item>Other block syntax (headings, numbered lists, <c>*</c> and <c>+</c> lists, quotes, code blocks, rules, HTML)
/// isn't read: "1. Draw", "+ 2 Movement" or "# 2" at the start of a line is card text, shown as typed.</item>
/// <item>Code spans show their words without the backticks and without reading them, so <c>`*`</c> shows a star
/// (and keywords aren't looked for in them, ADR 0031);
/// links show their text; inline HTML shows as typed.</item>
/// </list>
/// Nothing typed is ever dropped: what isn't emphasis shows as text.
/// <para>
/// With symbols to look in, <c>{Name}</c> shows the symbol of that name (decision M, ADR 0030); one no symbol has is
/// flagged. <c>\{</c> types a plain brace, as backslashes stop any Markdown character doing its job.
/// </para>
/// </remarks>
public static partial class CardMarkdown
{
    private static readonly MarkdownPipeline Pipeline = Build();

    /// <summary>
    /// The runs of one cell's text, with neighbouring runs of the same emphasis joined. With <paramref name="symbols"/>,
    /// each <c>{Name}</c> becomes a run of the symbol it finds, or an unknown run when it finds none; without, braces
    /// are text.
    /// </summary>
    public static IReadOnlyList<TextRun> Read(string markdown, Func<string, InlineSymbol?>? symbols = null)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        var text = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        if (text.Length == 0)
        {
            return [];
        }

        var document = Markdown.Parse(text, Pipeline);
        var runs = new Runs(text, symbols);
        var previous = (Block?)null;
        Blocks(document, bullet: false);
        return runs.Result;

        // Each paragraph, in order, marked as a new paragraph or a bullet; an empty one where blank lines part them.
        void Blocks(ContainerBlock container, bool bullet)
        {
            foreach (var block in container)
            {
                switch (block)
                {
                    case ListBlock list:
                        Blocks(list, bullet: true);
                        break;
                    case ListItemBlock item when item.Count == 0:
                        Start(item, ParagraphMark.Bullet);
                        break;
                    case ListItemBlock item:
                        Blocks(item, bullet: true);
                        break;
                    case ContainerBlock other:
                        Blocks(other, bullet);
                        break;
                    case LeafBlock leaf:
                        // An item's first paragraph is its bullet; a later one (after a blank line) is a plain paragraph.
                        Start(leaf, bullet && container is ListItemBlock owner && owner[0] == leaf ? ParagraphMark.Bullet : ParagraphMark.Paragraph);
                        if (leaf.Inline is { } inline)
                        {
                            runs.AddAll(inline, Emphasis.None);
                        }
                        else
                        {
                            // Only paragraphs are read, so this is never reached; if it were, the block's own words still show.
                            runs.Add(text[leaf.Span.Start..(leaf.Span.End + 1)], Emphasis.None);
                        }

                        break;
                }
            }
        }

        void Start(Block block, ParagraphMark mark)
        {
            if (previous is not null && BlankLineBetween(text, previous.Span.End + 1, block.Span.Start))
            {
                runs.Mark(ParagraphMark.Paragraph); // the empty paragraph two returns make
            }

            if (previous is not null || mark == ParagraphMark.Bullet)
            {
                runs.Mark(mark);
            }

            previous = block;
        }
    }

    // Whether a line with nothing on it lies between two places in the text.
    private static bool BlankLineBetween(string text, int from, int to)
    {
        var lineEnds = 0;
        for (var i = Math.Max(from, 0); i < Math.Min(to, text.Length); i++)
        {
            if (text[i] == '\n')
            {
                if (++lineEnds >= 2)
                {
                    return true;
                }
            }
            else if (!char.IsWhiteSpace(text[i]) && text[i] != '-')
            {
                lineEnds = 0;
            }
        }

        return false;
    }

    private static MarkdownPipeline Build()
    {
        var builder = new MarkdownPipelineBuilder()
            .UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
            .UsePreciseSourceLocation();

        // Other block syntax would misread card text ("1. Draw a card" as a numbered list, "# 2" as a heading), so only
        // paragraphs and bulleted lists are read.
        builder.BlockParsers.TryRemove<ThematicBreakParser>();
        builder.BlockParsers.TryRemove<HeadingBlockParser>();
        builder.BlockParsers.TryRemove<QuoteBlockParser>();
        if (builder.BlockParsers.Find<ListBlockParser>() is { } lists)
        {
            // Only "- " starts a bullet: "+ 2 Movement" or "* see rules" at the start of a line is card text.
            lists.ItemParsers.Clear();
            lists.ItemParsers.Add(new DashListItemParser());
        }

        builder.BlockParsers.TryRemove<HtmlBlockParser>();
        builder.BlockParsers.TryRemove<FencedCodeBlockParser>();
        builder.BlockParsers.TryRemove<IndentedCodeBlockParser>();
        if (builder.BlockParsers.Find<ParagraphBlockParser>() is { } paragraphs)
        {
            paragraphs.ParseSetextHeadings = false;
        }

        if (builder.InlineParsers.Find<AutolinkInlineParser>() is { } autolinks)
        {
            autolinks.Options.EnableHtmlParsing = false;
        }

        return builder.Build();
    }

    /// <summary>
    /// The runs of words that aren't Markdown, such as a template's own words: as typed, except that with
    /// <paramref name="symbols"/> each <c>{Name}</c> becomes a symbol run, or an unknown run, as in <see cref="Read"/>.
    /// </summary>
    public static IReadOnlyList<TextRun> Plain(string text, Func<string, InlineSymbol?>? symbols)
    {
        ArgumentNullException.ThrowIfNull(text);
        var runs = new Runs(text, symbols);
        runs.Words(text, Emphasis.None, 0);
        return runs.Result;
    }

    [GeneratedRegex(@"\{([^{}\n]+)\}", RegexOptions.CultureInvariant)]
    private static partial Regex SymbolName();

    /// <summary>Reads only a dash as a bullet.</summary>
    private sealed class DashListItemParser : UnorderedListItemParser
    {
        public DashListItemParser() => OpeningCharacters = ['-'];
    }

    /// <summary>Gathers runs, joining a run to the one before when their emphasis is the same.</summary>

    private sealed class Runs(string source, Func<string, InlineSymbol?>? symbols)
    {
        private readonly List<TextRun> _runs = [];
        private readonly StringBuilder _words = new();
        private Emphasis _emphasis;

        public IReadOnlyList<TextRun> Result
        {
            get
            {
                Flush();
                return _runs;
            }
        }

        public void Add(string words, Emphasis emphasis)
        {
            if (words.Length == 0)
            {
                return;
            }

            if (emphasis != _emphasis)
            {
                Flush();
                _emphasis = emphasis;
            }

            _words.Append(words);
        }

        public void Mark(ParagraphMark mark)
        {
            Flush();
            _runs.Add(TextRun.Paragraph(mark));
        }

        public void AddAll(ContainerInline container, Emphasis emphasis)
        {
            foreach (var inline in container)
            {
                AddOne(inline, emphasis);
            }
        }

        private void AddOne(Inline inline, Emphasis emphasis)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    Literal(literal, emphasis);
                    break;
                case EmphasisInline e:
                    AddAll(e, emphasis | Kind(e));
                    break;
                case LineBreakInline { IsHard: true }:
                    Add("\n", emphasis); // a line break typed as Markdown writes one: a backslash, or two spaces
                    break;
                case LineBreakInline:
                    Mark(ParagraphMark.Paragraph); // a return: a new paragraph
                    break;
                case CodeInline code when code.Content.Length > 0:
                    // Its own run, so keywords are never looked for in it.
                    Flush();
                    _runs.Add(new TextRun(code.Content, emphasis) { Verbatim = true });
                    break;
                case CodeInline:
                    break;
                case HtmlEntityInline entity:
                    Add(entity.Transcoded.ToString(), emphasis);
                    break;
                case AutolinkInline link:
                    Add(link.Url, emphasis);
                    break;
                case ContainerInline container:
                    // Links and images show their text.
                    AddAll(container, emphasis);
                    break;
                default:
                    // Anything else shows as it was typed.
                    Add(Typed(inline), emphasis);
                    break;
            }
        }

        // Plain words, with each {Name} in them a symbol when there are symbols to look in. An escaped first character
        // (\{) is only ever text.
        private void Literal(LiteralInline literal, Emphasis emphasis)
        {
            var words = literal.Content.ToString();
            if (symbols is null || words.IndexOf('{', StringComparison.Ordinal) < 0)
            {
                Add(words, emphasis);
                return;
            }

            var from = 0;
            if (literal.IsFirstCharacterEscaped && words.Length > 0)
            {
                Add(words[..1], emphasis);
                from = 1;
            }

            Words(words, emphasis, from);
        }

        // Words from `from` on, each {Name} in them a symbol (or unknown) when there are symbols to look in.
        public void Words(string words, Emphasis emphasis, int from)
        {
            if (symbols is null)
            {
                Add(words[from..], emphasis);
                return;
            }

            foreach (Match match in SymbolName().Matches(words, from))
            {
                Add(words[from..match.Index], emphasis);
                var name = match.Groups[1].Value.Trim();
                Flush();
                _runs.Add(symbols(name) is { } symbol
                    ? new TextRun(match.Value, emphasis) { Symbol = symbol }
                    : new TextRun(match.Value, emphasis) { Unknown = true });
                from = match.Index + match.Length;
            }

            Add(words[from..], emphasis);
        }

        private string Typed(Inline inline) =>
            inline.Span.IsEmpty || inline.Span.End >= source.Length ? string.Empty : source[inline.Span.Start..(inline.Span.End + 1)];

        private static Emphasis Kind(EmphasisInline e) => (e.DelimiterChar, e.DelimiterCount) switch
        {
            ('~', _) => Emphasis.Strikethrough,
            (_, >= 2) => Emphasis.Strong,
            _ => Emphasis.Italic,
        };

        private void Flush()
        {
            if (_words.Length > 0)
            {
                _runs.Add(new TextRun(_words.ToString(), _emphasis));
                _words.Clear();
            }
        }
    }
}
