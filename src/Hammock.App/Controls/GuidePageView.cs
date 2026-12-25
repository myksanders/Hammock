using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Hammock.Services.Help;

namespace Hammock.App.Controls;

/// <summary>Shows a page of the guide. How each part looks is in Theme/Controls.axaml, under "guide".</summary>
public sealed class GuidePageView : StackPanel
{
    // A column whose longest cell is this short (a key, a tool's name) takes only the room it needs.
    private const int NarrowColumn = 28;
    private readonly Dictionary<string, Control> _headings = new(StringComparer.Ordinal);

    /// <summary>Opens a picture of the guide by its file name.</summary>
    public Func<string, Stream>? OpenPicture { get; set; }

    /// <summary>A link on the page was clicked.</summary>
    public event EventHandler<GuideLink>? Followed;

    public void Show(GuidePage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _headings.Clear();
        Children.Clear();
        Fill(this, page.Blocks);
    }

    /// <summary>How far down the page a heading is; 0 for the top, or a heading that isn't there.</summary>
    public double OffsetOf(string? anchor) =>
        anchor is not null && _headings.TryGetValue(anchor, out var heading) ? heading.TranslatePoint(default, this)?.Y ?? 0 : 0;

    private void Fill(Panel panel, IReadOnlyList<GuideBlock> blocks)
    {
        foreach (var block in blocks)
        {
            panel.Children.Add(View(block));
        }
    }

    private Control View(GuideBlock block) => block switch
    {
        GuideHeading heading => Heading(heading),
        GuideParagraph paragraph => Text(paragraph.Spans),
        GuideList list => List(list),
        GuideTable table => Table(table),
        GuidePicture picture => Picture(picture),
        GuideNote note => Note(note),
        GuideCode code => new Border { Classes = { "guidecode" }, Child = new SelectableTextBlock { Text = code.Text, TextWrapping = TextWrapping.Wrap } },
        _ => throw new NotSupportedException(block.GetType().Name),
    };

    private SelectableTextBlock Heading(GuideHeading heading)
    {
        var text = new SelectableTextBlock { Text = heading.Text, TextWrapping = TextWrapping.Wrap };
        text.Classes.Add("guideheading");
        text.Classes.Add("level" + heading.Level.ToString(CultureInfo.InvariantCulture));
        _headings[heading.Anchor] = text;
        return text;
    }

    private GuideText Text(IReadOnlyList<GuideSpan> spans)
    {
        var text = new GuideText(spans);
        text.Followed += (_, link) => Followed?.Invoke(this, link);
        return text;
    }

    private StackPanel List(GuideList list)
    {
        var items = new StackPanel { Spacing = 6 };
        items.Classes.Add("guidelist");
        for (var i = 0; i < list.Items.Count; i++)
        {
            var mark = new TextBlock { Text = list.Numbered ? string.Create(CultureInfo.CurrentCulture, $"{i + 1}.") : "•", MinWidth = 18, Margin = new Thickness(0, 0, 6, 0) };
            mark.Classes.Add("guidemark");
            var body = new StackPanel { Spacing = 6 };
            Fill(body, list.Items[i]);
            DockPanel.SetDock(mark, Dock.Left);
            items.Children.Add(new DockPanel { Children = { mark, body } });
        }

        return items;
    }

    private Border Table(GuideTable table)
    {
        var grid = new Grid();
        for (var column = 0; column < table.Header.Count; column++)
        {
            var longest = table.Rows.Max(row => row[column].Sum(s => s.Text.Length));
            grid.ColumnDefinitions.Add(new ColumnDefinition(longest <= NarrowColumn && column < table.Header.Count - 1 ? GridLength.Auto : GridLength.Star));
        }

        if (table.Header.Any(cell => cell.Count > 0))
        {
            Row(table.Header, "header");
        }

        foreach (var row in table.Rows)
        {
            Row(row, null);
        }

        return new Border { Classes = { "guidetable" }, Child = grid };

        void Row(IReadOnlyList<IReadOnlyList<GuideSpan>> cells, string? kind)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            for (var column = 0; column < cells.Count; column++)
            {
                var cell = new Border { Classes = { "guidecell" }, Child = Text(cells[column]) };
                if (kind is not null)
                {
                    cell.Classes.Add(kind);
                }

                Grid.SetRow(cell, grid.RowDefinitions.Count - 1);
                Grid.SetColumn(cell, column);
                grid.Children.Add(cell);
            }
        }
    }

    private StackPanel Picture(GuidePicture picture)
    {
        var view = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Left };
        view.Classes.Add("guidepicture");
        if (OpenPicture is { } open)
        {
            using var file = open(picture.File);
            var bitmap = new Bitmap(file);

            // Never larger than it was taken: a small picture blown up is only blurry.
            view.Children.Add(new Border { Classes = { "guideframe" }, Child = new Image { Source = bitmap, MaxWidth = bitmap.PixelSize.Width, Stretch = Stretch.Uniform } });
        }

        view.Children.Add(new TextBlock { Classes = { "dim" }, Text = picture.Caption, TextWrapping = TextWrapping.Wrap });
        return view;
    }

    private Border Note(GuideNote note)
    {
        var body = new StackPanel { Spacing = 8 };
        Fill(body, note.Blocks);
        return new Border { Classes = { "guidenote" }, Child = body };
    }
}
