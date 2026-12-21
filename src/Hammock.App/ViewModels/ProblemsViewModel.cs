using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;

namespace Hammock.App.ViewModels;

/// <summary>A card in the Problems list: where it is, and which of its frames don't fit.</summary>
internal sealed record ProblemRow(CardId Card, SetId Set, string Label, string Where, string Frames);

/// <summary>
/// The Problems list in the Cards view (the lead's choice, 2026-12-21): every card, in every set, whose text doesn't fit
/// a frame, with the frames named. Choosing one shows that card in the grid, switching sets when needed.
/// </summary>
internal sealed partial class ProblemsViewModel(ProjectViewModel project) : ObservableObject
{
    public ObservableCollection<ProblemRow> Rows { get; } = [];

    /// <summary>"3 cards with overset text", for the button that opens the list.</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    [ObservableProperty]
    private bool _hasProblems;

    /// <summary>How many cards, for the mark in the card list's header; <see cref="Summary"/> says it in words.</summary>
    [ObservableProperty]
    private string _count = string.Empty;

    /// <summary>Lists the cards anew, in set order, then in each set's card order.</summary>
    public void Refresh()
    {
        var current = project.Document.Current;
        var checks = project.TextChecks;
        var rows = new List<ProblemRow>();
        foreach (var set in current.Sets)
        {
            foreach (var card in current.CardsIn(set.Id))
            {
                if (checks.Overset(card.Id) is { Count: > 0 } frames)
                {
                    rows.Add(new ProblemRow(
                        card.Id,
                        set.Id,
                        project.CardLabel(card),
                        set.Name,
                        Wording.Format(Strings.Problems_Overset, string.Join(Strings.List_Separator, frames.Select(f => f.Name)))));
                }
            }
        }

        if (!rows.SequenceEqual(Rows))
        {
            Rows.Clear();
            foreach (var row in rows)
            {
                Rows.Add(row);
            }
        }

        HasProblems = rows.Count > 0;
        Count = rows.Count.ToString(System.Globalization.CultureInfo.CurrentCulture);
        Summary = rows.Count == 1 ? Strings.Problems_OneCard : Wording.Format(Strings.Problems_Cards, rows.Count);
    }

    /// <summary>Shows the card in the grid, in its set.</summary>
    [RelayCommand]
    private void Show(ProblemRow row)
    {
        if (project.SelectedSet?.Id != row.Set)
        {
            project.SelectedSet = project.Sets.FirstOrDefault(s => s.Id == row.Set);
        }

        project.Grid.ClearFilter();
        project.Grid.Select([row.Card]);
    }
}
