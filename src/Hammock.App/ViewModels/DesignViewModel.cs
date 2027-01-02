using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.App.Typesetting;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Imaging;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Editing;
using Hammock.Services.Layouts;
using Hammock.Services.Graphics.Svg;
using Hammock.Services.Projects;

namespace Hammock.App.ViewModels;

/// <summary>
/// A template in the designer's list, with the cards of the selected set it is for (<see cref="Use"/>, e.g. "24 cards · Type
/// is Spell"); <see cref="IsSetTemplate"/> marks the one for every card without another.
/// </summary>
internal sealed record TemplateItem(TemplateId Id, string Name, bool IsSetTemplate, string Use, bool IsUsed);

/// <summary>What the Back list can choose for the selected template (decision X).</summary>
internal enum BackChoiceKind
{
    /// <summary>No back: the cards print fronts only.</summary>
    None,

    /// <summary>A new, empty back to design.</summary>
    New,

    /// <summary>A back another template already uses, shared.</summary>
    Shared,
}

/// <summary>One choice in the Back list: no back, a new one, or a back to share (<see cref="Id"/>).</summary>
internal sealed record BackChoice(BackChoiceKind Kind, TemplateId? Id, string Label);

/// <summary>
/// A card the designer can preview the template with; <see cref="Overset"/> marks one whose text doesn't fit, and
/// <see cref="Uses"/> one that is drawn with another template.
/// </summary>
internal sealed partial class PreviewCard(CardId id, string label, string? uses = null) : ObservableObject
{
    public CardId Id { get; } = id;

    public string Label { get; } = label;

    /// <summary>The template the card is drawn with, when it isn't the one on the canvas, e.g. "uses Spell frame".</summary>
    public string? Uses { get; } = uses;

    [ObservableProperty]
    private bool _overset;

    /// <summary>Whether this item shows the same card under the same name, so the list can keep it.</summary>
    public bool Same(PreviewCard other) => Id == other.Id && Label == other.Label && Uses == other.Uses;
}

/// <summary>How a row of the layers panel looks: what <see cref="LayerRow"/> shows, compared to keep the list's place.</summary>
internal sealed record LayerLook(
    LayerId Id, string Name, int Depth, string Kind, bool Visible, bool Locked, bool IsContainer, bool IsExpanded,
    bool HiddenByFolder, bool LockedByFolder, string? ShowCondition);

/// <summary>
/// One row of the layers panel: a layer, indented by how deep it sits in groups and folders, with its eye, lock and
/// delete buttons. A group or folder opens and closes; a layer in a hidden or locked folder shows faintly.
/// </summary>
internal sealed partial class LayerRow(DesignViewModel owner, LayerLook look) : ObservableObject
{
    public LayerLook Look { get; } = look;

    public LayerId Id => Look.Id;

    public string Name => Look.Name;

    public int Depth => Look.Depth;

    /// <summary>The icon key for the layer's kind.</summary>
    public string Kind => Look.Kind;

    public double Indent => Depth * 14;

    public bool Visible => Look.Visible;

    public bool Locked => Look.Locked;

    /// <summary>A group or folder, which opens to show its layers.</summary>
    public bool IsContainer => Look.IsContainer;

    public bool IsExpanded => Look.IsExpanded;

    /// <summary>The row shows faintly: a folder or group holding it is hidden, so it is too.</summary>
    public bool HiddenByFolder => Look.HiddenByFolder;

    /// <summary>A folder or group holding it is locked, so it is too.</summary>
    public bool LockedByFolder => Look.LockedByFolder;

    public bool Dimmed => HiddenByFolder || !Visible;

    /// <summary>The cards it shows on, e.g. "Shows only when Rarity is Rare"; null when it shows on every card.</summary>
    public string? ShowCondition => Look.ShowCondition;

    public bool HasShowCondition => ShowCondition is not null;

    /// <summary>The name is being typed over, in the row itself.</summary>
    [ObservableProperty]
    private bool _isRenaming;

    [ObservableProperty]
    private string _newName = "";

    [RelayCommand]
    private void ToggleVisible() => owner.SetVisible(Id, !Visible);

    [RelayCommand]
    private void ToggleLocked() => owner.SetLocked(Id, !Locked);

    [RelayCommand]
    private void ToggleExpanded() => owner.SetExpanded(Id, !IsExpanded);

    [RelayCommand]
    private void EditShowCondition() => owner.ShowOnlyWhenFor(Id);

    /// <summary>Starts typing a new name over the old one.</summary>
    public void BeginRename()
    {
        NewName = Name;
        IsRenaming = true;
    }

    /// <summary>Applies the typed name (an empty one is ignored), or with <paramref name="keep"/> false, puts the old one back.</summary>
    public void EndRename(bool keep)
    {
        if (!IsRenaming)
        {
            return;
        }

        IsRenaming = false;
        if (keep && !string.IsNullOrWhiteSpace(NewName) && NewName.Trim() != Name)
        {
            owner.RenameLayer(Id, NewName);
        }
    }
}

/// <summary>
/// The Design mode: the project's templates, the open template's layers, the canvas session (selection and
/// tools), the selected layer's properties in millimetres (decision I), and the card it is previewed with.
/// </summary>
internal sealed partial class DesignViewModel : ObservableObject, IDisposable
{
    private readonly ProjectViewModel _project;
    private bool _following;
    private readonly IDialogs _dialogs;

    /// <summary>The dialogs this tab asks with, for the panels inside it.</summary>
    internal IDialogs Dialogs => _dialogs;
    private readonly HashSet<LayerId> _collapsed = [];
    private bool _syncing;

    public DesignViewModel(ProjectViewModel project, IDialogs dialogs)
    {
        _project = project;
        _dialogs = dialogs;
        Appearance = new AppearanceViewModel(this);
        Finish = new FinishViewModel(this);
        Swatches = new SwatchesViewModel(this, dialogs);
        Text = new TextViewModel(this, dialogs);
        Symbols = new SymbolsViewModel(this, dialogs);
        Keywords = new KeywordsViewModel(this, dialogs);
        TextRules = new TextRulesViewModel(this, dialogs);
        Art = new CardArtViewModel(this, dialogs);
        Bindings = new BindingsViewModel(this);
        CardData = new CardDataViewModel(this);
        Nodes = new NodeEditorViewModel(this);
        EditLookCommand = new RelayCommand(EditLook, () => HasSingleSelection);
        _project.Typesetter.Changed += OnFontsChanged;
        _project.Pictures.Changed += OnPicturesChanged;
        _project.ArtPictures.Changed += OnPicturesChanged;
        _project.ArtFilesChanged += OnPicturesChanged;
        _project.ShownAsChanged += OnPicturesChanged;
        Names = new LayerNames(Strings.Layer_Rectangle, Strings.Layer_Ellipse, Strings.Layer_ArtFrame, Strings.Layer_Group, Strings.Layer_Path, Strings.Layer_ClipGroup, Strings.Layer_Text);
        Refresh();
    }

    private TemplateCommands Commands => _project.Session.Templates;

    /// <summary>The project this designer edits, for the panels that work alongside it.</summary>
    public ProjectViewModel Owner => _project;

    /// <summary>The Fill and Outline panel.</summary>
    public AppearanceViewModel Appearance { get; }

    /// <summary>The Finish panel: foil, gloss and height.</summary>
    public FinishViewModel Finish { get; }

    /// <summary>The Swatches panel.</summary>
    public SwatchesViewModel Swatches { get; }

    /// <summary>The Text panel.</summary>
    public TextViewModel Text { get; }

    /// <summary>The Symbols panel.</summary>
    public SymbolsViewModel Symbols { get; }

    /// <summary>The Keywords panel.</summary>
    public KeywordsViewModel Keywords { get; }

    /// <summary>The Text rules panel.</summary>
    public TextRulesViewModel TextRules { get; }

    /// <summary>The Card art panel.</summary>
    public CardArtViewModel Art { get; }

    /// <summary>The notes under properties that come from card fields.</summary>
    public BindingsViewModel Bindings { get; }

    /// <summary>The Card data panel: fields to drag onto layers.</summary>
    public CardDataViewModel CardData { get; }

    /// <summary>The node panel under the canvas: the selected layer's look (Phase 5).</summary>
    public NodeEditorViewModel Nodes { get; }

    /// <summary>Layer menu → Edit look…: shows the node panel on the selected layer's look.</summary>
    public RelayCommand EditLookCommand { get; }

    private void EditLook()
    {
        _project.Preferences.Set(_project.Preferences.Current with { ShowNodeEditor = true });
        Nodes.Refresh();
    }

    /// <summary>The template the canvas shows (or a symbol's view); null with none.</summary>
    public Template? ShownTemplate => Session is { } session ? SessionTemplate(session) : null;

    /// <summary>The card the template is previewed with, or a blank card when there is none.</summary>
    public Card PreviewCardOrBlank => PreviewCard is { } p && Current.Cards.TryGetValue(p.Id, out var c) ? c : BlankCard;

    // One blank card, so what is worked out from a card's identity stays the same from one refresh to the next.
    private static readonly Card BlankCard = Card.Create(default);

    /// <summary>Opens the colour picker for a colour that can't come from a card field (a node's); null when cancelled.</summary>
    public async Task<Colour?> PickPlainColourAsync(Colour start)
    {
        var picker = new ColourPickerViewModel(_project, _dialogs, start, offerSwatches: true);
        return await _dialogs.PickColourAsync(picker) ? picker.Colour : null;
    }

    /// <summary>The selected set's cards that are drawn with this template, or all of them while none is.</summary>
    public IReadOnlyList<Card> TemplateCards
    {
        get
        {
            var set = CurrentSet;
            var cards = set is null ? [] : Current.CardsIn(set.Id).ToList();
            var own = cards.Where(c => set!.TemplateFor(c) == SelectedTemplate?.Id).ToList();
            return own.Count > 0 ? own : cards;
        }
    }

    private CardSet? CurrentSet => _project.SelectedSet is { } s ? Current.FindSet(s.Id) : null;

