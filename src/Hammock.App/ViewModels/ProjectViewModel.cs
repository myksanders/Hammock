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
using Hammock.Model.Units;
using Hammock.Imaging;
using Hammock.Persistence;
using Hammock.Rendering;
using Hammock.Services.Art;
using Hammock.Services.Layouts;
using Hammock.Services.Looks;
using Hammock.Services.Preferences;
using Hammock.Services.Projects;

namespace Hammock.App.ViewModels;

/// <summary>A set in the set list.</summary>
internal sealed record SetItem(SetId Id, string Name, int CardCount, string CardSize);

/// <summary>An open project: its sets, the card grid of the selected set, and the detail form of the selected cards.</summary>
internal sealed partial class ProjectViewModel : ObservableObject, IAsyncDisposable
{
    private readonly IDialogs _dialogs;
    private readonly Action<string> _showError;
    private readonly Action _fadeMessage;

    /// <summary>The person's own settings, the same for every project.</summary>
    public PreferencesStore Preferences { get; }

    /// <summary>The person's own look recipes, the same for every project (ADR 0045).</summary>
    public RecipeLibrary Recipes { get; }

    /// <summary>The starting layouts, the same for every project (ADR 0056).</summary>
    public LayoutLibrary Layouts { get; }

    public ProjectViewModel(ProjectSession session, IDialogs dialogs, Action<string> showError, Action? fadeMessage = null, PreferencesStore? preferences = null,
        RecipeLibrary? recipes = null, LayoutLibrary? layouts = null)
    {
        Recipes = recipes ?? new RecipeLibrary(null);
        Layouts = layouts ?? new LayoutLibrary(null);
        Session = session;
        Preferences = preferences ?? new PreferencesStore(null);
        _dialogs = dialogs;
        _showError = showError;
        _fadeMessage = fadeMessage ?? (() => { });
        Typesetter = new Typesetter(session.Fonts);
        var ui = SynchronizationContext.Current
            ?? throw new InvalidOperationException("A project view model belongs to the UI thread.");
        _ui = ui;
        Live = new Rendering.LiveLooks(Looks);
        Pictures = new PictureCache(session.Assets.PathOf, ui);
        var shrunk = new ShrunkPictures(Path.Combine(session.Path, ProjectFormat.WorkFolder, ProjectFormat.ArtCacheFolder));
        ArtPictures = new PictureCache(shrunk.Read, ui);
        _watcher = FolderWatcher.ForAssets(session.Path, ui, OnAssetsChanged);
        WatchArtFolder();
        Grid = new CardGridViewModel(this);
        Detail = new CardDetailViewModel(this);
        Gallery = new GalleryViewModel(this, dialogs, ui);
        TextChecks = new TextChecks(this, ui);
        Problems = new ProblemsViewModel(this);
        TextChecks.Changed += OnTextChecked;
        RefreshSets();
        SelectedSet = Sets.FirstOrDefault();
        Design = new DesignViewModel(this, dialogs);
        Document.Changed += OnChanged;
        Session.OwnFilesChanged += OnOwnFilesChanged;
        Pictures.Changed += OnSourcesChanged;
        ArtPictures.Changed += OnSourcesChanged;
        Typesetter.Changed += OnSourcesChanged;
        ArtFilesChanged += OnSourcesChanged;
        Gallery.Refresh();
        TextChecks.Update();
        RefreshProofChoices();
        RefreshFinishChoices();
    }

    private void OnSourcesChanged(object? sender, EventArgs e)
    {
        Gallery.SourcesChanged();
        if (sender is Typesetter)
        {
            TextChecks.FontsChanged();
        }
    }

    /// <summary>Finds the cards whose text doesn't fit, in the background.</summary>
    public TextChecks TextChecks { get; }

    /// <summary>The Problems list of the Cards view.</summary>
    public ProblemsViewModel Problems { get; }

    // A card's overset text came or went: its marks and the Problems list follow, once the checks settle.
    private void OnTextChecked(object? sender, CardId card)
    {
        Grid.MarkOverset(card);
        Gallery.MarkOverset(card);
        Design.MarkOverset(card);
        if (!_problemsQueued)
        {
            _problemsQueued = true;
            _ui.Post(_ =>
            {
                _problemsQueued = false;
                Problems.Refresh();
            }, null);
        }
    }

