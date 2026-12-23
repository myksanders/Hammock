using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.App.ViewModels;

/// <summary>
/// The Show only when window (ADR 0027): the conditions a card must meet for a layer, folder or group to show on
/// it, e.g. Rarity is Rare. Nothing changes until OK; no conditions means the layer shows on every card.
/// </summary>
internal sealed partial class ShowWhenViewModel : ObservableObject, IConditionEditor
{
    private readonly IReadOnlyList<Card> _cards;
    private ValueList<Clause> _when;

    public ShowWhenViewModel(Project project, Layer layer, Condition? when, IReadOnlyList<Card> cards)
        : this(project, Wording.Format(Strings.ShowWhen_Title, (layer ?? throw new ArgumentNullException(nameof(layer))).Name), when, cards)
    {
    }

    /// <summary>
    /// The same window for another kind of condition on cards, such as which cards a print setup prints: its own title,
    /// introduction, words for no conditions, Always button and count of matching cards ("{0} of {1}").
    /// </summary>
    public ShowWhenViewModel(Project project, string title, Condition? when, IReadOnlyList<Card> cards, string? intro = null, string? none = null, string? always = null, string? matches = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        Project = project;
        _cards = cards;
        _when = when?.AllOf ?? [];
        Title = title;
        Intro = intro ?? Strings.ShowWhen_Intro;
        NoneText = none ?? Strings.ShowWhen_None;
        AlwaysText = always ?? Strings.ShowWhen_Always;
        _matches = matches ?? Strings.ShowWhen_Matches;
        Fields = [.. project.Schema.Fields.Select(f => new FieldChoice(f.Id, f.Name))];
        Refresh();
    }

    private readonly string _matches;

    public string Intro { get; }

    public string NoneText { get; }

    public string AlwaysText { get; }

    public Project Project { get; }

    public string Title { get; }

    public IReadOnlyList<FieldChoice> Fields { get; }

    public ObservableCollection<ClauseRow> Clauses { get; } = [];

    public bool HasNoConditions => Clauses.Count == 0;

    public bool HasFields => Fields.Count > 0;

    /// <summary>How many of the template's cards it would show on.</summary>
    [ObservableProperty]
    private string _matchSummary = "";

    /// <summary>Why the last thing typed wasn't used, or null.</summary>
    [ObservableProperty]
    private string? _problem;

    /// <summary>What OK gives: the condition, or null to show on every card.</summary>
    public Condition? Result => _when.IsEmpty ? null : new Condition(_when);

    [RelayCommand]
    private void AddCondition()
    {
        if (Fields.Count > 0 && Fields[0].Id is { } field)
        {
            _when = _when.Add(new Clause(field, Test.IsNotEmpty, []));
            Refresh();
        }
    }

    /// <summary>Takes every condition away, so the layer shows on every card.</summary>
    [RelayCommand]
    private void ShowAlways()
    {
        _when = [];
        Problem = null;
        Refresh();
    }

    public bool SetClause(int index, Clause clause)
    {
        if (index >= _when.Count)
        {
            return false;
        }

        _when = _when.SetItem(index, clause);
        Refresh();
        return true;
    }

    public void RemoveClause(int index)
    {
        if (index < _when.Count)
        {
            _when = _when.RemoveAt(index);
            Refresh();
        }
    }

    public void ShowProblem(string? problem) => Problem = problem;

    private void Refresh()
    {
        if (Clauses.Count != _when.Count)
        {
            Clauses.Clear();
            for (var i = 0; i < _when.Count; i++)
            {
                Clauses.Add(new ClauseRow(this, i));
            }
        }

        for (var i = 0; i < _when.Count; i++)
        {
            Clauses[i].Load(_when[i]);
        }

        var condition = new Condition(_when);
        MatchSummary = Wording.Format(_matches, _cards.Count(condition.Matches), _cards.Count);
        OnPropertyChanged(nameof(HasNoConditions));
    }
}