    /// <summary>
    /// Opens the colour picker for a colour of the selected layers, offering to take it from a card field. OK applies
    /// the colour with <paramref name="apply"/> and binds (or unbinds) <paramref name="property"/> of
    /// <paramref name="layers"/>, as one undo step. The colour stays the layer's own, shown on cards whose value
    /// names no colour.
    /// </summary>
    public async Task PickLayerColourAsync(Colour start, BoundProperty property, IReadOnlyList<LayerId> layers, Action<Colour> apply)
    {
        if (Session is not { } session || layers.Count == 0)
        {
            return;
        }

        var bound = layers.Select(l => session.Template.BindingOf(l, property)).Distinct().ToList();
        var picker = new ColourPickerViewModel(_project, _dialogs, start, offerSwatches: true, TemplateCards, bound is [{ } field] ? field : null);
        if (!await _dialogs.PickColourAsync(picker) || Session is not { } now || now.TemplateId != session.TemplateId)
        {
            return;
        }

        _project.BeginMergedEdits();
        try
        {
            apply(picker.Colour);
            foreach (var layer in layers.Where(l => now.Template.FindLayer(l) is not null && now.Template.BindingOf(l, property) != picker.Field))
            {
                Do(() => Commands.Bind(now.TemplateId, layer, property, picker.Field));
            }
        }
        finally
        {
            _project.EndMergedEdits();
        }
    }

    /// <summary>Opens the colour picker for a colour that can't come from a field (a gradient stop); null when cancelled.</summary>
    public async Task<Colour?> PickColourAsync(Colour start)
    {
        var picker = new ColourPickerViewModel(_project, _dialogs, start);
        return await _dialogs.PickColourAsync(picker) ? picker.Colour : null;
    }

    /// <summary>Runs a change; a refused edit becomes a message, and so does one the layers can't take (a clipping mask that isn't a shape, say).</summary>
    public void Do(Action action)
    {
        try
        {
            _project.Try(action);
        }
        catch (InvalidOperationException e) when (e is not ObjectDisposedException)
        {
            _project.ShowError(Strings.Error_EditRefused);
        }
    }

    private Project Current => _project.Document.Current;

    public LayerNames Names { get; }

    public ObservableCollection<TemplateItem> Templates { get; } = [];

    public ObservableCollection<LayerRow> Layers { get; } = [];

    public ObservableCollection<PreviewCard> PreviewCards { get; } = [];

    /// <summary>The selected rows of the layers panel, kept in step with the canvas selection.</summary>
    public ObservableCollection<LayerRow> SelectedLayers { get; } = [];

    /// <summary><see cref="SelectedLayers"/> changed, once for the whole change: the layers panel shows it.</summary>
    public event EventHandler? LayerSelectionChanged;

    [ObservableProperty]
    private TemplateItem? _selectedTemplate;

    /// <summary>0 while the canvas shows the selected template's front, 1 while it shows its back (decision X).</summary>
    [ObservableProperty]
    private int _side;

    /// <summary>The Back list: no back, a new one, and the backs other templates use.</summary>
    public ObservableCollection<BackChoice> BackChoices { get; } = [];

    [ObservableProperty]
    private BackChoice? _selectedBack;

    /// <summary>The selected template's back, when it has one.</summary>
    private TemplateId? BackOfSelected => SelectedTemplate is { } t ? Current.FindTemplate(t.Id)?.Back : null;

    /// <summary>Whether the selected template has a back, so the Back side can be shown.</summary>
    public bool HasBack => BackOfSelected is not null;

    /// <summary>Whether the canvas shows the selected template's back.</summary>
    public bool IsShowingBack => Side == 1 && HasBack;

    // The template the canvas works on: the selected one, or its back.
    private TemplateId? ShownTemplateId => IsShowingBack ? BackOfSelected : SelectedTemplate?.Id;

    [RelayCommand]
    private void ShowFront() => Side = 0;

    [RelayCommand]
    private void ShowBack() => Side = HasBack ? 1 : 0;

    partial void OnSideChanged(int value)
    {
        if (_syncing)
        {
            return;
        }

        if (value == 1 && !HasBack)
        {
            Side = 0;
            return;
        }

        _editingSymbol = null;
        OnPropertyChanged(nameof(IsShowingBack));
        OpenSession(ShownTemplateId);
    }

    partial void OnSelectedBackChanged(BackChoice? value)
    {
        if (_syncing || value is null || SelectedTemplate is not { } front)
        {
            return;
        }

        switch (value.Kind)
        {
            case BackChoiceKind.New:
                if (_project.Try(() => Commands.NewBack(front.Id, Wording.Format(Strings.Design_BackName, front.Name))))
                {
                    Side = 1;
                }

                break;
            case BackChoiceKind.Shared when value.Id is { } shared:
                _project.Try(() => Commands.UseBack(front.Id, shared));
                break;
            case BackChoiceKind.None:
                _project.Try(() => Commands.UseBack(front.Id, null));
                break;
        }

        Refresh();
    }

    // The Back list for the selected template, with its back chosen.
    private void RefreshBacks()
    {
        List<BackChoice> choices = [new(BackChoiceKind.None, null, Strings.Design_NoBack), new(BackChoiceKind.New, null, Strings.Design_NewBack)];
        var size = SelectedTemplate is { } front ? Current.FindTemplate(front.Id)?.Size : null;
        choices.AddRange(Commands.Backs().Where(b => b.Size == size || b.Size.Rotated == size).Select(b => new BackChoice(BackChoiceKind.Shared, b.Id, b.Name)));
        if (!choices.SequenceEqual(BackChoices))
        {
            Replace(BackChoices, choices);
        }

        var back = BackOfSelected;
        SelectedBack = back is { } id ? BackChoices.FirstOrDefault(c => c.Id == id) : BackChoices[0];
        if (back is null)
        {
            Side = 0;
        }

        OnPropertyChanged(nameof(HasBack));
        OnPropertyChanged(nameof(IsShowingBack));
    }

    [ObservableProperty]
    private PreviewCard? _previewCard;

    /// <summary>
    /// Whether a card chosen in "Preview with" is tried on the open template, rather than opening its own (ADR 0054).
    /// </summary>
    [ObservableProperty]
    private bool _keepsTemplate;

    /// <summary>
    /// Whether there is a choice to make: the open template has cards of its own, and others are drawn with another. One
    /// that no card uses yet is always kept, as it can only be seen with other templates' cards.
    /// </summary>
    public bool CanKeepTemplate => PreviewCards.Any(p => p.Uses is null) && PreviewCards.Any(p => p.Uses is not null);

    [ObservableProperty]
    private DesignSession? _session;

    [ObservableProperty]
    private DisplayList? _drawing;

    /// <summary>The preview card's text, laid out, and its pictures: what the canvas draws the card with.</summary>
    [ObservableProperty]
    private CardSources _sources = CardSources.None;

    [ObservableProperty]
    private string? _templateLabel;

    public bool HasTemplate => Session is not null;

    public bool HasSingleSelection => Session?.Selection.Count == 1;

    public bool HasSelection => Session?.Selection.Count > 0;

    /// <summary>Whether the selected layers are evenly spaced in a row or column (smart selection, decision T).</summary>
    public bool HasSpread => Spacing.Length > 0;

    /// <summary>The gap between the evenly spaced selected layers, in millimetres; typing one sets every gap.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSpread))]
    private string _spacing = "";

    private string? _spacingShown;

    /// <summary>The Spacing box lost focus or stepped: every gap takes its value.</summary>
    public void CommitSpacing()
    {
        if (Session is not { Spread: not null } session || Spacing == _spacingShown)
        {
            return;
        }

        if (TryMm(Spacing, out var gap) && gap >= 0)
        {
            _project.Try(() => session.SetSpacing(gap));
        }

        RefreshSpacing();
    }

    private void RefreshSpacing()
    {
        _spacingShown = Session?.Spread is { } spread ? Mm(spread.Gap) : "";
        Spacing = _spacingShown;
    }

    public DesignTool Tool => Session?.Tool ?? DesignTool.Select;

    /// <summary>What F1 on the canvas opens: how to use the tool in hand.</summary>
    public string GuideTopic => Tool switch
    {
        _ when Tool.EditsPoints() => "designing-templates.md#the-pen-and-direct-selection",
        DesignTool.Gradient => "designing-templates.md#the-gradient-tool",
        DesignTool.Text => "designing-templates.md#text-frames",
        DesignTool.ArtFrame => "pictures-and-card-art.md#card-art",
        _ => "designing-templates.md#tools",
    };

    public bool IsSelectTool => Tool == DesignTool.Select;

    public bool IsRectangleTool => Tool == DesignTool.Rectangle;

    public bool IsEllipseTool => Tool == DesignTool.Ellipse;

    public bool IsArtFrameTool => Tool == DesignTool.ArtFrame;

    public bool IsTextTool => Tool == DesignTool.Text;

    /// <summary>The pen, or one of the tools kept under it.</summary>
    public bool IsPenTool => Tool.IsPenGroup();

    /// <summary>The tool the pen's button shows and picks: the one of its group used last, as in Illustrator.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PenGroupIcon), nameof(PenGroupTip))]
    private DesignTool _penGroupTool = DesignTool.Pen;

    public string PenGroupIcon => "Icon." + PenGroupTool;

    public string PenGroupTip => PenGroupTool switch
    {
        DesignTool.AddAnchor => Strings.Tool_AddAnchor,
        DesignTool.DeleteAnchor => Strings.Tool_DeleteAnchor,
        DesignTool.AnchorPoint => Strings.Tool_AnchorPoint,
        DesignTool.Scissors => Strings.Tool_Scissors,
        _ => Strings.Tool_Pen,
    };

    public bool IsDirectSelectTool => Tool == DesignTool.DirectSelect;

    public bool IsGradientTool => Tool == DesignTool.Gradient;

    /// <summary>The selected set, which templates are made for; nothing can be designed without one.</summary>
    public bool HasSet => _project.SelectedSet is not null;

    /// <summary>A set is chosen but there is no template to open yet.</summary>
    public bool ShowNoTemplate => HasSet && !HasTemplate;

    // --- Properties of the one selected layer, as text in millimetres ---

    [ObservableProperty]
    private string _layerName = "";

    [ObservableProperty]
    private string _x = "";

    [ObservableProperty]
    private string _y = "";

    [ObservableProperty]
    private string _width = "";

    [ObservableProperty]
    private string _height = "";

    [ObservableProperty]
    private string _rotation = "";

    [ObservableProperty]
    private string _opacity = "";

    partial void OnSelectedTemplateChanged(TemplateItem? value)
    {
        if (_syncing)
        {
            return;
        }

        _editingSymbol = null;
        _syncing = true;
        try
        {
            RefreshBacks();
            RefreshPreviews();
        }
        finally
        {
            _syncing = false;
        }

        OpenSession(ShownTemplateId);

        // Chosen in the list: it is shown with a card of its own, if it has one.
        if (!_following && PreviewCard is { Uses: not null } && PreviewCards.FirstOrDefault(p => p.Uses is null) is { } own)
        {
            PreviewCard = own;
        }
    }