    private bool _problemsQueued;

    private readonly FolderWatcher _watcher;
    private readonly SynchronizationContext _ui;
    private FolderWatcher? _artWatcher;
    private string? _artWatched;

    /// <summary>How field values read in art file names: as they read on the card.</summary>
    public static ValueFormatter ArtNames { get; } = v => Wording.Of(v);

    /// <summary>Card art, shrunk once to the sizes the screen needs and kept in the project's working folder.</summary>
    public PictureCache ArtPictures { get; }

    /// <summary>Card art changed on disk (or the art folder did): anything showing art statuses should look again.</summary>
    public event EventHandler? ArtFilesChanged;

    private readonly Dictionary<string, Task<PictureInfo?>> _artInfo = new(StringComparer.Ordinal);

    /// <summary>The size and resolution of an art file, read from its header in the background; null when it can't be read.</summary>
    public Task<PictureInfo?> InspectArtAsync(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        if (!_artInfo.TryGetValue(path, out var info))
        {
            info = Task.Run<PictureInfo?>(() =>
            {
                try
                {
                    return PictureFiles.Inspect(path);
                }
                catch (UnreadablePictureException)
                {
                    return null;
                }
            });
            _artInfo[path] = info;
        }

        return info;
    }

    /// <summary>Forgets what was read about art files, after they changed on disk.</summary>
    public void ArtChanged()
    {
        _artInfo.Clear();
        ArtPictures.Clear();
        ArtFilesChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>A card as the lead knows it: its first text field's value, or its number in its set.</summary>
    public string CardLabel(Card card)
    {
        ArgumentNullException.ThrowIfNull(card);
        var current = Document.Current;
        var name = current.Schema.Fields.FirstOrDefault(f => f.Type is FieldType.Text);
        if (name is not null && card.Get(name.Id) is { } v && Wording.Of(v) is { Length: > 0 } label)
        {
            return label;
        }

        var number = current.CardsIn(card.Set).TakeWhile(c => c.Id != card.Id).Count() + 1;
        return Wording.Format(Strings.Design_CardNumber, number);
    }

    /// <summary>Where a card's art is, or why it can't be found.</summary>
    public ArtLocation LocateArt(Card card) => ArtLinks.Locate(Document.Current.Art, card, ArtNames);

    // Watches the art folder for art saved again or replaced, and follows the folder when another is chosen.
    private void WatchArtFolder()
    {
        var folder = Document.Current.Art.Folder;
        if (folder == _artWatched)
        {
            return;
        }

        _artWatcher?.Dispose();
        _artWatched = folder;
        _artWatcher = folder is null ? null : FolderWatcher.For(folder, _ui, names =>
        {
            if (names is null)
            {
                ArtPictures.Clear();
                _artInfo.Clear();
            }
            else
            {
                foreach (var name in names)
                {
                    var path = Path.GetFullPath(Path.Combine([folder, .. name.Split('/')]));
                    ArtPictures.Forget(path);
                    _artInfo.Remove(path);
                }
            }

            ArtFilesChanged?.Invoke(this, EventArgs.Empty);
        });
    }

    // A restored snapshot brought back fonts or pictures: load them again.
    private void OnOwnFilesChanged(object? sender, EventArgs e)
    {
        Typesetter.Reload();
        Pictures.Clear();
    }

    // Pictures changed on disk (saved again from another app, say): read them afresh.
    private void OnAssetsChanged(IReadOnlyCollection<string>? assets)
    {
        if (assets is null)
        {
            Pictures.Clear();
            return;
        }

        foreach (var asset in assets)
        {
            Pictures.Forget(asset);
        }
    }

    public ProjectSession Session { get; }

    /// <summary>The project's fonts, and the engine that sets its text frames.</summary>
    public Typesetter Typesetter { get; }

    /// <summary>The project's pictures, read in the background at the size the screen needs.</summary>
    public PictureCache Pictures { get; }

    /// <summary>
    /// Looks drawn for the canvas, card windows and thumbnails, kept so a redraw only draws the layers that changed.
    /// </summary>
    public Rendering.LookPictures Looks { get; } = new();

    /// <summary>Looks on canvases, which show a stand-in for a slow one while it is drawn in the background (ADR 0050).</summary>
    public Rendering.LiveLooks Live { get; }

    /// <summary>
    /// Lays out the text and finds the pictures <paramref name="drawing"/> needs. Pictures not read yet are started
    /// and draw as placeholders until <see cref="PictureCache.Changed"/> says they are ready.
    /// </summary>
    public CardSources Prepare(DisplayList drawing)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        var pictures = new Dictionary<string, Rendering.SourceImage>(StringComparer.Ordinal);
        var missing = new List<PlacedPicture>();
        foreach (var placed in drawing.Pictures())
        {
            var picture = placed.Picture;
            var asset = picture.Asset;
            if (Pictures.Get(asset, PixelsFor(placed)) is { } image)
            {
                pictures.TryAdd(asset, image);
            }
            else if (Pictures.IsMissing(asset))
            {
                missing.Add(placed);
            }
        }

        // Symbols' pictures (ADR 0030) draw where the layout puts them; one that can't be read shows as a placeholder in
        // the line, so it isn't marked like a missing picture layer.
        foreach (var placed in drawing.SymbolPictures())
        {
            if (!pictures.ContainsKey(placed.Picture.Asset) && Pictures.Get(placed.Picture.Asset, PixelsFor(placed)) is { } image)
            {
                pictures.Add(placed.Picture.Asset, image);
            }
        }

        var art = new Dictionary<CardId, Rendering.SourceImage>();
        var missingArt = new List<PlacedArt>();
        foreach (var placed in drawing.Arts())
        {
            var card = placed.Art.Card;
            if (art.ContainsKey(card))
            {
                continue;
            }

            var location = Document.Current.Cards.TryGetValue(card, out var c) ? LocateArt(c) : null;
            if (location?.Path is not { } path)
            {
                // Linked to art that isn't there: marked. A card with nothing linked just shows the plain placeholder.
                if (location?.HasLink == true)
                {
                    missingArt.Add(placed);
                }

                continue;
            }

            if (ArtPictures.Get(path, PixelsFor(placed.Placement, placed.Art.Width, placed.Art.Height)) is { } image)
            {
                art[card] = image;
            }
            else if (ArtPictures.IsMissing(path))
            {
                missingArt.Add(placed);
            }
        }

        var sources = new CardSources(Typesetter.Layout(drawing), pictures, missing, art, missingArt) { Looks = Looks, Live = Live, Finishes = ShownFinishes };
        return Proof is { } proof ? new CardSources(sources, proof) : sources;
    }

