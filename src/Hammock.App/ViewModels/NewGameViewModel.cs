using System.Collections.Immutable;
using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Persistence.Csv;
using Hammock.Services.Csv;
using Hammock.Services.Editing;
using Hammock.Services.Layouts;
using Hammock.Services.Projects;

namespace Hammock.App.ViewModels;

/// <summary>A page of the New project window.</summary>
internal enum NewGameStep
{
    /// <summary>What have you got?</summary>
    Start,

    /// <summary>The columns of a spreadsheet.</summary>
    Sheet,

    /// <summary>What a card has, and a first few cards.</summary>
    Idea,

    /// <summary>The card's size, its layout, and what fills it.</summary>
    Design,

    /// <summary>The project's name and folder.</summary>
    Place,
}

/// <summary>What a new project is made from.</summary>
internal enum NewGameRoute
{
    Sheet,
    Idea,
    Example,
    Empty,
}

/// <summary>A card size to choose, with its name.</summary>
internal sealed record CardSizeChoice(string Label, PhysicalSize Size)
{
    public override string ToString() => Label;
}

/// <summary>
/// The New project window (ADR 0057): from a spreadsheet, an idea or the example to a set of cards, with a card drawn beside
/// every page. It works on a draft in memory; the project's folder is made only by <see cref="Create"/>, at the end.
/// </summary>
internal sealed partial class NewGameViewModel : ObservableObject, IAsyncDisposable
{
    /// <summary>How wide cards are drawn, in pixels: twice the width of the large one in the window.</summary>
    private const int CardWidth = 600;

    private readonly IDialogs _dialogs;
    private readonly LayoutLibrary _layouts;
    private readonly Func<ExampleGame> _loadExample;
    private readonly string _projects;
    private readonly Project _empty = Project.Create(Strings.NewGame_DefaultName, Strings.DefaultSetName);
    private readonly TemplatePreviews _previews;
    private readonly List<NewGameStep> _been = [];
    private Project _draft;
    private FieldId? _nameField;
    private ExampleGame? _example;
    private TemplatePreviews? _examplePreviews;
    private string? _exampleArt;
    private TemplateStart? _exampleCard;
    private NewGameRoute _route = NewGameRoute.Idea;
    private string _suggestedName = Strings.NewGame_DefaultName;
    private string? _folder;
    private int _at;

    /// <param name="dialogs">For choosing files and folders.</param>
    /// <param name="layouts">The starting layouts.</param>
    /// <param name="example">Loads the example game, when it is asked for.</param>
    /// <param name="projects">The folder new projects go in unless another is chosen.</param>
    public NewGameViewModel(IDialogs dialogs, LayoutLibrary layouts, Func<ExampleGame> example, string projects)
    {
        _dialogs = dialogs;
        _layouts = layouts;
        _loadExample = example;
        _projects = projects;
        _draft = _empty;
        _cardSize = CardSizes[0];
        _previews = new TemplatePreviews(new PreviewSource(() => _draft, _empty.Sets[0].Id, () => ShownCard, _ => null, _ => null), CardWidth);
        Starts = [.. layouts.Shipped.Concat(layouts.Own()).Select(TemplateStart.From), TemplateStart.Empty()];
        _start = Starts[0];
        IdeaFields = MakeIdeaFields();
        AddIdeaCard();
        Match();
        Redraw();
    }

