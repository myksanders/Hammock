using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>Which cards Find and Replace looks through.</summary>
internal enum FindScope
{
    Selected,
    Set,
    Project,
}

/// <summary>A choice of cards to look through, as the window offers it.</summary>
internal sealed record FindScopeChoice(FindScope Scope, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A text field Find and Replace may look in, ticked when it does.</summary>
internal sealed partial class FindFieldChoice(FieldId id, string name) : ObservableObject
{
    public FieldId Id { get; } = id;

    public string Name { get; } = name;

    [ObservableProperty]
    private bool _isChecked = true;
}

/// <summary>One change Replace would make, ticked when it will.</summary>
internal sealed partial class FindChangeRow(TextChange change, string card, string field, string before, string after) : ObservableObject
{
    public TextChange Change { get; } = change;

    /// <summary>The card's name, as the grid shows it.</summary>
    public string Card { get; } = card;

    public string Field { get; } = field;

    /// <summary>The words around the first match, before replacing.</summary>
    public string Before { get; } = before;

    /// <summary>The same words after replacing.</summary>
    public string After { get; } = after;

    [ObservableProperty]
    private bool _isChecked = true;
}

/// <summary>
/// The Find and Replace window (Phase 3 step 7, the lead's choices of 2026-12-21): find and replace boxes, Match case,
/// Whole word and Use pattern, which cards and which text fields to look in, and a list of every change it would make,
/// each with a tick. Replace applies the ticked changes as one undoable edit. The list follows every option as it's set.
/// </summary>
internal sealed partial class FindReplaceViewModel : ObservableObject
{
    private const int Around = 24;
    private readonly ProjectViewModel _project;
    private bool _loading;

    public FindReplaceViewModel(ProjectViewModel project)
    {
        _project = project;
        Scopes =
        [
            new(FindScope.Selected, Wording.Format(Strings.Find_ScopeSelected, project.Grid.Selection.Count)),
            new(FindScope.Set, Wording.Format(Strings.Find_ScopeSet, project.SelectedSet?.Name ?? string.Empty)),
            new(FindScope.Project, Strings.Find_ScopeProject),
        ];
        _scope = Scopes[project.SelectedSet is null ? 2 : 1];
        Fields =
        [
            .. project.Document.Current.Schema.Fields.Where(FindReplace.CanSearch).Select(f => new FindFieldChoice(f.Id, f.Name)),
        ];
        foreach (var field in Fields)
        {
            field.PropertyChanged += (_, _) => Refresh();
        }

        Refresh();
    }

    public IReadOnlyList<FindScopeChoice> Scopes { get; }

    /// <summary>The project's text fields; numbers, choices and yes/no values aren't searched.</summary>
    public IReadOnlyList<FindFieldChoice> Fields { get; }

    public bool HasFields => Fields.Count > 0;

    public ObservableCollection<FindChangeRow> Rows { get; } = [];

    [ObservableProperty]
    private string _find = string.Empty;

    [ObservableProperty]
    private string _replace = string.Empty;

    [ObservableProperty]
    private bool _matchCase;

    [ObservableProperty]
    private bool _wholeWord;

    [ObservableProperty]
    private bool _usePattern;

    [ObservableProperty]
    private FindScopeChoice _scope;

    /// <summary>Why the find text can't be used, or empty.</summary>
    [ObservableProperty]
    private string _problem = string.Empty;

    /// <summary>"12 changes in 8 cards", or why there are none.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    /// <summary>What the last Replace did.</summary>
    [ObservableProperty]
    private string _done = string.Empty;

    partial void OnFindChanged(string value) => Refresh();

    partial void OnReplaceChanged(string value) => Refresh();

    partial void OnMatchCaseChanged(bool value) => Refresh();

    partial void OnWholeWordChanged(bool value) => Refresh();

    partial void OnUsePatternChanged(bool value) => Refresh();

    partial void OnScopeChanged(FindScopeChoice value) => Refresh();

    /// <summary>Ticks every change, or none when all are ticked.</summary>
    [RelayCommand]
    private void TickAll()
    {
        var tick = !Rows.All(r => r.IsChecked);
        _loading = true;
        foreach (var row in Rows)
        {
            row.IsChecked = tick;
        }

        _loading = false;
        Counted();
    }

    /// <summary>Makes the ticked changes, as one undoable edit, and looks again.</summary>
    [RelayCommand(CanExecute = nameof(CanReplace))]
    private void ReplaceTicked()
    {
        var ticked = Rows.Where(r => r.IsChecked).Select(r => r.Change).ToList();
        if (ticked.Count == 0)
        {
            return;
        }

        var cards = ticked.Select(c => c.Card).Distinct().Count();
        if (_project.Try(() => _project.Session.Commands.ReplaceText(ticked)))
        {
            Done = Wording.Format(Strings.Find_Done, ChangeCount(ticked.Count), Wording.Cards(cards));
            Refresh();
        }
    }

    private bool CanReplace() => Rows.Any(r => r.IsChecked);

    private FindOptions Options => new(Find, Replace, MatchCase, WholeWord, UsePattern);

    private void Refresh()
    {
        _loading = true;
        try
        {
            foreach (var row in Rows)
            {
                row.PropertyChanged -= OnRowChanged;
            }

            Rows.Clear();
            var options = Options;
            var problem = FindReplace.Check(options);
            Problem = problem is null or { Kind: PatternProblemKind.Empty } ? string.Empty : Explain(problem);
            if (problem is not null)
            {
                Summary = problem.Kind == PatternProblemKind.Empty ? Strings.Find_TypeSomething : string.Empty;
                return;
            }

            IReadOnlyList<TextChange> changes;
            try
            {
                var fields = Fields.Where(f => f.IsChecked).Select(f => f.Id).ToList();
                changes = FindReplace.Changes(_project.Document.Current, Cards(), fields, options);
            }
            catch (RegexMatchTimeoutException)
            {
                Problem = Strings.Find_ProblemTooSlow;
                Summary = string.Empty;
                return;
            }

            var current = _project.Document.Current;
            foreach (var change in changes)
            {
                var (before, after) = Excerpts(change, options);
                var row = new FindChangeRow(
                    change,
                    _project.CardLabel(current.Cards[change.Card]),
                    current.Schema.Find(change.Field)?.Name ?? string.Empty,
                    before,
                    after);
                row.PropertyChanged += OnRowChanged;
                Rows.Add(row);
            }
        }
        finally
        {
            _loading = false;
            Counted();
        }
    }

    private void OnRowChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_loading)
        {
            Counted();
        }
    }

    // The summary and the Replace button follow the ticks.
    private void Counted()
    {
        ReplaceTickedCommand.NotifyCanExecuteChanged();
        if (!string.IsNullOrEmpty(Problem) || Rows.Count == 0 && string.IsNullOrEmpty(Find))
        {
            return;
        }

        var ticked = Rows.Where(r => r.IsChecked).ToList();
        var cards = ticked.Select(r => r.Change.Card).Distinct().Count();
        Summary = Rows.Count == 0 ? Strings.Find_NothingFound
            : ticked.Count == Rows.Count ? Wording.Format(Strings.Find_Changes, ChangeCount(Rows.Count), Wording.Cards(cards))
            : Wording.Format(Strings.Find_ChangesTicked, ticked.Count, ChangeCount(Rows.Count), Wording.Cards(cards));
    }

    private static string ChangeCount(int count) => count == 1 ? Strings.Find_OneChange : Wording.Format(Strings.Find_ChangeCount, count);

    // The cards to look through, in the order the lead sees them.
    private List<CardId> Cards()
    {
        var current = _project.Document.Current;
        return Scope.Scope switch
        {
            FindScope.Selected => _project.Grid.Rows.Select(r => r.Id).Where(_project.Grid.Selection.Contains).ToList(),
            FindScope.Set when _project.SelectedSet is { } set => current.CardsIn(set.Id).Select(c => c.Id).ToList(),
            FindScope.Set => [],
            _ => current.Sets.SelectMany(s => current.CardsIn(s.Id)).Select(c => c.Id).ToList(),
        };
    }

    // The words around the first match, before and after, on one line, with "…" where they're cut.
    private static (string Before, string After) Excerpts(TextChange change, FindOptions options)
    {
        var (start, length) = FindReplace.FirstMatch(change.Before, options) ?? (0, 0);
        var from = Math.Max(0, start - Around);

        // Start at a word, rather than in the middle of one, when a space or the start is not far back.
        var word = from > 0 ? change.Before.LastIndexOf(' ', from) + 1 : 0;
        if (from - word < Around / 2)
        {
            from = word;
        }
        var tail = change.Before.Length - (start + length);
        var afterEnd = change.After.Length - tail;
        return (Cut(change.Before, from, Math.Min(change.Before.Length, start + length + Around)),
            Cut(change.After, from, Math.Min(change.After.Length, Math.Max(from, afterEnd) + Around)));
    }

    private static string Cut(string text, int from, int to)
    {
        var part = text[from..Math.Max(from, to)].ReplaceLineEndings(" ⏎ ");
        return (from > 0 ? "…" : string.Empty) + part + (to < text.Length ? "…" : string.Empty);
    }

    private static string Explain(PatternProblem problem) => problem.Kind switch
    {
        PatternProblemKind.MatchesNothing => Strings.Find_ProblemMatchesNothing,
        PatternProblemKind.TooSlow => Strings.Find_ProblemTooSlow,
        _ when problem.Offset is { } at => Wording.Format(Strings.Find_ProblemUnreadableAt, at + 1),
        _ => Strings.Find_ProblemUnreadable,
    };
}