    /// <summary>
    /// The pixels a picture needs on its longer side to look sharp on screen: its box at 600 per inch, which holds
    /// up when the card is zoomed in on a high-density display.
    /// </summary>
    private static int PixelsFor(PlacedPicture placed) => PixelsFor(placed.Placement, placed.Picture.Width, placed.Picture.Height);

    private static int PixelsFor(Affine placement, Length width, Length height)
    {
        const double ScreenPixelsPerInch = 600;
        var scale = Math.Sqrt(Math.Abs(placement.Determinant));
        var longer = Math.Max(width.Inches, height.Inches) * scale;
        return (int)Math.Clamp(Math.Ceiling(longer * ScreenPixelsPerInch), 1, PictureCache.LargestSide);
    }

    public Document Document => Session.Document;

    public string Name => Document.Current.Name;

    public ObservableCollection<SetItem> Sets { get; } = [];

    public CardGridViewModel Grid { get; }

    public CardDetailViewModel Detail { get; }

    /// <summary>The set gallery: every card of the grid drawn with its template.</summary>
    public GalleryViewModel Gallery { get; }

    /// <summary>The Design mode: templates and the canvas.</summary>
    public DesignViewModel Design { get; }

    [ObservableProperty]
    private SetItem? _selectedSet;

    partial void OnSelectedSetChanged(SetItem? value)
    {
        Grid.Reload();
        Design?.Refresh();
    }