    // The design canvas works on one template, or on the view of a drawn symbol (decision Q): a new session for it.
    private void OpenSession(TemplateId? id)
    {
        TextEditor?.Finish();
        if (Session is { } old)
        {
            old.Cancel();
            old.FinishPen();
            old.Changed -= OnSessionChanged;
        }

        Session = id is { } open ? new DesignSession(Commands, open, Names) : null;
        if (Session is not null)
        {
            Session.Changed += OnSessionChanged;
        }

        TellDrawingPath();
        OnPropertyChanged(nameof(HasTemplate));
        OnPropertyChanged(nameof(ShowNoTemplate));
        OnPropertyChanged(nameof(IsEditingSymbol));
        OnPropertyChanged(nameof(CanUseCardTools));
        ToolChanged();
        RefreshTemplate();
        ShowIsolation();
    }

    // --- Editing a symbol in place (decision Q, ADR 0038) ---

    private SymbolId? _editingSymbol;

    /// <summary>Whether the canvas shows a drawn symbol, alone on its own artboard, rather than the template.</summary>
    public bool IsEditingSymbol => _editingSymbol is not null && Session is not null;

    /// <summary>Whether the text and art frame tools can be used: not in a symbol, which holds only shapes and pictures.</summary>
    public bool CanUseCardTools => !IsEditingSymbol;

    /// <summary>
    /// Opens a drawn symbol on the canvas, alone on its own artboard and in isolation mode, with every drawing tool;
    /// every card that shows it updates as it is edited. Esc, or the template's step on the isolation bar, goes back.
    /// </summary>
    public void EditSymbol(SymbolId symbol)
    {
        if (SymbolDrawings.View(Current, SymbolDrawings.ViewOf(symbol)) is null)
        {
            return;
        }

        _editingSymbol = symbol;
        OpenSession(SymbolDrawings.ViewOf(symbol));
    }

    /// <summary>Back from a symbol to the template it was opened from.</summary>
    public void LeaveSymbol()
    {
        if (_editingSymbol is null)
        {
            return;
        }

        _editingSymbol = null;
        OpenSession(ShownTemplateId);
    }

    // The template the session works on: one of the project's, or a symbol's view; null once it is gone.
    private Template? SessionTemplate(DesignSession session) =>
        Current.FindTemplate(session.TemplateId) ?? SymbolDrawings.View(Current, session.TemplateId);

    /// <summary>
    /// The cards selected in Cards: the canvas previews the first of them, so the card chosen there is the one designed
    /// with (decision R), on the template it is drawn with (ADR 0054). A preview that is one of them stays.
    /// </summary>
    public void Follow(IReadOnlyList<CardId> cards)
    {
        if (cards.Count == 0)
        {
            return;
        }

        var card = PreviewCard is { } shown && cards.Contains(shown.Id) ? shown.Id : cards[0];
        var isNew = card != _followed;
        _followed = card;
        var wasFollowing = _following;
        _following = true;
        try
        {
            // Only when another card is chosen: a template picked by hand to try with this one stays.
            if (isNew && Current.Cards.TryGetValue(card, out var c) && CurrentSet?.TemplateFor(c) is { } template
                && template != SelectedTemplate?.Id && Templates.FirstOrDefault(t => t.Id == template) is { } item)
            {
                SelectedTemplate = item;
            }

            if (PreviewCard?.Id != card && PreviewCards.FirstOrDefault(p => p.Id == card) is { } follow)
            {
                PreviewCard = follow;
            }
        }
        finally
        {
            _following = wasFollowing;
        }
    }

    private CardId? _followed;

    /// <summary>Shows a card on the open template, whichever its own is: a card its variant rules match, say.</summary>
    public void TryOnTemplate(CardId card)
    {
        var kept = KeepsTemplate;
        KeepsTemplate = true;
        PreviewCard = PreviewCards.FirstOrDefault(p => p.Id == card) ?? PreviewCard;
        KeepsTemplate = kept;
    }

    // A card chosen in "Preview with" brings its own template with it.
    private void OpenTemplateOf(CardId card)
    {
        if (Current.Cards.TryGetValue(card, out var chosen) && CurrentSet?.TemplateFor(chosen) is { } template
            && Templates.FirstOrDefault(t => t.Id == template) is { } item)
        {
            _following = true;
            try
            {
                SelectedTemplate = item;
            }
            finally
            {
                _following = false;
            }
        }
    }

    partial void OnPreviewCardChanged(PreviewCard? value)
    {
        var chosen = !_syncing && !_following;
        // Chosen in "Preview with": Cards selects it too. Not when the list was rebuilt, or when following Cards.
        if (value is not null && chosen)
        {
            _followed = value.Id; // so Cards selecting it doesn't open its template
            if (!_project.Grid.Selection.Contains(value.Id))
            {
                _project.Grid.Select([value.Id]);
            }

            if (value.Uses is not null && CanKeepTemplate && !KeepsTemplate)
            {
                OpenTemplateOf(value.Id);
            }
        }

        if (TextEditor is { } editor && editor.Card != value?.Id)
        {
            editor.Finish();
        }

        // While the lists are rebuilt the open session may be on a template that is gone; everything is refreshed after.
        if (!_syncing)
        {
            RefreshDrawing();
            Text.Refresh();
            Nodes.Refresh();
        }
    }

    /// <summary>Opens the variant rules of the open template.</summary>
    [RelayCommand]
    private async Task ShowRulesAsync()
    {
        if (Session is { } session)
        {
            await _dialogs.ShowRulesEditorAsync(new RulesEditorViewModel(this, session.TemplateId));
        }
    }

    /// <summary>Brings everything up to date after any change to the project or a new set being chosen.</summary>
    public void Refresh()
    {
        OnPropertyChanged(nameof(HasSet));
        OnPropertyChanged(nameof(ShowNoTemplate));
        _syncing = true;
        try
        {
            // Backs (decision X) are reached from their fronts, by the Back side, never chosen on their own.
            var keep = SelectedTemplate?.Id;
            Replace(Templates, TemplateItems());
            keep = NewTemplateOfPreview(keep) ?? keep;
            var chosen = Templates.FirstOrDefault(t => t.Id == keep) ?? Templates.FirstOrDefault(t => t.IsSetTemplate) ?? Templates.FirstOrDefault();
            // While a symbol is open the session is on its view, not a template: it stays, unless the template it came from went.
            SelectedTemplate = chosen;
            RefreshBacks();
            var changed = _editingSymbol is not null ? chosen?.Id != keep : ShownTemplateId != Session?.TemplateId;
            RefreshPreviews();
            _syncing = false;
            if (changed)
            {
                OnSelectedTemplateChanged(chosen);
            }
            else
            {
                RefreshTemplate();
            }
        }
        finally
        {
            _syncing = false;
        }
    }

    // The project's templates, each with the cards of the selected set it is for.
    private List<TemplateItem> TemplateItems()
    {
        var set = CurrentSet;
        var use = set is null ? null : TemplateUse.Of(set, Current.Schema);
        var counts = set is null ? [] : Current.CardsIn(set.Id).GroupBy(set.TemplateFor).Where(g => g.Key is not null).ToDictionary(g => g.Key!.Value, g => g.Count());
        return [.. Current.Templates.Values
            .Where(t => !Current.IsBack(t.Id))
            .OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(t => new TemplateItem(t.Id, t.Name, set?.Template == t.Id, use is null ? "" : UseText(use, t, set!.CardSize, counts.GetValueOrDefault(t.Id)), set?.Templates.Contains(t.Id) == true))];
    }

    // "24 cards · Type is Spell", "61 cards · Every other card" or "Not used in this set", after its size when that isn't the set's.
    private string UseText(TemplateUse use, Template template, PhysicalSize size, int cards)
    {
        var text = UseText(use, template.Id, cards);
        return template.Size == size || template.Size.Rotated == size ? text : Wording.Format(Strings.Templates_Use, ProjectViewModel.SizeText(template.Size), text);
    }

    private string UseText(TemplateUse use, TemplateId template, int cards)
    {
        var reasons = use.Exceptions.Where(e => e.Template == template).Select(e => RuleText.When(e.When, Current.Schema)).ToList();
        if (use.ChooseBy is { } field && use.ByValue.Where(v => v.Template == template).Select(v => v.Value).ToList() is { Count: > 0 } values)
        {
            reasons.Add(RuleText.Clause(new Clause(field, Test.Is, [.. values]), Current.Schema));
        }

        if (use.EveryOther == template)
        {
            reasons.Add(use.ByValue.IsEmpty && use.Exceptions.IsEmpty ? Strings.Templates_EveryCard : Strings.Templates_EveryOther);
        }

        return reasons.Count == 0 ? Strings.Templates_NotUsed : Wording.Format(Strings.Templates_Use, Wording.Cards(cards), string.Join(Strings.Templates_Or, reasons));
    }

    // The preview card as last shown, with the template it was drawn with.
    private (Card Card, TemplateId? Template)? _previewed;

    // The card on the canvas was given another template by a change to its data (its Type, say): Design goes with it. A
    // change to which cards templates are for leaves the open template open.
    private TemplateId? NewTemplateOfPreview(TemplateId? open) =>
        _previewed is { } was && was.Template == open && Current.Cards.TryGetValue(was.Card.Id, out var card) && !ReferenceEquals(card, was.Card)
            && CurrentSet?.Id == card.Set && CurrentSet.TemplateFor(card) is { } now && now != open ? now : null;

    // "Preview with": the set's cards, those of one template together, in the order of the templates list. The order is the
    // same whichever template is open, so the wheel walks through every card.
    private void RefreshPreviews()
    {
        var previewId = PreviewCard?.Id;
        var set = CurrentSet;
        var previews = new List<PreviewCard>();
        var order = new List<int>();
        if (set is not null)
        {
            var places = Templates.Select((t, i) => (t.Id, i)).ToDictionary(t => t.Id, t => t.i);
            var name = Current.Schema.Fields.FirstOrDefault(f => f.Type is FieldType.Text);
            foreach (var card in Current.CardsIn(set.Id))
            {
                var label = name is not null && card.Get(name.Id) is { } v ? Wording.Of(v) : "";
                var uses = set.TemplateFor(card);
                order.Add(uses is { } used && places.TryGetValue(used, out var place) ? place : int.MaxValue);
                previews.Add(new PreviewCard(
                    card.Id,
                    label.Length > 0 ? label : Wording.Format(Strings.Design_CardNumber, previews.Count + 1),
                    uses == SelectedTemplate?.Id ? null : uses is { } id && Current.FindTemplate(id) is { } t ? Wording.Format(Strings.Templates_Uses, t.Name) : Strings.Templates_UsesNone));
            }

            previews = [.. previews.Zip(order).OrderBy(p => p.Second).Select(p => p.First)];
        }

        if (previews.Count != PreviewCards.Count || !previews.Zip(PreviewCards).All(p => p.First.Same(p.Second)))
        {
            foreach (var preview in previews)
            {
                preview.Overset = _project.TextChecks.Overset(preview.Id).Count > 0;
            }

            Replace(PreviewCards, previews);
            OnPropertyChanged(nameof(CanKeepTemplate));
        }

        PreviewCard = PreviewCards.FirstOrDefault(p => p.Id == previewId) ?? PreviewCards.FirstOrDefault();
    }

