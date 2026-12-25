namespace Hammock.Services.Help;

/// <summary>A piece of a line in the guide, in one style. <see cref="Link"/> is where it leads, if anywhere.</summary>
public sealed record GuideSpan(string Text, bool Bold = false, bool Italic = false, bool Code = false, GuideLink? Link = null);

/// <summary>A place a link leads: a page of the guide, and a heading on it (its anchor) or the top.</summary>
public sealed record GuideLink(string Page, string? Anchor = null)
{
    /// <summary>Reads "printing.md#preflight", "printing.md" or "printing".</summary>
    public static GuideLink Parse(string address)
    {
        ArgumentNullException.ThrowIfNull(address);
        var hash = address.IndexOf('#', StringComparison.Ordinal);
        var page = hash < 0 ? address : address[..hash];
        return new GuideLink(
            page.EndsWith(".md", StringComparison.Ordinal) ? page[..^3] : page,
            hash < 0 || hash == address.Length - 1 ? null : address[(hash + 1)..]);
    }
}

/// <summary>One block of a guide page, top to bottom.</summary>
public abstract record GuideBlock
{
    /// <summary>The block's words without their styling, for searching.</summary>
    public abstract string PlainText { get; }

    internal static string Plain(IEnumerable<GuideSpan> spans) => string.Concat(spans.Select(s => s.Text));

    internal static string Plain(IEnumerable<GuideBlock> blocks) => string.Join(' ', blocks.Select(b => b.PlainText));
}

/// <summary>A heading. The page's title is level 1; its sections are level 2, with 3 and 4 inside them.</summary>
public sealed record GuideHeading(int Level, string Text, string Anchor) : GuideBlock
{
    public override string PlainText => Text;
}

public sealed record GuideParagraph(IReadOnlyList<GuideSpan> Spans) : GuideBlock
{
    public override string PlainText => Plain(Spans);
}

/// <summary>A list, with bullets or numbers. Each item is blocks, so an item can hold a list of its own.</summary>
public sealed record GuideList(bool Numbered, IReadOnlyList<IReadOnlyList<GuideBlock>> Items) : GuideBlock
{
    public override string PlainText => string.Join(' ', Items.Select(Plain));
}

/// <summary>A table. Every row has as many cells as <see cref="Header"/>.</summary>
public sealed record GuideTable(IReadOnlyList<IReadOnlyList<GuideSpan>> Header, IReadOnlyList<IReadOnlyList<IReadOnlyList<GuideSpan>>> Rows) : GuideBlock
{
    public override string PlainText => string.Join(' ', Rows.Select(row => string.Join(' ', row.Select(Plain))));
}

/// <summary>A picture: its file under the guide's folder, and what it shows.</summary>
public sealed record GuidePicture(string File, string Caption) : GuideBlock
{
    public override string PlainText => Caption;
}

/// <summary>A note set apart from the text around it.</summary>
public sealed record GuideNote(IReadOnlyList<GuideBlock> Blocks) : GuideBlock
{
    public override string PlainText => Plain(Blocks);
}

/// <summary>Text shown exactly as typed.</summary>
public sealed record GuideCode(string Text) : GuideBlock
{
    public override string PlainText => Text;
}

/// <summary>One page of the guide. <see cref="Id"/> is its file's name without ".md".</summary>
public sealed record GuidePage(string Id, string Title, IReadOnlyList<GuideBlock> Blocks)
{
    /// <summary>The page's sections, for the list of contents.</summary>
    public IReadOnlyList<GuideHeading> Sections { get; } = [.. Blocks.OfType<GuideHeading>().Where(h => h.Level == 2)];

    public bool Has(string anchor) => Blocks.OfType<GuideHeading>().Any(h => h.Anchor == anchor);
}
