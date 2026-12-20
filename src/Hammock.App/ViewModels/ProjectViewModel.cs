using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.App.Typesetting;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Editing;
using Hammock.Model.Units;
using Hammock.Services.Projects;

namespace Hammock.App.ViewModels;

/// <summary>A set in the set list.</summary>
internal sealed record SetItem(SetId Id, string Name, int CardCount, string CardSize);

/// <summary>An open project: its sets, the card grid of the selected set, and the detail form of the selected cards.</summary>
internal sealed partial class ProjectViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IDialogs _dialogs;
    private readonly Action<string> _showError;

    public ProjectViewModel(ProjectSession session, IDialogs dialogs, Action<string> showError)
    {
        Session = session;
        _dialogs = dialogs;
        _showError = showError;
        Typesetter = new Typesetter(session.Fonts);
        Grid = new CardGridViewModel(this);
        Detail = new CardDetailViewModel(this);
        RefreshSets();
        SelectedSet = Sets.FirstOrDefault();
        Design = new DesignViewModel(this, dialogs);
        Document.Changed += OnChanged;
        Session.OwnFilesChanged += OnOwnFilesChanged;
    }

    // A restored snapshot brought back fonts (or graphics): load them again.
    private void OnOwnFilesChanged(object? sender, EventArgs e) => Typesetter.Reload();

    public ProjectSession Session { get; }

    /// <summary>The project's fonts, and the engine that sets its text frames.</summary>
    public Typesetter Typesetter { get; }

    public Document Document => Session.Document;

    public string Name => Document.Current.Name;

    public ObservableCollection<SetItem> Sets { get; } = [];

    public CardGridViewModel Grid { get; }

    public CardDetailViewModel Detail { get; }

    /// <summary>The Design mode: templates and the canvas.</summary>
    public DesignViewModel Design { get; }

    [ObservableProperty]
    private SetItem? _selectedSet;

    partial void OnSelectedSetChanged(SetItem? value)
    {
        Grid.Reload();
        Design?.Refresh();
    }

    public ValueTask DisposeAsync()
    {
        Document.Changed -= OnChanged;
        Session.OwnFilesChanged -= OnOwnFilesChanged;
        Design.Dispose();
        Typesetter.Dispose();
        return Session.DisposeAsync();
    }

    public void ShowError(string message) => _showError(message);

    /// <summary>Runs a command; a refused edit becomes a message instead of a crash.</summary>
    public bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (InvalidEditException)
        {
            ShowError(Strings.Error_EditRefused);
            return false;
        }
    }

    /// <summary>Sets one field of some cards from typed text, as one step. Returns false (with a message) if the text doesn't fit the field.</summary>
    public bool SetFromText(IReadOnlyCollection<CardId> cards, FieldId fieldId, string text)
    {
        if (Document.Current.Schema.Find(fieldId) is not { } field)
        {
            return false;
        }

        var (value, _) = ValueText.FromText(text, field.Type, Wording.Culture, Wording.YesNo);
        if (value is null && !string.IsNullOrWhiteSpace(text))
        {
            ShowError(Wording.Format(Strings.Error_NotYesNo, text));
            return false;
        }

        if (value is ChoiceValue c && !field.Choices.Contains(c.Choice))
        {
            ShowError(Wording.Format(Strings.Error_NotAChoice, c.Choice, field.Name));
            return false;
        }

        if (value is MultiChoiceValue m && m.Choices.FirstOrDefault(x => !field.Choices.Contains(x)) is { } unknown)
        {
            ShowError(Wording.Format(Strings.Error_NotAChoice, unknown, field.Name));
            return false;
        }

        return SetValue(cards, fieldId, value);
    }

    public bool SetValue(IReadOnlyCollection<CardId> cards, FieldId field, FieldValue? value) => Try(() =>
    {
        if (cards.Count == 1)
        {
            Session.Commands.SetValue(cards.First(), field, value);
        }
        else
        {
            Session.Commands.SetValues(cards, field, value);
        }
    });

    // --- Sets ---

    [RelayCommand]
    private async Task AddSetAsync()
    {
        var name = await _dialogs.PromptAsync(Strings.Dialog_AddSetTitle, Strings.Dialog_SetName,
            Session.Commands.FreeSetName(Strings.DefaultNewSetName), n => Wording.Of(Session.Commands.CheckSetName(n)));
        if (name is not null && Try(() => Session.Commands.AddSet(name, Document.Current.FindSet(SelectedSet?.Id ?? default)?.CardSize)))
        {
            SelectedSet = Sets.Last();
        }
    }

    [RelayCommand]
    private async Task RenameSetAsync(SetItem? set)
    {
        if ((set ?? SelectedSet) is not { } s)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(Strings.Dialog_RenameSetTitle, Strings.Dialog_SetName, s.Name,
            n => Wording.Of(Session.Commands.CheckSetName(n, s.Id)));
        if (name is not null)
        {
            Try(() => Session.Commands.RenameSet(s.Id, name));
        }
    }

    [RelayCommand]
    private async Task ChangeCardSizeAsync(SetItem? set)
    {
        if ((set ?? SelectedSet) is not { } s)
        {
            return;
        }

        (string Name, PhysicalSize Size)[] presets =
        [
            (Strings.Size_Poker, PhysicalSize.Cards.Poker),
            (Strings.Size_Bridge, PhysicalSize.Cards.Bridge),
            (Strings.Size_Japanese, PhysicalSize.Cards.Japanese),
            (Strings.Size_Tarot, PhysicalSize.Cards.Tarot),
            (Strings.Size_MiniAmerican, PhysicalSize.Cards.MiniAmerican),
            (Strings.Size_MiniEuropean, PhysicalSize.Cards.MiniEuropean),
        ];
        var options = presets.Select(p => new DialogOption(Wording.Format(Strings.Size_Preset, p.Name, SizeText(p.Size))))
            .Append(new DialogOption(Strings.Size_Custom)).ToList();
        var chosen = await _dialogs.ChooseAsync(Strings.Dialog_CardSizeTitle, Wording.Format(Strings.Dialog_CardSizeMessage, s.Name, s.CardSize), options);
        if (chosen is not { } index)
        {
            return;
        }

        var size = index < presets.Length ? presets[index].Size : await AskCustomSizeAsync(Document.Current.FindSet(s.Id)!.CardSize);
        if (size is { } newSize)
        {
            Try(() => Session.Commands.ChangeCardSize(s.Id, newSize));
        }
    }

    private async Task<PhysicalSize?> AskCustomSizeAsync(PhysicalSize current)
    {
        string? Check(string t) => LengthText.TryParse(t, Wording.Culture, LengthUnit.Millimetre, out var l) && l > Length.Zero ? null : Strings.Error_NotALength;
        var width = await _dialogs.PromptAsync(Strings.Dialog_CardSizeTitle, Strings.Dialog_CardWidth, LengthText.Format(current.Width, LengthUnit.Millimetre, Wording.Culture), Check);
        var height = width is null ? null : await _dialogs.PromptAsync(Strings.Dialog_CardSizeTitle, Strings.Dialog_CardHeight, LengthText.Format(current.Height, LengthUnit.Millimetre, Wording.Culture), Check);
        if (width is null || height is null)
        {
            return null;
        }

        LengthText.TryParse(width, Wording.Culture, LengthUnit.Millimetre, out var w);
        LengthText.TryParse(height, Wording.Culture, LengthUnit.Millimetre, out var h);
        return new PhysicalSize(w, h);
    }

    [RelayCommand]
    private async Task DeleteSetAsync(SetItem? set)
    {
        if ((set ?? SelectedSet) is not { } s)
        {
            return;
        }

        if (Sets.Count == 1)
        {
            ShowError(Strings.Error_LastSet);
            return;
        }

        SetId? moveTo = null;
        if (s.CardCount > 0)
        {
            var other = Sets.First(x => x.Id != s.Id);
            var choice = await _dialogs.ChooseAsync(Strings.Dialog_DeleteSetTitle, Wording.Format(Strings.Dialog_DeleteSetMessage, s.Name, s.CardCount),
            [
                new(Wording.Format(Strings.Dialog_DeleteSetMove, other.Name), IsDefault: true),
                new(Wording.Format(Strings.Dialog_DeleteSetWithCards, s.CardCount), IsDestructive: true),
                new(Strings.Button_Cancel),
            ]);
            if (choice is not (0 or 1))
            {
                return;
            }

            moveTo = choice == 0 ? other.Id : null;
        }

        Try(() => Session.Commands.DeleteSet(s.Id, moveTo));
    }

    // --- Cards ---

    [RelayCommand]
    private void AddCard()
    {
        if (SelectedSet is { } s)
        {
            Grid.ClearFilter();
            Try(() => Grid.Select([Session.Commands.AddCard(s.Id)]));
        }
    }

    [RelayCommand]
    private void DuplicateCards()
    {
        if (Grid.Selection.Count > 0)
        {
            Try(() => Grid.Select(Session.Commands.DuplicateCards(Grid.Selection)));
        }
    }

    [RelayCommand]
    private void DeleteCards()
    {
        if (Grid.Selection.Count > 0)
        {
            Try(() => Session.Commands.DeleteCards(Grid.Selection));
        }
    }

    [RelayCommand]
    private async Task MoveCardsAsync()
    {
        var cards = Grid.Selection;
        var others = Sets.Where(s => s.Id != SelectedSet?.Id).ToList();
        if (cards.Count == 0 || others.Count == 0)
        {
            return;
        }

        var choice = await _dialogs.ChooseAsync(Strings.Dialog_MoveCardsTitle, Wording.Format(Strings.Dialog_MoveCardsMessage, cards.Count),
            [.. others.Select(s => new DialogOption(s.Name)), new DialogOption(Strings.Button_Cancel)]);
        if (choice is { } i && i < others.Count)
        {
            Try(() => Session.Commands.MoveCards(cards, others[i].Id));
        }
    }

    public static string SizeText(PhysicalSize size) =>
        Wording.Format(Strings.Size_Format, LengthText.Format(size.Width, LengthUnit.Millimetre, Wording.Culture), LengthText.Format(size.Height, LengthUnit.Millimetre, Wording.Culture));

    private void OnChanged(object? sender, ChangeSet changes)
    {
        if (changes.ProjectChanged)
        {
            OnPropertyChanged(nameof(Name));
        }

        if (!changes.Sets.IsEmpty || changes.SetOrderChanged || !changes.Cards.Added.IsEmpty || !changes.Cards.Removed.IsEmpty || !changes.Cards.Changed.IsEmpty)
        {
            RefreshSets();
        }

        Grid.Apply(changes);
        Detail.Refresh();
        Design.Refresh();
    }

    private void RefreshSets()
    {
        var p = Document.Current;
        var counts = p.Cards.Values.GroupBy(c => c.Set).ToDictionary(g => g.Key, g => g.Count());
        var items = p.Sets.Select(s => new SetItem(s.Id, s.Name, counts.GetValueOrDefault(s.Id), SizeText(s.CardSize))).ToList();
        if (items.SequenceEqual(Sets))
        {
            return;
        }

        var selected = SelectedSet?.Id;
        Sets.Clear();
        foreach (var item in items)
        {
            Sets.Add(item);
        }

        SelectedSet = Sets.FirstOrDefault(s => s.Id == selected) ?? Sets.FirstOrDefault();
    }
}