    private void OnSessionChanged(object? sender, EventArgs e)
    {
        if (Session?.Isolated != _isolatedShown)
        {
            ShowIsolation();
        }

        SyncSelection();
        RefreshProperties();
        RefreshPoints();
        RefreshSymmetry();
        RefreshSpacing();
        Appearance.Refresh();
        Finish.Refresh();
        Text.Refresh();
        Art.Refresh();
        Bindings.Refresh();
        Nodes.RefreshIfLayerChanged();
        ToolChanged();
        TellDrawingPath();
    }

    private void ToolChanged()
    {
        if (Tool.IsPenGroup())
        {
            PenGroupTool = Tool;
        }

        OnPropertyChanged(nameof(Tool));
        OnPropertyChanged(nameof(GuideTopic));
        OnPropertyChanged(nameof(IsSelectTool));
        OnPropertyChanged(nameof(IsRectangleTool));
        OnPropertyChanged(nameof(IsEllipseTool));
        OnPropertyChanged(nameof(IsArtFrameTool));
        OnPropertyChanged(nameof(IsTextTool));
        OnPropertyChanged(nameof(IsPenTool));
        OnPropertyChanged(nameof(IsDirectSelectTool));
        OnPropertyChanged(nameof(IsGradientTool));
    }

    private void RefreshTemplate()
    {
        // The symbol being edited is gone (deleted, or its making undone): back to the template.
        if (_editingSymbol is { } symbol && SymbolDrawings.View(Current, SymbolDrawings.ViewOf(symbol)) is null)
        {
            LeaveSymbol();
            return;
        }

        OnPropertyChanged(nameof(IsSideways));
        OnPropertyChanged(nameof(CardSize));
        var rows = new List<LayerRow>();
        if (Session is { } session && SessionTemplate(session) is { } template)
        {
            AddRows(rows, template, template.Layers, 0, hidden: false, locked: false);
            TemplateLabel = template.Name;
        }
        else
        {
            TemplateLabel = null;
        }

        if (!rows.Select(r => r.Look).SequenceEqual(Layers.Select(r => r.Look)))
        {
            _syncing = true;
            try
            {
                Layers.Clear();
                foreach (var row in rows)
                {
                    Layers.Add(row);
                }
            }
            finally
            {
                _syncing = false;
            }
        }

        RefreshDrawing();
        SyncSelection();
        RefreshProperties();
        RefreshPoints();
        RefreshSymmetry();
        Appearance.Refresh();
        Finish.Refresh();
        Text.Refresh();
        Swatches.Refresh();
        Symbols.Refresh();
        Keywords.Refresh();
        TextRules.Refresh();
        Nodes.Refresh();
    }

    /// <summary>Changes a list only if its items differ, so lists bound to it keep their place and selection.</summary>
    /// <summary>A card's text came to fit or stopped fitting: its mark in "Preview with" follows.</summary>
    public void MarkOverset(CardId card)
    {
        if (PreviewCards.FirstOrDefault(p => p.Id == card) is { } preview)
        {
            preview.Overset = _project.TextChecks.Overset(card).Count > 0;
        }
    }

    private static void Replace<T>(ObservableCollection<T> target, IReadOnlyList<T> items)
    {
        if (!items.SequenceEqual(target))
        {
            target.Clear();
            foreach (var item in items)
            {
                target.Add(item);
            }
        }
    }

    private void AddRows(List<LayerRow> rows, Template template, ValueList<Layer> layers, int depth, bool hidden, bool locked)
    {
        // The panel lists the top of the drawing first, as layers panels do.
        for (var i = layers.Count - 1; i >= 0; i--)
        {
            var l = layers[i];
            var expanded = l is GroupLayer && !_collapsed.Contains(l.Id);
            var condition = template.ShowConditionOf(l.Id) is { } when
                ? Wording.Format(Strings.Layer_ShowsOnlyWhen, RuleText.When(when, Current.Schema))
                : null;
            rows.Add(new LayerRow(this, new LayerLook(l.Id, l.Name, depth, KindIcon(l), l.Visible, l.Locked, l is GroupLayer, expanded, hidden, locked, condition)));
            if (l is GroupLayer g && expanded)
            {
                AddRows(rows, template, g.Layers, depth + 1, hidden || !l.Visible, locked || l.Locked);
            }
        }
    }

    private static string KindIcon(Layer layer) => layer switch
    {
        GroupLayer { IsFolder: true } => "Icon.Folder",
        GroupLayer => "Icon.Group",
        EllipseLayer => "Icon.Ellipse",
        ArtFrameLayer or ImageLayer => "Icon.ArtFrame",
        TextLayer => "Icon.Text",
        _ => "Icon.Rectangle",
    };

    private void RefreshDrawing()
    {
        _previewed = PreviewCard is { } previewed && Current.Cards.TryGetValue(previewed.Id, out var shown) ? (shown, CurrentSet?.TemplateFor(shown)) : null;
        if (Session is not { } session || SessionTemplate(session) is not { } template)
        {
            Drawing = null;
            Sources = CardSources.None;
            Art.Refresh();
            Bindings.Refresh();
            CardData.Refresh();
            return;
        }

        var card = PreviewCard is { } p && Current.Cards.TryGetValue(p.Id, out var c) ? c : Card.Create(default);
        card = TextEditor?.Preview(card) ?? card;
        var drawing = CardEvaluator.Evaluate(Current, template, card, v => Wording.Of(v));
        var isolated = session.Isolated is { } alone
            ? CardEvaluator.Evaluate(Current, TemplateEdits.ShowingOnly(template, alone), card, v => Wording.Of(v))
            : null;

        // Text and pictures first, so the canvas never draws the new card with the old card's.
        Sources = _project.Prepare(isolated is null ? drawing : new DisplayList(drawing.Size, drawing.Bleed, [.. drawing.Ops, .. isolated.Ops]));
        Drawing = drawing;
        IsolatedDrawing = isolated;
        Art.Refresh();
        Bindings.Refresh();
        CardData.Refresh();
    }

    private void OnFontsChanged(object? sender, EventArgs e)
    {
        RefreshDrawing();
        Text.FontsChanged();
    }

    private void OnPicturesChanged(object? sender, EventArgs e)
    {
        RefreshDrawing();
        Symbols.PicturesChanged();
        Nodes.PicturesChanged();
    }

    /// <summary>The preview card's text being edited in place on the canvas, or null.</summary>
    [ObservableProperty]
    private CardTextEditor? _textEditor;

    // --- Isolation mode ---

    private LayerId? _isolatedShown;

    /// <summary>What isolation mode works inside, drawn alone at full strength over the faded card; null when not isolated.</summary>
    [ObservableProperty]
    private DisplayList? _isolatedDrawing;

    /// <summary>Where isolation mode is, for the bar across the canvas: the template, then each group down to what is isolated.</summary>
    public ObservableCollection<IsolationCrumb> IsolationCrumbs { get; } = [];

    /// <summary>Whether the canvas is in isolation mode.</summary>
    public bool IsIsolated => IsolationCrumbs.Count > 0;

    private void ShowIsolation()
    {
        _isolatedShown = Session?.Isolated;
        IsolationCrumbs.Clear();
        if (IsEditingSymbol && Session is { } inSymbol)
        {
            // A symbol opens in isolation mode: the template it came from, then the symbol, then any group inside it.
            IsolationCrumbs.Add(new IsolationCrumb(SelectedTemplate?.Name ?? string.Empty, null, IsLast: false) { IsTemplate = true });
            IsolationCrumbs.Add(new IsolationCrumb(Wording.Format(Strings.Isolation_Symbol, inSymbol.Template.Name), null, IsLast: inSymbol.Isolated is null) { IsSymbol = true });
        }
        else if (Session is { Isolated: not null })
        {
            IsolationCrumbs.Add(new IsolationCrumb(TemplateLabel ?? string.Empty, null, IsLast: false) { IsTemplate = true });
        }

        if (Session is { Isolated: not null } session)
        {
            var path = session.IsolationPath;
            for (var i = 0; i < path.Count; i++)
            {
                IsolationCrumbs.Add(new IsolationCrumb(path[i].Name, path[i].Id, IsLast: i == path.Count - 1));
            }
        }

        OnPropertyChanged(nameof(IsIsolated));
        RefreshDrawing();
    }

    /// <summary>
    /// A double-click on the canvas with the selection tool (card points), as in Illustrator: on a group or a shape it
    /// works inside it (isolation mode); on a text frame it types in it; on nothing, it leaves isolation. True when
    /// typing started.
    /// </summary>
    public bool DoubleClickAt(PointD point)
    {
        if (Session is not { } session)
        {
            return false;
        }

        session.Cancel();
        if (LayerGeometry.HitTest(session.Template, point, session.Isolated) is not { } hit)
        {
            // Outside everything: out of isolation, and out of a symbol to its template, as Illustrator's.
            if (session.Isolated is null)
            {
                LeaveSymbol();
            }
            else
            {
                session.LeaveIsolation();
            }

            return false;
        }

        if (session.Template.FindLayer(hit) is TextLayer)
        {
            return EditTextAt(point);
        }

        if (hit != session.Isolated)
        {
            session.Isolate(hit);
        }

        return false;
    }

    /// <summary>Esc: cancels a drag or ends the pen's path, or else steps out of isolation by one level.</summary>
    public void Escape()
    {
        if (Session is not { } session)
        {
            return;
        }

        if (session.IsDragging || session.PenAnchors is not null)
        {
            CancelDrag();
        }
        else if (session.Isolated is null)
        {
            LeaveSymbol();
        }
        else
        {
            session.StepOut();
        }
    }

