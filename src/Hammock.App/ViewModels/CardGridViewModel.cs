using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.Model;
using Hammock.Model.Editing;

namespace Hammock.App.ViewModels;

/// <summary>
/// One row of the card grid. Cells are read and written by field ID (the grid's columns bind to
/// <c>[fieldId]</c>); writing parses the text for the field and makes one edit.
/// </summary>
internal sealed class CardRow(Card card, ProjectViewModel project) : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    public Card Card { get; private set; } = card;

    public CardId Id => Card.Id;

    public string this[string field]
    {
        get => Wording.Of(Card.Get(FieldId.Parse(field)));
        set
        {
            if (value != this[field] && !project.SetFromText([Card.Id], FieldId.Parse(field), value))
            {
                Refresh(); // show the stored value again
            }
        }
    }

    public void Update(Card card)
    {
        Card = card;
        Refresh();
    }

    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs("Item[]"));

    /// <summary>Whether some of the card's text doesn't fit its frame.</summary>
    public bool Overset => project.TextChecks.Overset(Id).Count > 0;

    public void RefreshOverset() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Overset)));
}

/// <summary>
/// The cards of the selected set, filtered and sorted. Edits elsewhere update the affected rows in place, so
/// editing one card doesn't disturb the grid's scroll position or selection.
/// </summary>
internal sealed partial class CardGridViewModel(ProjectViewModel project) : ObservableObject
{
    private readonly Dictionary<CardId, CardRow> _rows = [];

    public ObservableCollection<CardRow> Rows { get; } = [];

    /// <summary>The fields, in order: the grid's columns.</summary>
    public ObservableCollection<FieldDef> Columns { get; } = [];

    /// <summary>The selected cards, kept in step with the grid by the view.</summary>
    public IReadOnlyList<CardId> Selection { get; private set; } = [];

    /// <summary>Raised when the view model wants the grid to select cards (a new or duplicated card).</summary>
    public event EventHandler<IReadOnlyList<CardId>>? SelectRequested;

    /// <summary>Raised when the columns changed and the grid must rebuild them.</summary>
    public event EventHandler? ColumnsChanged;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsFiltered))]
    private string _filter = "";

    /// <summary>Whether Find cards holds words, so its clear button shows.</summary>
    public bool IsFiltered => Filter.Length > 0;

    [ObservableProperty]
    private FieldId? _sortField;

    [ObservableProperty]
    private bool _sortDescending;

    [ObservableProperty]
    private string _countText = "";

    /// <summary>The project has no fields yet: the grid offers to add some, or to import a sheet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStart))]
    private bool _noFields;

    /// <summary>The set has no cards yet.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowStart))]
    private bool _noCards;

    /// <summary>Whether the grid shows how to start: an empty set, or a project with no fields.</summary>
    public bool ShowStart => NoFields || NoCards;

    partial void OnFilterChanged(string value) => Reload();

    [RelayCommand]
    public void ClearFilter() => Filter = "";

    public void SetSelection(IReadOnlyList<CardId> cards)
    {
        Selection = cards;
        project.Detail.Refresh();
        project.Gallery?.SyncSelection();
        project.Design?.Follow(cards); // one current card for the whole project (decision R)
    }

    public void Select(IReadOnlyList<CardId> cards)
    {
        SetSelection(cards);
        SelectRequested?.Invoke(this, cards);
    }

    /// <summary>Sorts by a field; sorting by the same field again reverses the order.</summary>
    public void SortBy(FieldId field)
    {
        SortDescending = SortField == field && !SortDescending;
        SortField = field;
        Reload();
    }

    /// <summary>Rebuilds the rows: a different set, filter or sort.</summary>
    /// <summary>The card's overset text came or went.</summary>
    public void MarkOverset(CardId card)
    {
        foreach (var row in Rows.Where(r => r.Id == card))
        {
            row.RefreshOverset();
        }
    }

    public void Reload()
    {
        RefreshColumns();
        var p = project.Document.Current;
        var set = project.SelectedSet?.Id;
        var cards = p.Cards.Values.Where(c => c.Set == set && Matches(c)).ToList();
        if (SortField is { } field && p.Schema.Find(field) is { } def)
        {
            var comparer = new ValueComparer(def.Type);
            cards = [.. SortDescending
                ? cards.OrderByDescending(c => c.Get(field), comparer)
                : cards.OrderBy(c => c.Get(field), comparer)];
        }

        _rows.Clear();
        Rows.Clear();
        foreach (var card in cards)
        {
            var row = new CardRow(card, project);
            _rows[card.Id] = row;
            Rows.Add(row);
        }

        var total = p.Cards.Values.Count(c => c.Set == set);
        NoFields = p.Schema.Fields.Count == 0;
        NoCards = total == 0;
        CountText = Rows.Count == total ? Wording.Cards(total) : Wording.Format(Resources.Strings.Grid_CountFiltered, Rows.Count, total);
        Selection = [.. Selection.Where(_rows.ContainsKey)];
        SelectRequested?.Invoke(this, Selection);
        project.Gallery?.Refresh();
    }

    /// <summary>Brings the grid up to date with one change: rows in place when only values changed, a rebuild otherwise.</summary>
    public void Apply(ChangeSet changes)
    {
        if (!changes.Fields.IsEmpty || changes.FieldOrderChanged || !changes.Cards.Added.IsEmpty || !changes.Cards.Removed.IsEmpty
            || changes.Cards.Changed.Any(id => _rows.TryGetValue(id, out var r) != (changes.After.Cards[id].Set == project.SelectedSet?.Id) || (r is not null && r.Card.Set != changes.After.Cards[id].Set)))
        {
            Reload();
            return;
        }

        foreach (var id in changes.Cards.Changed)
        {
            if (_rows.TryGetValue(id, out var row))
            {
                row.Update(changes.After.Cards[id]);
            }
        }
    }

    private void RefreshColumns()
    {
        var fields = project.Document.Current.Schema.Fields;
        if (fields.SequenceEqual(Columns))
        {
            return;
        }

        Columns.Clear();
        foreach (var f in fields)
        {
            Columns.Add(f);
        }

        ColumnsChanged?.Invoke(this, EventArgs.Empty);
    }

    private bool Matches(Card card) =>
        string.IsNullOrWhiteSpace(Filter)
        || card.Values.Values.Any(v => Wording.Of(v).Contains(Filter.Trim(), StringComparison.CurrentCultureIgnoreCase));

    // Empty values sort last; numbers by value (placeholders after numbers); text in the person's language.
    private sealed class ValueComparer(FieldType type) : IComparer<FieldValue?>
    {
        public int Compare(FieldValue? x, FieldValue? y) => (x, y) switch
        {
            (null, null) => 0,
            (null, _) => 1,
            (_, null) => -1,
            (NumberValue a, NumberValue b) => a.Number.CompareTo(b.Number),
            (NumberValue, _) when type == FieldType.Number => -1,
            (_, NumberValue) when type == FieldType.Number => 1,
            _ => Wording.Culture.CompareInfo.Compare(Wording.Of(x), Wording.Of(y), System.Globalization.CompareOptions.IgnoreCase),
        };
    }
}