    public async ValueTask DisposeAsync()
    {
        TextChecks.Stop();
        TextChecks.Changed -= OnTextChecked;
        Document.Changed -= OnChanged;
        Session.OwnFilesChanged -= OnOwnFilesChanged;
        Pictures.Changed -= OnSourcesChanged;
        ArtPictures.Changed -= OnSourcesChanged;
        Typesetter.Changed -= OnSourcesChanged;
        ArtFilesChanged -= OnSourcesChanged;

        foreach (var card in _in3D.ToList())
        {
            await card.StopAsync();
        }

        // The gallery's worker may be drawing a card with the proof's profile and the kept looks: they are freed only
        // once it has finished, never under it.
        await Gallery.StopAsync();
        Gallery.Dispose();
        await Live.StopAsync();
        await Design.Nodes.StopAsync();
        _watcher.Dispose();
        _artWatcher?.Dispose();
        Design.Dispose();
        Typesetter.Dispose();
        foreach (var proof in _proofs.Values)
        {
            proof.Dispose();
        }

        Live.Dispose();
        Looks.Dispose();
        await Session.DisposeAsync();
    }

    public void ShowError(string message) => _showError(message);

    /// <summary>The person moved on (switched tools): a message that fades goes now.</summary>
    public void FadeMessage() => _fadeMessage();

    /// <summary>Export set as PNG: the selected set's cards as print-resolution files.</summary>
    [RelayCommand]
    private async Task ShowExportAsync()
    {
        if (SelectedSet is not null)
        {
            await _dialogs.ShowExportAsync(new ExportViewModel(this, _dialogs));
        }
    }

    /// <summary>Export for 3D: the selected cards, or the set, as objects and maps for a 3D program.</summary>
    [RelayCommand]
    private async Task ShowExport3DAsync()
    {
        if (SelectedSet is not null)
        {
            await _dialogs.ShowExport3DAsync(new Export3DViewModel(this, _dialogs));
        }
    }

    /// <summary>View &gt; Card in 3D: the current card as an object to turn in the hand, in a window that stays beside the work.</summary>
    [RelayCommand]
    private void ShowIn3D()
    {
        if (_in3D.FirstOrDefault(c => !c.IsOfCardWindow) is { } open)
        {
            _dialogs.ShowCard3D(open);
            return;
        }

        ShowIn3D(null);
    }

    /// <summary>Shows the card of <paramref name="window"/>, or the current one, in 3D.</summary>
    public void ShowIn3D(CardWindowViewModel? window)
    {
        var card = new Card3DViewModel(this, window);
        _in3D.Add(card);
        _dialogs.ShowCard3D(card);
    }

    private readonly List<Card3DViewModel> _in3D = [];

    /// <summary>The lighting last chosen in the 3D window, for the next time it opens.</summary>
    public int Lighting3D { get; set; }

    /// <summary>How pictures of cards in 3D were saved the last time.</summary>
    public Save3DChoices Save3D { get; set; } = new();

    /// <summary>Asks how, and saves what the 3D window shows as a picture or a turning card.</summary>
    internal Task SaveIn3DAsync(Card3DViewModel card, bool isTurning) => _dialogs.ShowSave3DAsync(card, new Save3DViewModel(this, card, _dialogs, isTurning));

    internal void Closed3D(Card3DViewModel card) => _in3D.Remove(card);

    /// <summary>Asks the main window to show the Design tab, after <see cref="ShowInDesign"/> has set it up.</summary>
    public event EventHandler? DesignRequested;

