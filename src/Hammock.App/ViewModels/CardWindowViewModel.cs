using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;

namespace Hammock.App.ViewModels;

/// <summary>
/// A card shown large in a window of its own, opened by double-clicking it in the gallery (Phase 3 step 6): drawn with
/// its template as export draws it, kept up to date, and with its text editable in place as on the Design canvas.
/// Previous and Next step through the cards in the gallery's order.
/// </summary>
internal sealed partial class CardWindowViewModel : ObservableObject, IDisposable
{
    private readonly ProjectViewModel _project;
    private readonly IReadOnlyList<CardId> _order;

    public CardWindowViewModel(ProjectViewModel project, CardId card, IReadOnlyList<CardId> order)
    {
        _project = project;
        _order = order;
        _card = card;
        _project.Document.Changed += OnDocumentChanged;
        _project.Typesetter.Changed += OnSourcesChanged;
        _project.Pictures.Changed += OnSourcesChanged;
        _project.ArtPictures.Changed += OnSourcesChanged;
        _project.ArtFilesChanged += OnSourcesChanged;
        _project.ShownAsChanged += OnSourcesChanged;
        Refresh();
    }

    /// <summary>The card shown.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PreviousCommand), nameof(NextCommand))]
    private CardId _card;

    /// <summary>The card's name, as the grid and gallery show it.</summary>
    [ObservableProperty]
    private string _label = string.Empty;

    [ObservableProperty]
    private DisplayList? _drawing;

    [ObservableProperty]
    private CardSources _sources = CardSources.None;

    /// <summary>The card has no template to draw it with, or is gone.</summary>
    [ObservableProperty]
    private bool _cannotShow;

    /// <summary>The card's text being edited in place, or null.</summary>
    [ObservableProperty]
    private CardTextEditor? _textEditor;

    /// <summary>The window should close: the card was deleted.</summary>
    public event EventHandler? Gone;

    /// <summary>Starts editing the text under <paramref name="point"/> (card points), after a double-click.</summary>
    public bool EditTextAt(PointD point)
    {
        TextEditor?.Finish();
        if (Current.Cards.GetValueOrDefault(Card) is not { } card || TemplateOf(card) is not { } template)
        {
            return false;
        }

        if (CardTextEditor.At(_project, template, card, Sources, point) is not { } editor)
        {
            return false;
        }

        editor.Changed += OnTextEdited;
        editor.Ended += OnTextEditEnded;
        TextEditor = editor;
        Refresh();
        return true;
    }

    /// <summary>This card in the 3D window, which follows Previous and Next too.</summary>
    [RelayCommand]
    private void ShowIn3D() => _project.ShowIn3D(this);

    [RelayCommand(CanExecute = nameof(CanGoPrevious))]
    private void Previous() => Go(-1);

    [RelayCommand(CanExecute = nameof(CanGoNext))]
    private void Next() => Go(+1);

    private bool CanGoPrevious() => Place > 0;

    private bool CanGoNext() => Place >= 0 && Place < _order.Count - 1;

    private int Place => _order.ToList().IndexOf(Card);

    private Project Current => _project.Document.Current;

    public void Dispose()
    {
        TextEditor?.Finish();
        _project.Document.Changed -= OnDocumentChanged;
        _project.Typesetter.Changed -= OnSourcesChanged;
        _project.Pictures.Changed -= OnSourcesChanged;
        _project.ArtPictures.Changed -= OnSourcesChanged;
        _project.ArtFilesChanged -= OnSourcesChanged;
        _project.ShownAsChanged -= OnSourcesChanged;
    }

    private void Go(int step)
    {
        TextEditor?.Finish();

        // Cards deleted since the window opened are stepped over.
        for (var i = Place + step; i >= 0 && i < _order.Count; i += step)
        {
            if (Current.Cards.ContainsKey(_order[i]))
            {
                Card = _order[i];
                Refresh();
                return;
            }
        }
    }

    private Template? TemplateOf(Card card) =>
        Current.FindSet(card.Set)?.TemplateFor(card) is { } id ? Current.FindTemplate(id) : null;

    private void Refresh()
    {
        if (Current.Cards.GetValueOrDefault(Card) is not { } card)
        {
            Gone?.Invoke(this, EventArgs.Empty);
            return;
        }

        Label = _project.CardLabel(card);
        if (TemplateOf(card) is not { } template)
        {
            CannotShow = true;
            Drawing = null;
            Sources = CardSources.None;
            return;
        }

        var drawing = CardEvaluator.Evaluate(Current, template, TextEditor?.Preview(card) ?? card, v => Wording.Of(v));
        CannotShow = false;
        Sources = _project.Prepare(drawing);
        Drawing = drawing;
    }

    private void OnDocumentChanged(object? sender, ChangeSet changes) => Refresh();

    private void OnSourcesChanged(object? sender, EventArgs e) => Refresh();

    private void OnTextEdited(object? sender, EventArgs e) => Refresh();

    private void OnTextEditEnded(object? sender, EventArgs e)
    {
        if (sender is CardTextEditor editor)
        {
            editor.Changed -= OnTextEdited;
            editor.Ended -= OnTextEditEnded;
        }

        if (ReferenceEquals(sender, TextEditor))
        {
            TextEditor = null;
            Refresh();
        }
    }
}
