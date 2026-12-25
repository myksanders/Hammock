using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.Services.Help;

namespace Hammock.App.ViewModels;

/// <summary>A row in the guide's list of contents: a page, or a section of the open page.</summary>
internal sealed record GuideRow(string Text, GuideLink Link)
{
    public bool IsSection => Link.Anchor is not null;

    public bool IsPage => !IsSection;
}

/// <summary>A section a search found.</summary>
internal sealed record GuideFound(GuideMatch Match)
{
    public string Title => Match.Section?.Text ?? Match.Page.Title;

    public string Page => Match.Page.Title;

    public string Excerpt => Match.Excerpt;
}

/// <summary>The guide window: its contents or what a search found on the left, the open page on the right.</summary>
internal sealed partial class GuideViewModel : ObservableObject
{
    private readonly Guide _guide;
    private readonly Stack<GuideLink> _back = [];
    private readonly Stack<GuideLink> _forward = [];

    // While the rows follow the page, a change of row isn't a choice.
    private bool _following;

    public GuideViewModel(Guide guide)
    {
        _guide = guide;
        _place = new GuideLink(Guide.ContentsPage);
        _page = guide.Pages[0];
        _rows = RowsFor(_page);
        _selectedRow = _rows[0];
    }

    /// <summary>The page being read.</summary>
    [ObservableProperty]
    private GuidePage _page;

    /// <summary>Where on it: the last place asked for.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(BackCommand), nameof(ForwardCommand))]
    private GuideLink _place;

    [ObservableProperty]
    private IReadOnlyList<GuideRow> _rows;

    [ObservableProperty]
    private GuideRow? _selectedRow;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSearching), nameof(NothingFound), nameof(HasQuery))]
    private string _query = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NothingFound))]
    private IReadOnlyList<GuideFound> _found = [];

    [ObservableProperty]
    private GuideFound? _selectedFound;

    public bool HasQuery => Query.Length > 0;

    public bool IsSearching => !string.IsNullOrWhiteSpace(Query);

    public bool NothingFound => IsSearching && Found.Count == 0;

    /// <summary>Raised each time a place is asked for, also the one already showing, so the window scrolls to it.</summary>
    public event EventHandler? Went;

    /// <summary>Opens a place in the guide. A page or heading that isn't there opens the nearest thing: the page, or nothing.</summary>
    public void Go(GuideLink link)
    {
        if (_guide.Find(link.Page) is null)
        {
            return;
        }

        if (link != Place)
        {
            _back.Push(Place);
            _forward.Clear();
        }

        Show(link);
    }

    [RelayCommand]
    private void ClearSearch() => Query = "";

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        _forward.Push(Place);
        Show(_back.Pop());
    }

    [RelayCommand(CanExecute = nameof(CanGoForward))]
    private void Forward()
    {
        _back.Push(Place);
        Show(_forward.Pop());
    }

    private bool CanGoBack() => _back.Count > 0;

    private bool CanGoForward() => _forward.Count > 0;

    partial void OnQueryChanged(string value) => Found = [.. _guide.Search(value).Select(m => new GuideFound(m))];

    partial void OnSelectedRowChanged(GuideRow? value)
    {
        if (value is not null && !_following)
        {
            Go(value.Link);
        }
    }

    partial void OnSelectedFoundChanged(GuideFound? value)
    {
        if (value is not null)
        {
            Go(value.Match.Link);
        }
    }

    private void Show(GuideLink link)
    {
        var page = _guide.Find(link.Page)!;
        _following = true;
        Place = link;
        if (page != Page)
        {
            Page = page;
            Rows = RowsFor(page);
        }

        SelectedRow = Rows.FirstOrDefault(r => r.Link == new GuideLink(page.Id, SectionOf(page, link.Anchor)));
        _following = false;
        Went?.Invoke(this, EventArgs.Empty);
    }

    // The section a heading is in, or is: the contents list no smaller headings.
    private static string? SectionOf(GuidePage page, string? anchor)
    {
        string? section = null;
        foreach (var heading in page.Blocks.OfType<GuideHeading>())
        {
            section = heading.Level == 2 ? heading.Anchor : section;
            if (heading.Anchor == anchor)
            {
                return section;
            }
        }

        return null;
    }

    // Every page, with the open one's sections under it.
    private IReadOnlyList<GuideRow> RowsFor(GuidePage open) =>
    [
        .. _guide.Pages.SelectMany(p => (IEnumerable<GuideRow>)
        [
            new GuideRow(p.Title, new GuideLink(p.Id)),
            .. p == open ? p.Sections.Select(s => new GuideRow(s.Text, new GuideLink(p.Id, s.Anchor))) : [],
        ]),
    ];
}