    /// <summary>
    /// Shows a card in the Design tab: its set and the card chosen (so the canvas previews it), its template's front or
    /// back, and <paramref name="layer"/> selected. Preflight's lines go here.
    /// </summary>
    public void ShowInDesign(Card card, TemplateId front, bool back, LayerId? layer)
    {
        ArgumentNullException.ThrowIfNull(card);
        if (SelectedSet?.Id != card.Set)
        {
            SelectedSet = Sets.FirstOrDefault(s => s.Id == card.Set);
        }

        Grid.ClearFilter();
        Grid.Select([card.Id]);
        Design.Show(front, back, layer);
        DesignRequested?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Open in Design, on a card in Cards or the gallery: the template the first selected card is drawn with.</summary>
    [RelayCommand]
    private void OpenInDesign()
    {
        if (Grid.Selection is [var first, ..] && Document.Current.Cards.TryGetValue(first, out var card))
        {
            Design.Follow([first]);
            if (Document.Current.FindSet(card.Set)?.TemplateFor(card) is { } template)
            {
                Design.Show(template, back: false, null);
            }

            DesignRequested?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Print Setup: laying the cards out on paper, previewing the sheets, and Export PDF.</summary>
    [RelayCommand]
    private async Task ShowPrintSetupAsync()
    {
        await _dialogs.ShowPrintSetupAsync(new PrintSetupViewModel(this, _dialogs)); // which disposes it when closed
        RefreshProofChoices(); // a profile may have been added
    }

    private readonly Dictionary<string, ScreenProof> _proofs = new(StringComparer.Ordinal);

    /// <summary>The soft proof the canvas and thumbnails show (View > Proof Colours), or null for screen colours.</summary>
    public ScreenProof? Proof { get; private set; }

    /// <summary>View > Proof Colours: Off, then each print profile in the project.</summary>
    public ObservableCollection<ProofChoice> ProofChoices { get; } = [];

    /// <summary>"Proof: PSO Coated v3.icc" beside the project's name while proofing, so proofed colours aren't taken for the real ones.</summary>
    public string? ProofLabel => Proof is { } proof ? Wording.Format(Strings.Proof_Label, proof.Name) : null;

    /// <summary>The canvas and thumbnails show cards another way: they start or stop proofing, change profile, or show other finishes.</summary>
    public event EventHandler? ShownAsChanged;

    /// <summary>View > Finish: colours with foil, gloss and height, or one of them alone, as a picture editor shows a channel.</summary>
    public FinishView FinishShown { get; private set; } = FinishView.All;

    /// <summary>The entries of View > Finish.</summary>
    public ObservableCollection<FinishChoice> FinishChoices { get; } = [];

    /// <summary>"Showing foil" beside the project's name while one finish shows alone, so black cards aren't taken for broken ones.</summary>
    public string? FinishLabel => FinishShown switch
    {
        FinishView.Foil => Strings.Finish_ShowingFoil,
        FinishView.Gloss => Strings.Finish_ShowingGloss,
        FinishView.Height => Strings.Finish_ShowingHeight,
        _ => null,
    };

    // A proof shows what a printer prints, which without a foil plate is the ink. One finish alone has no colours to proof.
    private FinishView ShownFinishes => Proof is not null && FinishShown == FinishView.All ? FinishView.InkOnly : FinishShown;

    /// <summary>Shows the finishes of cards on screen as <paramref name="view"/> says. It belongs to the window, not the project.</summary>
    public void ShowFinish(FinishView view)
    {
        if (view != FinishShown)
        {
            FinishShown = view;
            OnPropertyChanged(nameof(FinishLabel));
            RefreshFinishChoices();
            Gallery.SourcesChanged();
            ShownAsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void RefreshFinishChoices()
    {
        (string, FinishView)[] views =
        [
            (Strings.Finish_ViewAll, FinishView.All), (Strings.Finish_ViewInk, FinishView.InkOnly), (Strings.Finish_ViewFoil, FinishView.Foil),
            (Strings.Finish_ViewGloss, FinishView.Gloss), (Strings.Finish_ViewHeight, FinishView.Height),
        ];
        FinishChoices.Clear();
        foreach (var (label, view) in views)
        {
            FinishChoices.Add(new FinishChoice(label, view, view == FinishShown, this));
        }
    }

    /// <summary>Proofs with the project's profile called <paramref name="name"/>, or stops proofing for null.</summary>
    public void ProofWith(string? name)
    {
        ScreenProof? proof = null;
        if (name is not null && !_proofs.TryGetValue(name, out proof) && Session.Profiles.Load(name) is { } profile)
        {
            proof = _proofs[name] = new ScreenProof(name, profile);
        }

        if (proof != Proof)
        {
            Proof = proof;
            OnPropertyChanged(nameof(ProofLabel));
            RefreshProofChoices();
            Gallery.SourcesChanged();
            ShownAsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Lists the profiles anew; proofing stops if its profile has gone.</summary>
    public void RefreshProofChoices()
    {
        var names = Session.Profiles.Names();
        if (Proof is { } proof && !names.Contains(proof.Name, StringComparer.Ordinal))
        {
            ProofWith(null);
            return;
        }

        ProofChoices.Clear();
        ProofChoices.Add(new ProofChoice(Strings.Proof_Off, null, Proof is null, this));
        foreach (var name in names)
        {
            ProofChoices.Add(new ProofChoice(name.Replace("_", "__", StringComparison.Ordinal), name, Proof?.Name == name, this)); // a menu reads _ as an access key
        }

        if (names.Count == 0)
        {
            ProofChoices.Add(new ProofChoice(Strings.Proof_None, null, false, this) { IsEnabled = false });
        }
    }

    /// <summary>The Card art window: every card's art, the art folder and the file name pattern.</summary>
    [RelayCommand]
    private async Task ShowArtLinksAsync()
    {
        using var links = new ArtLinksViewModel(this, _dialogs);
        await _dialogs.ShowArtLinksAsync(links);
    }

    private Document.Gesture? _merging;

    /// <summary>
    /// Starts gathering edits into one undo step, for a drag on a number box: each value it passes through is applied
    /// as typed, live, and the whole drag is undone at once.
    /// </summary>
    public void BeginMergedEdits()
    {
        if (!Document.InGesture)
        {
            _merging = Document.MergeEdits();
        }
    }

    /// <summary>Ends <see cref="BeginMergedEdits"/>, keeping what the drag did as one undo step.</summary>
    public void EndMergedEdits()
    {
        if (_merging is { IsOpen: true } merging)
        {
            merging.Commit();
        }

        _merging = null;
    }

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

    /// <summary>The card sizes with names of their own, the usual one first.</summary>
    internal static IReadOnlyList<(string Name, PhysicalSize Size)> CardSizes { get; } =
    [
        (Strings.Size_Poker, PhysicalSize.Cards.Poker),
        (Strings.Size_UsPoker, PhysicalSize.Cards.UsPoker),
        (Strings.Size_Bridge, PhysicalSize.Cards.Bridge),
        (Strings.Size_Japanese, PhysicalSize.Cards.Japanese),
        (Strings.Size_Tarot, PhysicalSize.Cards.Tarot),
        (Strings.Size_MiniAmerican, PhysicalSize.Cards.MiniAmerican),
        (Strings.Size_MiniEuropean, PhysicalSize.Cards.MiniEuropean),
    ];

    [RelayCommand]
    private async Task ChangeCardSizeAsync(SetItem? set)
    {
        if ((set ?? SelectedSet) is not { } s)
        {
            return;
        }

        var presets = CardSizes;
        var options = presets.Select(p => new DialogOption(Wording.Format(Strings.Size_Preset, p.Name, SizeText(p.Size))))
            .Append(new DialogOption(Strings.Size_Custom)).ToList();
        var chosen = await _dialogs.ChooseAsync(Strings.Dialog_CardSizeTitle, Wording.Format(Strings.Dialog_CardSizeMessage, s.Name, s.CardSize), options);
        if (chosen is not { } index)
        {
            return;
        }

        var size = index < presets.Count ? presets[index].Size : await AskCustomSizeAsync(Document.Current.FindSet(s.Id)!.CardSize);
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

        if (changes.ArtSourceChanged)
        {
            WatchArtFolder();
        }

        if (!changes.Sets.IsEmpty || changes.SetOrderChanged || !changes.Cards.Added.IsEmpty || !changes.Cards.Removed.IsEmpty || !changes.Cards.Changed.IsEmpty)
        {
            RefreshSets();
        }

        Grid.Apply(changes);
        Detail.Refresh();
        Gallery.Refresh();
        Design.Refresh();
        TextChecks.Update(changes);
        if (!changes.Sets.IsEmpty || changes.SetOrderChanged || !changes.Cards.IsEmpty || !changes.Fields.IsEmpty)
        {
            Problems.Refresh();
        }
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

/// <summary>An entry of View > Proof Colours: Off, or a print profile of the project.</summary>
internal sealed class ProofChoice(string label, string? profile, bool isChecked, ProjectViewModel project)
{
    public string Label { get; } = label;

    public string? Profile { get; } = profile;

    public bool IsChecked { get; } = isChecked;

    /// <summary>False for the hint shown when the project has no profiles.</summary>
    public bool IsEnabled { get; init; } = true;

    public IRelayCommand Choose { get; } = new RelayCommand(() => project.ProofWith(profile));
}

/// <summary>An entry of View > Finish: every finish over the colours, the colours alone, or one finish in grey.</summary>
internal sealed class FinishChoice(string label, FinishView view, bool isChecked, ProjectViewModel project)
{
    public string Label { get; } = label;

    public FinishView View { get; } = view;

    public bool IsChecked { get; } = isChecked;

    public IRelayCommand Choose { get; } = new RelayCommand(() => project.ShowFinish(view));
}