    /// <summary>A click on the isolation bar: works inside that crumb's group, or leaves isolation for the template's.</summary>
    [RelayCommand]
    private void IsolateAt(IsolationCrumb crumb)
    {
        if (crumb.Layer is { } layer)
        {
            Session?.Isolate(layer);
        }
        else if (crumb.IsTemplate && IsEditingSymbol)
        {
            LeaveSymbol();
        }
        else
        {
            Session?.LeaveIsolation();
        }
    }

    /// <summary>
    /// Starts editing the preview card's text under <paramref name="point"/> (card points), after a double-click. False
    /// when there is nothing there to type in (the reason is shown) or no card to edit.
    /// </summary>
    public bool EditTextAt(PointD point)
    {
        TextEditor?.Finish();
        if (Session is not { } session || SessionTemplate(session) is not { } template
            || PreviewCard is not { } preview || !Current.Cards.TryGetValue(preview.Id, out var card))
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
        RefreshDrawing();
        return true;
    }

    private void OnTextEdited(object? sender, EventArgs e) => RefreshDrawing();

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
            RefreshDrawing();
        }
    }

    public void Dispose()
    {
        _project.Typesetter.Changed -= OnFontsChanged;
        _project.Pictures.Changed -= OnPicturesChanged;
        _project.ArtPictures.Changed -= OnPicturesChanged;
        _project.ArtFilesChanged -= OnPicturesChanged;
        _project.ShownAsChanged -= OnPicturesChanged;
    }

    private void SyncSelection()
    {
        // A layer selected on the canvas inside a closed group or folder has no row: open what holds it, so its row
        // shows selected (the lead's note, 2026-12-22). Opening rebuilds the rows, which comes back here.
        if (OpenAroundSelection())
        {
            RefreshTemplate();
            return;
        }

        _syncing = true;
        try
        {
            // Only when it changed: this runs on every change, every pointer move of a drag included, and showing a
            // selection in the panel costs time with every row (the lead's report of slow drags, 2026-12-22).
            var selected = (Session?.Selection ?? []).ToHashSet();
            var rows = Layers.Where(r => selected.Contains(r.Id)).ToList();
            if (rows.SequenceEqual(SelectedLayers))
            {
                return;
            }

            SelectedLayers.Clear();
            foreach (var row in rows)
            {
                SelectedLayers.Add(row);
            }
        }
        finally
        {
            _syncing = false;
        }

        LayerSelectionChanged?.Invoke(this, EventArgs.Empty);

        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasSingleSelection));
        EditLookCommand.NotifyCanExecuteChanged();
    }

    /// <summary>The layers panel's selection changed: select the same layers on the canvas.</summary>
    /// <summary>
    /// Shows <paramref name="front"/>'s template, or its back, on the canvas with <paramref name="layer"/> selected:
    /// where preflight's Show goes.
    /// </summary>
    public void Show(TemplateId front, bool back, LayerId? layer)
    {
        if (Templates.FirstOrDefault(t => t.Id == front) is { } item)
        {
            SelectedTemplate = item;
        }

        Side = back && HasBack ? 1 : 0;
        if (layer is { } l)
        {
            SelectLayers([l]);
        }
    }

    public void SelectLayers(IEnumerable<LayerId> layers)
    {
        if (!_syncing)
        {
            Session?.Select(layers);
        }
    }

    private void RefreshProperties()
    {
        if (Session is not { } session || session.Selection.Count != 1 || session.Template.FindLayer(session.Selection[0]) is not { } layer)
        {
            LayerName = X = Y = Width = Height = Rotation = Opacity = "";
            IsPicture = false;
            return;
        }

        var box = LayerGeometry.LocalBounds(layer);
        var point = ReferencePointOf(layer);
        _shown = new Shown(
            layer.Name,
            Mm(point.X),
            Mm(point.Y),
            Mm(box.Width * Math.Abs(layer.Transform.ScaleX)),
            Mm(box.Height * Math.Abs(layer.Transform.ScaleY)),
            layer.Transform.Rotation.ToString("0.##", Wording.Culture),
            (layer.Opacity * 100).ToString("0.#", Wording.Culture));
        (LayerName, X, Y, Width, Height, Rotation, Opacity) = _shown;
        _refreshingLists = true;
        Blend = (int)layer.Blend;
        IsPicture = layer is ImageLayer or ArtFrameLayer;
        Scaling = (int)(layer switch { ImageLayer i => i.Scaling, ArtFrameLayer a => a.Scaling, _ => PictureScaling.Smooth });
        _refreshingLists = false;
    }

    /// <summary>A length as the panel shows it: millimetres to a hundredth, which is finer than print can hold.</summary>
    private static string Mm(double points)
    {
        var mm = Math.Round(Length.From(points, LengthUnit.Point).In(LengthUnit.Millimetre), 2, MidpointRounding.AwayFromZero);
        return LengthText.Format(Length.From((double)mm, LengthUnit.Millimetre), LengthUnit.Millimetre, Wording.Culture);
    }

    /// <summary>
    /// What the panel last showed. A box still showing it keeps the exact value, so renaming a layer doesn't
    /// also move it by the rounding.
    /// </summary>
    private sealed record Shown(string Name, string X, string Y, string Width, string Height, string Rotation, string Opacity);

    private Shown? _shown;

    // --- Templates ---

    [RelayCommand]
    private async Task NewTemplateAsync()
    {
        if (_project.SelectedSet is not { } set)
        {
            return;
        }

        var cards = Current.FindSet(set.Id)!;
        var card = PreviewCard is { } shown && Current.Cards.TryGetValue(shown.Id, out var c) && c.Set == set.Id ? c : Current.CardsIn(set.Id).FirstOrDefault();
        await using var asked = new NewTemplateViewModel(_project, _dialogs, cards, card, Templates.Select(t => (t.Id, t.Name)), CheckName(null));
        if (!await _dialogs.NewTemplateAsync(asked) || asked.Start is not { } start)
        {
            return;
        }

        if (start.Layout is { } saved)
        {
            OpenLayout(saved.Layout, start.Matches, asked.Name, set.Id);
        }
        else
        {
            Open(() => start.Id is { } of ? Commands.DuplicateTemplate(of, asked.Name, set.Id) : Commands.NewTemplate(set.Id, asked.Name));
        }
    }

    private void OpenLayout(StartingLayout layout, IReadOnlyList<FieldMatch> matches, string name, SetId set)
    {
        try
        {
            Open(() =>
            {
                var added = _project.Session.AddLayout(set, layout, matches, name);
                if (added.FontsAdded)
                {
                    _project.Typesetter.Reload();
                }

                return added.Template;
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _project.ShowError(Wording.Format(Strings.Layouts_CantAdd, e.Message));
        }
    }

    /// <summary>Keeps the selected template as one of the person's own starting layouts, for every project.</summary>
    [RelayCommand]
    private async Task SaveLayoutAsync()
    {
        if (SelectedTemplate is not { } t || Current.FindTemplate(t.Id) is not { } front)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(Strings.Layouts_SaveTitle, Strings.Layouts_Name, t.Name,
            text => string.IsNullOrWhiteSpace(text) ? Strings.Layouts_NeedsName : null);
        if (name is null)
        {
            return;
        }

        // The fonts the project carries go along; one that is only installed on this computer can't.
        var sides = Current.BackOf(front) is { } back ? new[] { front, back } : [front];
        var fonts = sides.SelectMany(LayoutUses.FontFamilies).Distinct(StringComparer.OrdinalIgnoreCase).Select(f => (Family: f, Files: _project.Typesetter.Fonts.FilesOf(f))).ToList();
        StartingLayout? layout = null;
        try
        {
            if (!_project.Try(() => layout = _project.Session.MakeLayout(front.Id, name, fonts.SelectMany(f => f.Files).Distinct(StringComparer.Ordinal))))
            {
                return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _project.ShowError(Wording.Format(Strings.Layouts_CantWrite, e.Message));
            return;
        }

        if (await NewTemplateViewModel.SaveAsync(_project, _dialogs, layout!, Strings.Layouts_SaveTitle, _project.ShowError) is null)
        {
            return;
        }

        var left = fonts.Where(f => f.Files.Count == 0).Select(f => f.Family).ToList();
        _project.ShowError(left.Count == 0
            ? Wording.Format(Strings.Layouts_Saved, layout!.Name)
            : Wording.Format(Strings.Layouts_SavedWithoutFonts, layout!.Name, Wording.List(left)));
    }

    /// <summary>Copies the selected template, with everything on it, and opens the copy.</summary>
    [RelayCommand]
    private void DuplicateTemplate()
    {
        if (SelectedTemplate is { } t)
        {
            Open(() => Commands.DuplicateTemplate(t.Id, t.Name));
        }
    }

    // Makes a template and opens it, keeping the card that shows: there is something to compare with.
    private void Open(Func<TemplateId> make)
    {
        TemplateId? id = null;
        if (_project.Try(() => id = make()) && id is { } created)
        {
            SelectedTemplate = Templates.FirstOrDefault(t => t.Id == created);
        }
    }

    /// <summary>Whether the side on the canvas is wider than it is tall.</summary>
    public bool IsSideways => ShownTemplateId is { } id && Current.FindTemplate(id) is { } t && t.Size.Width > t.Size.Height;

    /// <summary>The size of the card on the canvas, e.g. "63 mm × 88 mm".</summary>
    public string? CardSize => ShownTemplateId is { } id && Current.FindTemplate(id) is { } t ? ProjectViewModel.SizeText(t.Size) : null;

    /// <summary>The Card size window, for the set or only the open template's cards.</summary>
    [RelayCommand]
    private async Task ChangeCardSizeAsync()
    {
        if (CurrentSet is not { } set || SelectedTemplate is not { } template || IsEditingSymbol)
        {
            return;
        }

        var card = PreviewCard is { } shown ? Current.Cards.GetValueOrDefault(shown.Id) : null;
        if (await _project.ChangeCardSizeAsync(set, template.Id, card) is { } copies && copies.TryGetValue(template.Id, out var copy))
        {
            // This set's cards are drawn with the copy now.
            SelectedTemplate = Templates.FirstOrDefault(t => t.Id == copy);
        }
    }

    /// <summary>Turns the side on the canvas on its side, or upright again. Its layers stay where they are.</summary>
    [RelayCommand]
    private void TurnTemplate()
    {
        if (ShownTemplateId is { } id && !IsEditingSymbol)
        {
            _project.Try(() => Commands.Turn(id));
        }
    }

    [RelayCommand]
    private async Task RenameTemplateAsync()
    {
        if (ShownTemplateItem is not { } t)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(Strings.Design_RenameTemplateTitle, Strings.Design_TemplateName, t.Name, CheckName(t.Id));
        if (name is not null)
        {
            _project.Try(() => Commands.RenameTemplate(t.Id, name));
        }
    }

    [RelayCommand]
    private async Task DeleteTemplateAsync()
    {
        if (ShownTemplateItem is not { } t)
        {
            return;
        }

        var answer = await _dialogs.ChooseAsync(Strings.Design_DeleteTemplateTitle, DeleteMessage(t),
            [new DialogOption(Strings.Design_DeleteTemplateConfirm, IsDestructive: true), new DialogOption(Strings.Button_Cancel, IsDefault: true)]);
        if (answer == 0)
        {
            _project.Try(() => Commands.DeleteTemplate(t.Id));
        }
    }

    // What deleting a template does to the cards drawn with it.
    private string DeleteMessage(TemplateItem template)
    {
        var (moved, none) = (0, 0);
        foreach (var set in Current.Sets.Where(s => s.Templates.Contains(template.Id)))
        {
            var after = set with
            {
                Template = set.Template == template.Id ? null : set.Template,
                TemplateRules = [.. set.TemplateRules.Where(r => r.Template != template.Id)],
            };
            foreach (var card in Current.CardsIn(set.Id).Where(c => set.TemplateFor(c) == template.Id))
            {
                _ = after.TemplateFor(card) is null ? none++ : moved++;
            }
        }

        var parts = new List<string> { Wording.Format(Strings.Design_DeleteTemplateMessage, template.Name) };
        if (moved > 0)
        {
            parts.Add(Wording.Format(Strings.Design_DeleteTemplateMoved, Wording.Cards(moved)));
        }

        if (none > 0)
        {
            parts.Add(Wording.Format(Strings.Design_DeleteTemplateNone, Wording.Cards(none)));
        }

        return string.Join(" ", [.. parts, Strings.Design_CanUndo]);
    }

    // The template on the canvas, front or back: what Rename and Delete act on.
    private TemplateItem? ShownTemplateItem =>
        IsShowingBack && BackOfSelected is { } back && Current.FindTemplate(back) is { } b ? new TemplateItem(b.Id, b.Name, false, "", false) : SelectedTemplate;

    /// <summary>Used for…: which template each kind of card in the set is drawn with.</summary>
    [RelayCommand]
    private async Task ChooseTemplatesAsync()
    {
        if (CurrentSet is not { } set)
        {
            return;
        }

        var use = new TemplateUseViewModel(Current, set);
        if (await _dialogs.ChooseTemplatesAsync(use) && Current.FindSet(set.Id) is { } now && (use.Copies.Count > 0 || use.Result.Apply(now) != now))
        {
            _project.Try(() => Commands.ChooseTemplates(set.Id, use.Result, use.Copies));
        }
    }

    private Func<string, string?> CheckName(TemplateId? renaming) => name =>
        string.IsNullOrWhiteSpace(name) ? Strings.Name_Empty
        : Current.Templates.Values.Any(t => t.Id != renaming && string.Equals(t.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) ? Strings.Name_Taken
        : null;

    // --- Tools and actions on the selection ---

    [RelayCommand]
    private void UseTool(DesignTool tool)
    {
        if (Session is { } session && (CanUseCardTools || tool is not (DesignTool.Text or DesignTool.ArtFrame)))
        {
            if (session.Tool != tool)
            {
                _project.FadeMessage();
            }

            session.Tool = tool;
            ToolChanged();
        }
    }

    [RelayCommand]
    private void Align(AlignTo edge) => Do(s => s.Align(edge));

    [RelayCommand]
    private void DistributeAcross() => Do(s => s.Distribute(horizontally: true));

    [RelayCommand]
    private void DistributeDown() => Do(s => s.Distribute(horizontally: false));

    [RelayCommand]
    private void BringForward() => Do(s => s.Arrange(1));

    [RelayCommand]
    private void SendBackward() => Do(s => s.Arrange(-1));

    [RelayCommand]
    private void BringToFront() => Do(s => s.Arrange(int.MaxValue / 2));

    [RelayCommand]
    private void SendToBack() => Do(s => s.Arrange(-(int.MaxValue / 2)));

    [RelayCommand]
    private void Group() => Refusable(s => s.Group(), Strings.Design_CannotGroup);

    [RelayCommand]
    private void Ungroup() => Refusable(s => s.Ungroup(), Strings.Design_CannotUngroup);

    /// <summary>Runs an action the edits may refuse because of how the layers sit; says why when they do.</summary>
    private void Refusable(Action<DesignSession> action, string refusal)
    {
        try
        {
            Do(action);
        }
        catch (InvalidOperationException)
        {
            _project.ShowError(refusal);
        }
    }

    [RelayCommand]
    private void DeleteSelection() => Do(s => s.DeleteSelection());

    [RelayCommand]
    private void SelectAll() => Do(s => s.SelectAll());

    public void Nudge(double dx, double dy) => Do(s => s.Nudge(dx, dy));

    /// <summary>Esc: abandons a drag, or ends the path the pen is drawing.</summary>
    public void CancelDrag()
    {
        Session?.Cancel();
        Session?.FinishPen();
    }

    /// <summary>Enter: ends the path the pen is drawing.</summary>
    public void FinishPen() => Session?.FinishPen();

    // --- Placing graphics ---

    /// <summary>
    /// Ctrl+Shift+P: asks for pictures and SVG drawings and places each on the card. Pictures are copied into the
    /// project and placed at their own size; drawings become editable layers.
    /// </summary>
    [RelayCommand]
    private async Task PlaceAsync()
    {
        if (Session is null)
        {
            return;
        }

        foreach (var file in await _dialogs.PickGraphicFilesAsync(Strings.Design_PlaceTitle))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (string.Equals(Path.GetExtension(file), ".svg", StringComparison.OrdinalIgnoreCase))
            {
                await PlaceDrawingAsync(file, name);
            }
            else if (ProjectAssets.IsAssetFile(file))
            {
                await PlacePictureAsync(file, name);
            }
            else
            {
                _project.ShowError(Wording.Format(Strings.Design_NotAGraphic, Path.GetFileName(file)));
            }
        }
    }

    private async Task PlacePictureAsync(string file, string name)
    {
        if (await AddPictureAsync(file) is { } added)
        {
            Do(s => s.PlacePicture(added.Asset, name, added.Info.Width, added.Info.Height));
        }
    }

    /// <summary>Copies a picture into the project; null, having said why, when it can't be read.</summary>
    internal async Task<(string Asset, PictureInfo Info)?> AddPictureAsync(string file)
    {
        var assets = _project.Session.Assets;
        try
        {
            // Read first, so a damaged file is never copied in.
            return await Task.Run(() =>
            {
                var info = PictureFiles.Inspect(file);
                return (assets.Add(file)!, info);
            });
        }
        catch (Exception e) when (e is UnreadablePictureException or IOException or UnauthorizedAccessException)
        {
            _project.ShowError(Wording.Format(Strings.Design_CannotReadGraphic, Path.GetFileName(file)));
            return null;
        }
    }

    private async Task PlaceDrawingAsync(string file, string name)
    {
        SvgImportResult drawing;
        try
        {
            drawing = await Task.Run(() =>
            {
                using var stream = File.OpenRead(file);
                return SvgImport.Read(stream, name, Names);
            });
        }
        catch (Exception e) when (e is SvgImportException or IOException or UnauthorizedAccessException)
        {
            _project.ShowError(Wording.Format(Strings.Design_CannotReadGraphic, Path.GetFileName(file)));
            return;
        }

        if (drawing.Group.Layers.Count == 0)
        {
            _project.ShowError(Wording.Format(Strings.Design_EmptyDrawing, Path.GetFileName(file)));
            return;
        }

        Do(s => s.PlaceDrawing(drawing.Group, drawing.Width, drawing.Height));
        if (drawing.LeftOut.Count > 0)
        {
            var parts = drawing.LeftOut.Keys.Order().Select(LeftOutText);
            _project.ShowError(Wording.Format(Strings.Design_LeftOut, Path.GetFileName(file), string.Join(Strings.List_Separator, parts)));
        }
    }

    internal static string LeftOutText(SvgLeftOut part) => part switch
    {
        SvgLeftOut.Text => Strings.Design_LeftOut_Text,
        SvgLeftOut.Picture => Strings.Design_LeftOut_Picture,
        SvgLeftOut.Mask => Strings.Design_LeftOut_Mask,
        SvgLeftOut.Effect => Strings.Design_LeftOut_Effect,
        SvgLeftOut.Pattern => Strings.Design_LeftOut_Pattern,
        _ => part.ToString(),
    };

    [RelayCommand]
    private void MakeClippingMask() => Refusable(s => s.MakeClippingMask(), Strings.Design_CannotClip);

    [RelayCommand]
    private void ReleaseClippingMask() => Do(s => s.ReleaseClippingMask());

    private void Do(Action<DesignSession> action)
    {
        if (Session is { } session)
        {
            _project.Try(() => action(session));
        }
    }

    public void SetVisible(LayerId layer, bool visible) => WithTemplate(id => Commands.SetVisible(id, layer, visible));

    public void SetLocked(LayerId layer, bool locked) => WithTemplate(id => Commands.SetLocked(id, layer, locked));

    // --- The layers panel ---

    private bool OpenAroundSelection()
    {
        if (Session is not { } session || SessionTemplate(session) is not { } template)
        {
            return false;
        }

        var opened = false;
        foreach (var id in session.Selection)
        {
            for (var parent = template.ParentOf(id); parent is not null; parent = template.ParentOf(parent.Id))
            {
                opened |= _collapsed.Remove(parent.Id);
            }
        }

        return opened;
    }

    /// <summary>Opens or closes a group or folder in the layers panel. Only the panel changes, so this isn't undoable.</summary>
    public void SetExpanded(LayerId layer, bool expanded)
    {
        if (expanded ? _collapsed.Remove(layer) : _collapsed.Add(layer))
        {
            RefreshTemplate();
        }
    }

    public void RenameLayer(LayerId layer, string name) => WithTemplate(id => Commands.RenameLayer(id, layer, name));

    /// <summary>
    /// Moves the given layers to where they were dropped in the layers panel. A drop that can't be done (a group into
    /// itself, beneath a clipping mask) changes nothing and says why.
    /// </summary>
    public void MoveLayers(IReadOnlyCollection<LayerId> layers, LayerId target, DropPlace place)
    {
        if (place == DropPlace.Into)
        {
            SetExpanded(target, expanded: true);
        }

        Refusable(s => Commands.MoveInPanel(s.TemplateId, layers, target, place), Strings.Layer_CannotMove);
    }

    /// <summary>
    /// Type → Create Outlines (Ctrl+Shift+O): the selected text frames of fixed words become groups of paths, one per
    /// colour, as Illustrator's. A frame whose words or colour come from card data can't be, nor one whose font is
    /// missing, whose words don't all fit, or that shows symbols; the first such reason is shown and nothing changes.
    /// </summary>
    [RelayCommand]
    private void CreateOutlines()
    {
        if (Session is not { } session || SessionTemplate(session) is not { } template)
        {
            return;
        }

        var frames = session.SelectedText;
        if (frames.Count == 0)
        {
            return;
        }

        var card = PreviewCard is { } p && Current.Cards.TryGetValue(p.Id, out var c) ? c : Card.Create(default);
        var outlines = new Dictionary<LayerId, IReadOnlyList<InkedOutline>>();
        foreach (var frame in frames)
        {
            if (DesignSession.CannotOutline(template, frame.Id) is { } refusal)
            {
                _project.ShowError(Wording.Format(refusal == OutlineRefusal.ColourFromData ? Strings.Outline_ColourFromData : Strings.Outline_ShowsData, frame.Name));
                return;
            }

            // Laid out on its own, shown whatever its show condition, as the canvas sets it.
            var alone = TemplateEdits.ShowingOnly(template.UpdateLayer(frame.Id, l => l with { Visible = true }), frame.Id) with
            {
                ShowConditions = [.. template.ShowConditions.Where(s => s.Layer != frame.Id)],
            };
            var placed = CardEvaluator.Evaluate(Current, alone, card, v => Wording.Of(v)).Texts().FirstOrDefault(t => t.Text.Layer == frame.Id);
            if (placed is null)
            {
                continue;
            }

            var set = _project.Typesetter.Engine.Layout(placed.Text);
            var problem = set.FontMissing ? Strings.Outline_FontMissing
                : set.Overset ? Strings.Outline_Overset
                : set.Symbols.Count > 0 || set.HasUnknownSymbols ? Strings.Outline_Symbols
                : null;
            if (problem is not null)
            {
                _project.ShowError(Wording.Format(problem, frame.Name));
                return;
            }

            outlines[frame.Id] = [.. set.Pieces];
        }

        _project.Try(() => session.CreateOutlines(outlines));
    }

    /// <summary>Object → Convert to Path: the selected rectangles and ellipses become paths that look the same.</summary>
    [RelayCommand]
    private void ConvertToPath() => Do(s => s.ConvertToPath());

    // --- Points picked with direct selection ---

    /// <summary>Whether points of a path or shape are picked, so Properties has their controls.</summary>
    [ObservableProperty]
    private bool _hasPoints;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CutAtPointsCommand))]
    private bool _canCutPoints;

    /// <summary>How far across the card the picked points are; empty when they differ. Typing puts them all there.</summary>
    [ObservableProperty]
    private string _pointX = "";

    /// <summary>How far down the card the picked points are; empty when they differ.</summary>
    [ObservableProperty]
    private string _pointY = "";

    private (string X, string Y) _pointShown = ("", "");

    [RelayCommand]
    private void MakeCorners() => Do(s => s.MakeCorners());

    [RelayCommand]
    private void MakeSmooth() => Do(s => s.MakeSmooth());

    [RelayCommand]
    private void RemovePoints() => Do(s => s.RemovePoints());

    [RelayCommand(CanExecute = nameof(CanCutPoints))]
    private void CutAtPoints() => Do(s => s.CutAtPoints());

    private void RefreshPoints()
    {
        var places = Session is { } session && session.Tool.EditsPoints() && SessionTemplate(session) is not null ? session.PickedPlaces : [];
        HasPoints = places.Count > 0;
        CanCutPoints = HasPoints && Session!.CanCutPoints;
        _pointShown = (Shared(places.Select(p => Mm(p.X))), Shared(places.Select(p => Mm(p.Y))));
        (PointX, PointY) = _pointShown;

        static string Shared(IEnumerable<string> texts) => texts.Distinct().ToList() is [var only] ? only : "";
    }

    /// <summary>Applies the point boxes: a changed one puts every picked point there; text that isn't a length is put back.</summary>
    public void CommitPoints()
    {
        double? x = PointX != _pointShown.X && TryMm(PointX, out var across) ? across : null;
        double? y = PointY != _pointShown.Y && TryMm(PointY, out var down) ? down : null;
        if (x is not null || y is not null)
        {
            Do(s => s.PlacePoints(x, y));
        }

        RefreshPoints();
    }

    // --- Symmetrical paths (ADR 0055) ---

    /// <summary>Whether the selection has shapes that can be symmetrical.</summary>
    public bool CanBeSymmetrical => Session is { } s && s.CanBeSymmetrical;

    public bool IsLeftRight => Session?.Symmetry?.HasFlag(MirrorAxes.LeftRight) == true;

    public bool IsTopBottom => Session?.Symmetry?.HasFlag(MirrorAxes.TopBottom) == true;

    public bool IsSymmetrical => IsLeftRight || IsTopBottom;

    public bool PenIsLeftRight => Session?.PenSymmetry.HasFlag(MirrorAxes.LeftRight) == true;

    public bool PenIsTopBottom => Session?.PenSymmetry.HasFlag(MirrorAxes.TopBottom) == true;

    /// <summary>Whether the pen itself is the tool, not one of those under it: its own symmetry shows.</summary>
    public bool IsDrawingTool => Session?.Tool == DesignTool.Pen;

    /// <summary>Whether the toolbar's symmetry button is lit: for the pen when it is the tool, else for the selection.</summary>
    public bool IsSymmetryOn => IsDrawingTool ? PenIsLeftRight || PenIsTopBottom : IsSymmetrical;

    public bool HasAxisX => _axisShown.X.Length > 0;

    public bool HasAxisY => _axisShown.Y.Length > 0;

    public bool HasAxis => HasAxisX || HasAxisY;

    /// <summary>Where the axes of the selected symmetrical path are on the card, in millimetres.</summary>
    [ObservableProperty]
    private string _axisX = "";

    [ObservableProperty]
    private string _axisY = "";

    private (string X, string Y) _axisShown = ("", "");

    [RelayCommand]
    private void SwitchSymmetry(MirrorAxes axis) => Do(s => s.SetSymmetry((s.Symmetry ?? MirrorAxes.None) ^ axis));

    [RelayCommand]
    private void SwitchPenSymmetry(MirrorAxes axis) => Do(s => s.PenSymmetry ^= axis);

    [RelayCommand]
    private void ToggleSymmetry() => Do(s => s.ToggleSymmetry());

    [RelayCommand]
    private void SymmetryOnCard() => Do(s => s.CentreSymmetryOnCard());

    public bool CanCentreOnShape => Session?.CanCentreSymmetryOnShape == true;

    [RelayCommand]
    private void SymmetryOnShape() => Do(s => s.CentreSymmetryOnShape());

    /// <summary>Applies the axis boxes, as <see cref="CommitPoints"/> does the point's.</summary>
    public void CommitAxes()
    {
        var shown = _axisShown;
        if (HasAxisX && AxisX != shown.X && TryMm(AxisX, out var across))
        {
            Do(s => s.PlaceSymmetry(MirrorAxes.LeftRight, across));
        }

        if (HasAxisY && AxisY != shown.Y && TryMm(AxisY, out var down))
        {
            Do(s => s.PlaceSymmetry(MirrorAxes.TopBottom, down));
        }

        RefreshSymmetry();
    }

    private void RefreshSymmetry()
    {
        var (x, y) = Session is { } session && SessionTemplate(session) is not null ? session.SymmetryPlace : default;
        _axisShown = (x is { } across ? Mm(across) : "", y is { } down ? Mm(down) : "");
        (AxisX, AxisY) = _axisShown;
        foreach (var name in SymmetryProperties)
        {
            OnPropertyChanged(name);
        }
    }

    private static readonly string[] SymmetryProperties =
    [
        nameof(CanBeSymmetrical), nameof(IsLeftRight), nameof(IsTopBottom), nameof(IsSymmetrical), nameof(IsSymmetryOn),
        nameof(PenIsLeftRight), nameof(PenIsTopBottom), nameof(IsDrawingTool), nameof(HasAxisX), nameof(HasAxisY), nameof(HasAxis), nameof(CanCentreOnShape),
    ];

    // --- Undo while the pen draws ---

    /// <summary>Whether the pen is drawing a path, so undo and redo are its own, point by point.</summary>
    public bool IsDrawingPath => Session?.PenAnchors is not null;

    public bool CanRedoPen => Session?.CanRedoPen == true;

    /// <summary>Raised when the pen starts or ends a path, or has a point to put back or not, for the Edit menu.</summary>
    public event EventHandler? DrawingPathChanged;

    private (bool, bool) _drawingPath;

    private void TellDrawingPath()
    {
        if (_drawingPath != (IsDrawingPath, CanRedoPen))
        {
            _drawingPath = (IsDrawingPath, CanRedoPen);
            DrawingPathChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Ctrl+J: closes the selected open path, or joins the nearest ends of two (Illustrator's Join).</summary>
    [RelayCommand]
    private void Join() => Do(s => s.Join());

    /// <summary>Ctrl+D: copies the selected layers, each just above its original, and selects the copies.</summary>
    [RelayCommand]
    private void Duplicate() => Do(s =>
    {
        if (s.Selection.Count > 0)
        {
            s.Select(Commands.Duplicate(s.TemplateId, s.Selection, name => Wording.Format(Strings.Layer_CopyName, name)));
        }
    });

    /// <summary>Shift+H, Shift+V: flips the selected layers where they are.</summary>
    [RelayCommand]
    private void Flip(ReflectAcross across) => Refusable(s => s.Flip(across), Strings.Design_CannotReflect);

    /// <summary>Alt+Shift+H, Alt+Shift+V: reflects a copy of the selected layers to the other side of the card, and selects it.</summary>
    [RelayCommand]
    private void ReflectCopy(ReflectAcross across) => Refusable(s =>
    {
        if (s.Selection.Count > 0)
        {
            s.Select(Commands.ReflectCopy(s.TemplateId, s.Selection, across, name => Wording.Format(Strings.Layer_CopyName, name)));
        }
    }, Strings.Design_CannotReflect);

    // What Copy or Cut took, for this project: Paste puts it in whichever template is open.
    private CopiedLayers? _copied;

    /// <summary>Whether there is something to paste.</summary>
    public bool CanPaste => _copied is not null;

    /// <summary>Ctrl+C: copies the selected layers, with their looks, fields, conditions and rules.</summary>
    [RelayCommand]
    private void CopyLayers() => Refusable(s => Copy(s), Strings.Design_CannotCopy);

    /// <summary>Ctrl+X: copies the selected layers and takes them away.</summary>
    [RelayCommand]
    private void CutLayers() => Refusable(s =>
    {
        if (Copy(s))
        {
            Commands.Cut(s.TemplateId, s.Selection);
        }
    }, Strings.Design_CannotCopy);

    private bool Copy(DesignSession session)
    {
        if (session.Selection.Count == 0)
        {
            return false;
        }

        _copied = LayerClipboard.Copy(session.Template, session.Selection);
        OnPropertyChanged(nameof(CanPaste));
        return true;
    }

    /// <summary>Ctrl+V: puts copied layers where they were on the card, on top, in the template that is open.</summary>
    [RelayCommand]
    private void PasteLayers()
    {
        if (_copied is not { } copied)
        {
            return;
        }

        if (IsEditingSymbol && copied.HasCardContent)
        {
            _project.ShowError(Strings.Design_CannotPasteInSymbol);
            return;
        }

        Do(s => s.Select(Commands.Paste(s.TemplateId, IsEditingSymbol ? copied.Plain() : copied, s.Isolated, name => Wording.Format(Strings.Layer_CopyName, name))));
    }

    /// <summary>Puts the selected layers into a new folder, or adds an empty folder when nothing is selected.</summary>
    [RelayCommand]
    private void NewFolder() => Refusable(
        s => s.Select([Commands.NewFolder(s.TemplateId, s.Selection, FolderName())]),
        Strings.Design_CannotGroup);

    /// <summary>Starts renaming the selected layer in its row.</summary>
    [RelayCommand]
    private void Rename()
    {
        if (Session?.Selection is [var only] && Layers.FirstOrDefault(r => r.Id == only) is { } row)
        {
            row.BeginRename();
        }
    }

    /// <summary>The layer menu's Show only when…: for the one selected layer.</summary>
    [RelayCommand]
    private Task ShowOnlyWhenAsync() => Session?.Selection is [var only] ? ShowOnlyWhenAsync(only) : Task.CompletedTask;

    /// <summary>The mark on a layer's row: opens Show only when for that layer.</summary>
    public void ShowOnlyWhenFor(LayerId layer) => _ = ShowOnlyWhenAsync(layer);

    /// <summary>Asks which cards a layer shows on, and on OK makes that its show condition, as one undo step.</summary>
    public async Task ShowOnlyWhenAsync(LayerId layer)
    {
        if (Session is not { } session || session.Template.FindLayer(layer) is not { } found)
        {
            return;
        }

        var before = session.Template.ShowConditionOf(layer);
        var dialog = new ShowWhenViewModel(Current, found, before, TemplateCards);
        if (await _dialogs.ShowWhenAsync(dialog) && Session is { } now && now.TemplateId == session.TemplateId
            && now.Template.FindLayer(layer) is not null && dialog.Result != before)
        {
            WithTemplate(id => Commands.ShowWhen(id, layer, dialog.Result));
        }
    }

    /// <summary>"Folder", or "Folder 2" and so on when that name is taken.</summary>
    private string FolderName()
    {
        var names = Session?.Template.AllLayers().Select(l => l.Name).ToHashSet(StringComparer.OrdinalIgnoreCase) ?? [];
        var name = Strings.Layer_Folder;
        for (var n = 2; names.Contains(name); n++)
        {
            name = Wording.Format(Strings.Layer_FolderNumbered, n);
        }

        return name;
    }

    private void WithTemplate(Action<TemplateId> action)
    {
        if (Session is { } session)
        {
            _project.Try(() => action(session.TemplateId));
        }
    }

    // --- Typing into the properties panel ---

    /// <summary>Applies the property fields' text to the selected layer. Text that isn't a number is put back.</summary>
    public void CommitProperties()
    {
        if (Session is not { } session || session.Selection.Count != 1 || session.Template.FindLayer(session.Selection[0]) is not { } layer)
        {
            return;
        }

        var id = layer.Id;
        var shown = _shown;
        var box = LayerGeometry.LocalBounds(layer);
        var transform = layer.Transform;
        var oldW = box.Width * Math.Abs(transform.ScaleX);
        var oldH = box.Height * Math.Abs(transform.ScaleY);

        // A box whose text is unchanged keeps the exact value; a changed one must read as a number.
        var point = ReferencePointOf(layer);
        var ok = Read(X, shown?.X, point.X, TryMm, out var x)
            & Read(Y, shown?.Y, point.Y, TryMm, out var y)
            & Read(Width, shown?.Width, oldW, TryMm, out var w)
            & Read(Height, shown?.Height, oldH, TryMm, out var h)
            & Read(Rotation, shown?.Rotation, transform.Rotation, TryNumber, out var rotation)
            & Read(Opacity, shown?.Opacity, layer.Opacity * 100, TryNumber, out var opacity);
        if (!ok || w <= 0 || h <= 0)
        {
            RefreshProperties();
            return;
        }

        var name = string.IsNullOrWhiteSpace(LayerName) ? layer.Name : LayerName.Trim();
        _project.Try(() => Commands.Apply(EditLabels.EditLayer, session.TemplateId, t =>
        {
            if (w != oldW || h != oldH)
            {
                t = TemplateEdits.Resize(t, id, new RectD(box.X, box.Y, box.Width * w / oldW, box.Height * h / oldH));
            }

            // Sized and turned about the reference point, which then sits at X and Y (as in Illustrator).
            return t.UpdateLayer(id, l =>
            {
                var turned = l with { Name = name, Opacity = Math.Clamp(opacity / 100, 0, 1), Transform = l.Transform with { Rotation = rotation } };
                var at = ReferencePointOf(turned);
                return turned with
                {
                    Transform = turned.Transform with
                    {
                        X = Length.From(turned.Transform.X.Points + x - at.X, LengthUnit.Point),
                        Y = Length.From(turned.Transform.Y.Points + y - at.Y, LengthUnit.Point),
                    },
                };
            });
        }));
        RefreshProperties();
    }

    /// <summary>
    /// Where X and Y put a layer: the chosen reference point of its own box (a corner, the middle of a side, or the
    /// centre), as its parent sees it, so it turns with the layer. A shape's box starts at its origin; a group's
    /// starts where its contents do, which is what the eye goes by.
    /// </summary>
    private PointD ReferencePointOf(Layer layer)
    {
        var box = LayerGeometry.LocalBounds(layer);
        var (across, down) = (ReferenceIndex % 3 / 2.0, ReferenceIndex / 3 / 2.0);
        return Affine.Of(layer.Transform).Apply(new PointD(box.X + (across * box.Width), box.Y + (down * box.Height)));
    }

    /// <summary>
    /// The reference point: which of the nine points of a layer's box X and Y give, and that sizes and turns typed in
    /// the panel keep still. 0 is the top left, 4 the centre (the default, as in Illustrator), 8 the bottom right.
    /// It belongs to the panel, not the project.
    /// </summary>
    [ObservableProperty]
    private int _referenceIndex = 4;

    partial void OnReferenceIndexChanged(int value) => RefreshProperties();

    /// <summary>The blend modes, in the order of <see cref="LayerBlend"/>.</summary>
    public IReadOnlyList<string> Blends { get; } =
    [
        Strings.Blend_Normal, Strings.Blend_Darken, Strings.Blend_Multiply, Strings.Blend_ColourBurn, Strings.Blend_Lighten, Strings.Blend_Screen,
        Strings.Blend_ColourDodge, Strings.Blend_Overlay, Strings.Blend_SoftLight, Strings.Blend_HardLight, Strings.Blend_Difference,
        Strings.Blend_Exclusion, Strings.Blend_Hue, Strings.Blend_Saturation, Strings.Blend_Colour, Strings.Blend_Luminosity,
    ];

    /// <summary>The ways a picture is enlarged, in the order of <see cref="PictureScaling"/>.</summary>
    public IReadOnlyList<string> Scalings { get; } = [Strings.Scaling_Smooth, Strings.Scaling_Pixels];

    private bool _refreshingLists;

    /// <summary>How the selected layer mixes with what is beneath it.</summary>
    [ObservableProperty]
    private int _blend;

    /// <summary>Whether the selected layer is a picture or an art frame, whose pixels can stay hard.</summary>
    [ObservableProperty]
    private bool _isPicture;

    [ObservableProperty]
    private int _scaling;

    partial void OnBlendChanged(int value) => ChangeLayer(EditLabels.SetBlend, l => l with { Blend = (LayerBlend)value });

    partial void OnScalingChanged(int value) => ChangeLayer(EditLabels.SetScaling, l => l switch
    {
        ImageLayer i => i with { Scaling = (PictureScaling)value },
        ArtFrameLayer a => a with { Scaling = (PictureScaling)value },
        _ => l,
    });

    private void ChangeLayer(string label, Func<Layer, Layer> change)
    {
        // A list without a choice (-1) is one being filled, not a wish.
        if (!_refreshingLists && Blend >= 0 && Scaling >= 0 && Session is { Selection: [var only] } session)
        {
            _project.Try(() => Commands.Apply(label, session.TemplateId, t => t.UpdateLayer(only, change)));
        }
    }

    private delegate bool Parser(string text, out double value);

    private static bool Read(string text, string? shown, double current, Parser parse, out double value)
    {
        if (text == shown)
        {
            value = current;
            return true;
        }

        return parse(text, out value);
    }

    private static bool TryMm(string text, out double points)
    {
        var ok = LengthText.TryParse(text, Wording.Culture, LengthUnit.Millimetre, out var length);
        points = ok ? length.Points : 0;
        return ok;
    }

    private static bool TryNumber(string text, out double value) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, Wording.Culture, out value);
}

/// <summary>One step of the isolation bar: the template (no layer) or a group or layer inside it.</summary>
public sealed record IsolationCrumb(string Name, LayerId? Layer, bool IsLast)
{
    /// <summary>The template's step, first: in a symbol, it goes back to the template.</summary>
    public bool IsTemplate { get; init; }

    /// <summary>A symbol's step, when one is open: it leaves isolation inside the symbol.</summary>
    public bool IsSymbol { get; init; }

    /// <summary>Whether a separator comes before it: every step but the template's.</summary>
    public bool HasSeparator => !IsTemplate;
}