    // --- The pages ---

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStart), nameof(IsSheet), nameof(IsIdea), nameof(IsDesign), nameof(IsPlace), nameof(Title), nameof(Hint), nameof(CanGoBack), nameof(CanGoOn), nameof(ShowsNext), nameof(ShowsCard))]
    [NotifyCanExecuteChangedFor(nameof(BackCommand), nameof(NextCommand))]
    private NewGameStep _step;

    public bool IsStart => Step == NewGameStep.Start;

    public bool IsSheet => Step == NewGameStep.Sheet;

    public bool IsIdea => Step == NewGameStep.Idea;

    public bool IsDesign => Step == NewGameStep.Design;

    public bool IsPlace => Step == NewGameStep.Place;

    public string Title => Step switch
    {
        NewGameStep.Start => Strings.NewGame_StartTitle,
        NewGameStep.Sheet => Strings.NewGame_SheetTitle,
        NewGameStep.Idea => Strings.NewGame_IdeaTitle,
        NewGameStep.Design => Strings.NewGame_DesignTitle,
        _ => Strings.NewGame_PlaceTitle,
    };

    public string Hint => Step switch
    {
        NewGameStep.Start => Strings.NewGame_StartHint,
        NewGameStep.Sheet => Strings.NewGame_SheetHint,
        NewGameStep.Idea => Strings.NewGame_IdeaHint,
        NewGameStep.Design => Strings.NewGame_DesignHint,
        _ => _route == NewGameRoute.Example ? Strings.NewGame_ExampleHint : Strings.NewGame_PlaceHint,
    };

    /// <summary>What the project is being made from.</summary>
    public NewGameRoute Route => _route;

    /// <summary>What went wrong, shown in the window; null when nothing did.</summary>
    [ObservableProperty]
    private string? _message;

    public bool CanGoBack => !IsStart;

    /// <summary>Whether this page is complete. The first page goes on by itself, when something is chosen.</summary>
    public bool CanGoOn => Step switch
    {
        NewGameStep.Sheet => Sheet?.CanImport == true,
        NewGameStep.Idea or NewGameStep.Design => true,
        _ => false,
    };

    /// <summary>The pages with a Next button: the first goes on by its choices, and the last has Create.</summary>
    public bool ShowsNext => IsSheet || IsIdea || IsDesign;

    public bool CanCreate => IsPlace && NameProblem is null;

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void Back()
    {
        Message = null;
        Go(_been[^1], forward: false);
        _been.RemoveAt(_been.Count - 1);
    }

    [RelayCommand(CanExecute = nameof(CanGoOn))]
    private void Next() => Go(Step == NewGameStep.Design ? NewGameStep.Place : NewGameStep.Design);

    private void Go(NewGameStep step, bool forward = true)
    {
        if (forward)
        {
            _been.Add(Step);
        }

        Step = step;
        OnPropertyChanged(nameof(CanCreate));
        OnPropertyChanged(nameof(Route));
        Redraw();
    }

    /// <summary>Starts from the example, or from nothing: only a name and a place are left to choose.</summary>
    [RelayCommand]
    private void StartWith(NewGameRoute route)
    {
        Message = null;
        _route = route;
        _at = 0;
        switch (route)
        {
            case NewGameRoute.Example:
                LoadExample();
                Suggest(Strings.NewGame_ExampleName);
                Go(NewGameStep.Place);
                break;
            case NewGameRoute.Empty:
                Suggest(Strings.NewGame_DefaultName);
                Go(NewGameStep.Place);
                break;
            default:
                Suggest(Strings.NewGame_DefaultName);
                BuildIdea();
                Go(NewGameStep.Idea);
                break;
        }
    }

    // --- A spreadsheet ---

    /// <summary>The import being set up, with all its rules; the page shows only the kinds of the columns and the name.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanGoOn), nameof(SheetSummary), nameof(NameColumns), nameof(NameColumn))]
    [NotifyCanExecuteChangedFor(nameof(NextCommand))]
    private ImportViewModel? _sheet;

    public ObservableCollection<SheetColumn> Columns { get; } = [];

    /// <summary>The columns the card's name can come from.</summary>
    public IReadOnlyList<MatchChoice> NameColumns => Sheet is { } s ? [.. s.MatchChoices.Where(m => m.Column >= 0)] : [];

    /// <summary>The column the card's name comes from. A list being filled again offers null, which isn't a choice.</summary>
    public MatchChoice? NameColumn
    {
        get => NameColumns.FirstOrDefault(c => c == Sheet!.Match);
        set
        {
            if (value is not null && Sheet is { } sheet)
            {
                sheet.Match = value;
            }
        }
    }

    /// <summary>"24 cards", or why they can't come in.</summary>
    public string SheetSummary => Sheet switch
    {
        { CanImport: true, Plan: { } plan } => Wording.Cards(plan.NewCount),
        { } s => s.Summary,
        _ => "",
    };

    [RelayCommand]
    private async Task ChooseSheetAsync()
    {
        if (await _dialogs.PickCsvToOpenAsync(Strings.Dialog_ImportCsv) is not { } file)
        {
            return;
        }

        ImportViewModel import;
        try
        {
            import = ImportViewModel.Load(file, new Document(_empty), _empty.Sets[0].Id);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CsvSheetException or InvalidEditException)
        {
            Message = Wording.Format(Strings.Error_ImportFailed, e.Message);
            return;
        }

        Message = null;
        _route = NewGameRoute.Sheet;
        _at = 0;
        if (Sheet is not null)
        {
            Sheet.PropertyChanged -= OnSheetChanged;
        }

        import.PropertyChanged += OnSheetChanged;
        Columns.Clear();
        foreach (var column in import.Columns.Where(c => c.Target.Kind != ColumnTarget.HammockId))
        {
            Columns.Add(new SheetColumn(column));
        }

        Sheet = import;
        Suggest(Path.GetFileNameWithoutExtension(file));
        BuildSheet();
        if (Step != NewGameStep.Sheet)
        {
            Go(NewGameStep.Sheet);
        }
    }

    private void OnSheetChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The summary is the last thing an import works out about its plan.
        if (e.PropertyName is nameof(ImportViewModel.Plan) or nameof(ImportViewModel.CanImport) or nameof(ImportViewModel.Summary))
        {
            OnPropertyChanged(nameof(CanGoOn));
            OnPropertyChanged(nameof(SheetSummary));
            NextCommand.NotifyCanExecuteChanged();
        }

        if (e.PropertyName == nameof(ImportViewModel.Plan))
        {
            BuildSheet();
        }
    }

    private void BuildSheet()
    {
        if (Sheet?.Plan is not { CanApply: true } plan)
        {
            return;
        }

        try
        {
            var made = new Document(_empty);
            made.Edit(EditLabels.ImportCsv, plan.Apply);
            var name = Sheet.Columns.FirstOrDefault(c => c.Index == Sheet.Match.Column && c.IsNew)?.NewName.Trim();
            SetDraft(made.Current, name is null ? null : made.Current.Schema.FindByName(name)?.Id);
        }
        catch (InvalidEditException e)
        {
            Message = Wording.Format(Strings.Error_ImportFailed, e.Message);
        }
    }

    // --- An idea ---

    /// <summary>What a card can have, to tick.</summary>
    public IReadOnlyList<IdeaField> IdeaFields { get; }

    /// <summary>The first few cards, typed here.</summary>
    public ObservableCollection<IdeaCard> IdeaCards { get; } = [];

    public bool CanAddIdeaCard => IdeaCards.Count < 10;

    [RelayCommand(CanExecute = nameof(CanAddIdeaCard))]
    private void AddIdeaCard()
    {
        var card = new IdeaCard(typed => BuildIdea(typed));
        card.Show(ActiveIdeaFields());
        IdeaCards.Add(card);
        AddIdeaCardCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void RemoveIdeaCard(IdeaCard card)
    {
        IdeaCards.Remove(card);
        if (IdeaCards.Count == 0)
        {
            AddIdeaCard();
        }

        AddIdeaCardCommand.NotifyCanExecuteChanged();
        BuildIdea();
    }

    private IReadOnlyList<IdeaField> MakeIdeaFields()
    {
        static FieldDef Choice(string name, string choices) => FieldDef.Create(name, FieldType.Choice, [.. Hammock.Model.Conversion.ValueText.SplitChoices(choices)]);
        return
        [
            new(Strings.Idea_Name, Strings.Idea_NameHint, true, OnIdeaFields, FieldDef.Create(Strings.Idea_Name, FieldType.Text)) { IsFixed = true },
            new(Strings.Idea_Cost, Strings.Idea_CostHint, true, OnIdeaFields, FieldDef.Create(Strings.Idea_Cost, FieldType.Number)),
            new(Strings.Idea_Type, Strings.Idea_TypeHint, true, OnIdeaFields, Choice(Strings.Idea_Type, Strings.Idea_TypeChoices)),
            new(Strings.Idea_Faction, Strings.Idea_FactionHint, false, OnIdeaFields, Choice(Strings.Idea_Faction, Strings.Idea_FactionChoices)),
            new(Strings.Idea_Rules, Strings.Idea_RulesHint, true, OnIdeaFields, FieldDef.Create(Strings.Idea_Rules, FieldType.MultilineText)),
            new(Strings.Idea_Flavour, Strings.Idea_FlavourHint, false, OnIdeaFields, FieldDef.Create(Strings.Idea_Flavour, FieldType.MultilineText)),
            new(Strings.Idea_Stats, Strings.Idea_StatsHint, false, OnIdeaFields,
                FieldDef.Create(Strings.Idea_Attack, FieldType.Number), FieldDef.Create(Strings.Idea_Health, FieldType.Number)),
        ];
    }

    private IReadOnlyList<FieldDef> ActiveIdeaFields() => [.. IdeaFields.SelectMany(f => f.Fields)];

    private void OnIdeaFields()
    {
        var fields = ActiveIdeaFields();
        foreach (var card in IdeaCards)
        {
            card.Show(fields);
        }

        BuildIdea();
    }

    private void BuildIdea(IdeaCard? typed = null)
    {
        var set = _empty.Sets[0].Id;
        var fields = ActiveIdeaFields();
        var cards = IdeaCards.Where(c => !c.IsBlank).Select(c => c.ToCard(set)).ToList();
        if (typed is not null && cards.FindIndex(c => c.Id == typed.Id) is >= 0 and var at)
        {
            _at = at;
        }

        SetDraft(_empty with { Schema = new Schema([.. fields]), Cards = _empty.Cards.AddRange(cards.Select(c => KeyValuePair.Create(c.Id, c))) }, fields[0].Id);
    }

    // --- The card's design ---

    /// <summary>The starting layouts, and an empty card.</summary>
    public IReadOnlyList<TemplateStart> Starts { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Rows), nameof(HasRows), nameof(SizeNote), nameof(Shown), nameof(ShowsCard))]
    private TemplateStart? _start;

    partial void OnStartChanged(TemplateStart? value) => Redraw();

    public IReadOnlyList<MatchRow> Rows => Start?.Rows ?? [];

    public bool HasRows => Rows.Count > 0;

    public static IReadOnlyList<CardSizeChoice> CardSizes { get; } =
        [.. ProjectViewModel.CardSizes.Select(s => new CardSizeChoice(Wording.Format(Strings.Size_Preset, s.Name, ProjectViewModel.SizeText(s.Size)), s.Size))];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeNote))]
    private CardSizeChoice _cardSize;

    partial void OnCardSizeChanged(CardSizeChoice value)
    {
        if (value is not null)
        {
            _draft = Sized(_draft);
            Redraw();
        }
    }

    /// <summary>Says that the layout is scaled to the chosen size; null when it isn't.</summary>
    public string? SizeNote => Start?.Layout?.Layout is { } layout && LayoutFit.IsScaled(layout, Sized(_draft).Sets[0]) ? Strings.NewGame_Scaled : null;

    private Project Sized(Project project) => project with { Sets = project.Sets.SetItem(0, project.Sets[0] with { CardSize = CardSize.Size }) };

    // The cards changed. Matches chosen by hand stay as long as the fields are the same.
    private void SetDraft(Project project, FieldId? name)
    {
        var same = project.Schema.Equals(_draft.Schema) && name == _nameField;
        _draft = Sized(project);
        _nameField = name;
        _at = Math.Clamp(_at, 0, Math.Max(0, Cards.Count - 1));
        if (!same)
        {
            Match();
        }

        Redraw();
    }

    private void Match()
    {
        foreach (var start in Starts)
        {
            start.Suggest(_draft.Schema, layout => FieldMatching.SuggestForNew(layout, _draft.Schema, _nameField), () => Redraw(start));
        }

        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(HasRows));
    }

    // --- The card beside the pages ---

    private IReadOnlyList<Card> Cards => _route == NewGameRoute.Example
        ? _example is { } e ? [.. e.Project.CardsIn(e.Project.Sets[0].Id)] : []
        : [.. _draft.CardsIn(_draft.Sets[0].Id)];

    private Card? ShownCard => Cards is { Count: > 0 } cards ? cards[Math.Clamp(_at, 0, cards.Count - 1)] : null;

    /// <summary>The card drawn beside the page.</summary>
    public TemplateStart? Shown => _route == NewGameRoute.Example ? _exampleCard : Start;

    public bool ShowsCard => _route != NewGameRoute.Empty || IsStart;

    public bool HasSeveralCards => ShowsCard && Cards.Count > 1;

    /// <summary>"Card 2 of 24", or that it is a sample.</summary>
    public string CardCaption => Cards.Count == 0 ? Strings.NewGame_SampleCard : Wording.Format(Strings.NewGame_CardOf, _at + 1, Cards.Count);

    [RelayCommand]
    private void Turn(string by)
    {
        if (Cards.Count is > 0 and var count)
        {
            _at = (_at + int.Parse(by, System.Globalization.CultureInfo.InvariantCulture) + count) % count;
            Redraw();
        }
    }

    /// <summary>Every picture asked for has been drawn; for tests waiting on the window.</summary>
    public Task Previews => Task.WhenAll(_previews.Finished, _examplePreviews?.Finished ?? Task.CompletedTask);

    private void Redraw(TemplateStart? only = null)
    {
        if (_route == NewGameRoute.Example && _example is { } example && ShownCard is { } card)
        {
            _exampleCard = TemplateStart.Copy(example.Project.Sets[0].TemplateFor(card)!.Value, "");
            _examplePreviews!.Draw([_exampleCard]);
        }
        else if (IsDesign)
        {
            _previews.Draw(only is null ? Starts : [only]);
        }
        else if (Start is { } start)
        {
            _previews.Draw([start]);
        }

        OnPropertyChanged(nameof(Shown));
        OnPropertyChanged(nameof(ShowsCard));
        OnPropertyChanged(nameof(HasSeveralCards));
        OnPropertyChanged(nameof(CardCaption));
    }

    // --- The example ---

    private void LoadExample()
    {
        if (_example is not null)
        {
            return;
        }

        _example = _loadExample();
        var project = _example.Project;
        _exampleArt = Path.Combine(Path.GetTempPath(), "hammock-example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_exampleArt);
        foreach (var (file, bytes) in _example.Art)
        {
            File.WriteAllBytes(Path.Combine(_exampleArt, file), bytes);
        }

        var art = project.Art with { Folder = _exampleArt };
        _examplePreviews = new TemplatePreviews(
            new PreviewSource(() => project, project.Sets[0].Id, () => ShownCard, _ => null, card => Hammock.Services.Art.ArtLinks.Locate(art, card, ProjectViewModel.ArtNames).Path)
            {
                Fonts = [.. _example.Fonts],
            },
            CardWidth);
    }

    // --- The name and the folder ---

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameProblem), nameof(CanCreate), nameof(Folder))]
    private string _name = Strings.NewGame_DefaultName;

    public string? NameProblem => string.IsNullOrWhiteSpace(Name) ? Strings.Name_Empty : null;

    /// <summary>Where the project will be made: a new folder with its name, unless an empty one was chosen for it.</summary>
    public string Folder => _folder is { } chosen ? ProjectPlace.For(chosen, Name ?? "") : ProjectPlace.Inside(_projects, Name ?? "");

    // The name follows what is being made until another is typed.
    private void Suggest(string name)
    {
        if (Name == _suggestedName)
        {
            Name = _suggestedName = name;
        }
    }

    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        if (await _dialogs.PickProjectFolderAsync(Strings.NewGame_FolderTitle) is { } folder)
        {
            _folder = folder;
            OnPropertyChanged(nameof(Folder));
        }
    }

    /// <summary>
    /// Makes the project's folder with everything chosen. Throws <see cref="IOException"/> or
    /// <see cref="UnauthorizedAccessException"/> when it can't be written.
    /// </summary>
    public async Task<ProjectSession> CreateAsync(TimeProvider time)
    {
        var folder = Folder;
        if (_route == NewGameRoute.Example)
        {
            return _example!.Create(folder, Name, time);
        }

        if (_route == NewGameRoute.Empty)
        {
            return ProjectSession.Create(folder, Name, Strings.DefaultSetName, time);
        }

        var session = ProjectSession.Create(folder, _draft with { Name = Name.Trim() }, time);
        try
        {
            var set = session.Document.Current.Sets[0].Id;
            if (Start?.Layout?.Layout is { } layout)
            {
                session.AddLayout(set, layout, Start.Matches, layout.Name);
            }
            else
            {
                session.Templates.NewTemplate(set, Strings.Design_DefaultTemplateName);
            }

            return session;
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _previews.DisposeAsync();
        if (_examplePreviews is not null)
        {
            await _examplePreviews.DisposeAsync();
        }

        try
        {
            if (_exampleArt is not null)
            {
                Directory.Delete(_exampleArt, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left for the system to clear, as a preview's pictures are.
        }
    }
}
