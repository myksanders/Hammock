using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Printing;
using Hammock.Model.Units;
using Hammock.Print.Imposition;
using Hammock.Services.Export;
using Hammock.Services.Projects;
using Hammock.Services.Snapshots;

namespace Hammock.App.ViewModels;

/// <summary>A paper in the Paper list: a named size, a size typed by hand, or a page per card.</summary>
internal sealed record PaperChoice(string Label, PhysicalSize? Size, bool Custom = false)
{
    public override string ToString() => Label;
}

/// <summary>A choice in one of the window's lists: what it shows, and the value it stands for.</summary>
internal sealed record Labelled<T>(string Label, T Value)
{
    public override string ToString() => Label;
}

/// <summary>A line of preflight, in words.</summary>
internal sealed record PreflightRow(PreflightItem Item, string Text)
{
    public bool IsNote => Item.IsNote;

    public bool CanShow => Item.Card is not null && Item.Front is not null;
}

/// <summary>A set in Which cards, ticked when the setup prints it.</summary>
internal sealed partial class PrintSetChoice(PrintSetupViewModel owner, CardSet set) : ObservableObject
{
    public SetId Id => set.Id;

    public string Name => set.Name;

    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value) => owner.SetsChanged();
}

/// <summary>
/// The Print Setup window (Phase 4 step 5, decision Z): the setups, the chosen one's settings on the right and a preview
/// of its sheets on the left, paging through them, and Export PDF. The starting setups can't be changed; Copy makes
/// one that can. Every change is one undoable edit through <see cref="Services.Editing.PrintSetupCommands"/>.
/// </summary>
internal sealed partial class PrintSetupViewModel : ObservableObject, IDisposable
{
    /// <summary>The preview's resolution: enough to see the cards and their marks, quick to draw.</summary>
    public const double PreviewDpi = 60;

    private static readonly CultureInfo Culture = Wording.Culture;
    private readonly ProjectViewModel _project;
    private readonly IDialogs _dialogs;
    private PrintPages? _pages;
    private bool _loading;
    private CancellationTokenSource? _cancel;
    private int _drawn;

    public PrintSetupViewModel(ProjectViewModel project, IDialogs dialogs, PrintSetupId? select = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(dialogs);
        _project = project;
        _dialogs = dialogs;
        Papers =
        [
            new(Strings.Paper_A4, PhysicalSize.Papers.A4),
            new(Strings.Paper_Letter, PhysicalSize.Papers.Letter),
            new(Strings.Paper_A3, PhysicalSize.Papers.A3),
            new(Strings.Paper_Sra3, PhysicalSize.Papers.Sra3),
            new(Strings.Paper_Legal, PhysicalSize.Papers.Legal),
            new(Strings.Paper_Tabloid, PhysicalSize.Papers.Tabloid),
            new(Strings.Paper_Arch, PhysicalSize.Papers.Arch),
            new(Strings.PrintSetup_CustomPaper, null, Custom: true),
            new(Strings.PrintSetup_PerCard, null),
        ];
        Orientations = [new(Strings.PrintSetup_Portrait, SheetOrientation.Portrait), new(Strings.PrintSetup_Landscape, SheetOrientation.Landscape)];
        Spacings = [new(Strings.PrintSetup_Touching, CardSpacing.Touching), new(Strings.PrintSetup_Gaps, CardSpacing.Gaps)];
        BackChoices =
        [
            new(Strings.PrintSetup_BacksNone, BackPrinting.None),
            new(Strings.PrintSetup_BacksFollowing, BackPrinting.FollowingPage),
            new(Strings.PrintSetup_BacksLong, BackPrinting.LongEdge),
            new(Strings.PrintSetup_BacksShort, BackPrinting.ShortEdge),
        ];
        _project.Document.Changed += OnDocumentChanged;
        Checks.CollectionChanged += (_, _) => OnPropertyChanged(nameof(HasChecks));
        RefreshSetups(select ?? _project.Document.Current.AllPrintSetups.First().Id);
    }

    private Project Current => _project.Document.Current;

    private Services.Editing.PrintSetupCommands Commands => _project.Session.PrintSetups;

    public ObservableCollection<PrintSetup> Setups { get; } = [];

    public IReadOnlyList<PaperChoice> Papers { get; }

    public IReadOnlyList<Labelled<SheetOrientation>> Orientations { get; }

    public IReadOnlyList<Labelled<CardSpacing>> Spacings { get; }

    public IReadOnlyList<Labelled<BackPrinting>> BackChoices { get; }

    /// <summary>The project's print profiles, after "RGB (no profile)", whose value is null.</summary>
    public ObservableCollection<Labelled<string?>> Profiles { get; } = [];

    /// <summary>Number fields a copies count can come from, after "One of each", whose value is null.</summary>
    public ObservableCollection<Labelled<FieldId?>> CopiesFields { get; } = [];

    public ObservableCollection<PrintSetChoice> Sets { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsStarting), nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand), nameof(DeleteCommand))]
    private PrintSetup? _selectedSetup;

    /// <summary>A starting setup: shown, not changed (Copy it to change it).</summary>
    public bool IsStarting => SelectedSetup?.IsStarting == true;

    public bool CanEdit => SelectedSetup is not null && !IsStarting && !IsRunning;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomPaper), nameof(HasPaper))]
    private PaperChoice? _paper;

    public bool IsCustomPaper => Paper?.Custom == true;

    /// <summary>Cards go on paper (not a page each), so margins, columns and marks apply.</summary>
    public bool HasPaper => Paper is { Size: not null } or { Custom: true };

    [ObservableProperty]
    private string _paperWidth = "";

    [ObservableProperty]
    private string _paperHeight = "";

    [ObservableProperty]
    private Labelled<SheetOrientation>? _orientation;

    [ObservableProperty]
    private string _marginTop = "";

    [ObservableProperty]
    private string _marginRight = "";

    [ObservableProperty]
    private string _marginBottom = "";

    [ObservableProperty]
    private string _marginLeft = "";

    /// <summary>Cards across; empty for as many as fit.</summary>
    [ObservableProperty]
    private string _columns = "";

    /// <summary>Cards down; empty for as many as fit.</summary>
    [ObservableProperty]
    private string _rows = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasGaps))]
    private Labelled<CardSpacing>? _spacing;

    public bool HasGaps => Spacing?.Value == CardSpacing.Gaps;

    [ObservableProperty]
    private string _gutter = "";

    /// <summary>The bleed printed around each card; empty for each template's own.</summary>
    [ObservableProperty]
    private string _bleed = "";

    [ObservableProperty]
    private bool _showMarks;

    [ObservableProperty]
    private string _markLength = "";

    [ObservableProperty]
    private string _markOffset = "";

    /// <summary>The marks' line weight, in points.</summary>
    [ObservableProperty]
    private string _markWeight = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrintsBacks))]
    private Labelled<BackPrinting>? _backs;

    public bool PrintsBacks => Backs is { Value: not BackPrinting.None };

    [ObservableProperty]
    private string _backOffsetX = "";

    [ObservableProperty]
    private string _backOffsetY = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrintsInInks))]
    private Labelled<string?>? _profile;

    /// <summary>A profile is chosen, so the PDF is in CMYK and its ink can add up to too much.</summary>
    public bool PrintsInInks => Profile?.Value is not null;

    /// <summary>Whether any card has foil, gloss or height, which a PDF doesn't hold.</summary>
    public bool HasFinishes => Evaluation.FinishUse.Any(_project.Document.Current);

    /// <summary>The most ink the shop allows, in percent; empty for no check.</summary>
    [ObservableProperty]
    private string _inkLimit = "";

    [ObservableProperty]
    private string _resolution = "";

    [ObservableProperty]
    private Labelled<FieldId?>? _copies;

    [ObservableProperty]
    private bool _slug;

    /// <summary>"Every card in the ticked sets prints." or "Only cards meeting 2 conditions print."</summary>
    [ObservableProperty]
    private string _onlyText = "";

    /// <summary>What's wrong with what was typed, or why the setup can't print; null when all is well.</summary>
    [ObservableProperty]
    private string? _problem;

    /// <summary>The sheet the preview shows, counting fronts and backs.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SheetLabel))]
    [NotifyCanExecuteChangedFor(nameof(PreviousSheetCommand), nameof(NextSheetCommand))]
    private int _sheetIndex;

    [ObservableProperty]
    private Bitmap? _preview;

    /// <summary>"9 cards a sheet · 23 cards · 3 sheets".</summary>
    [ObservableProperty]
    private string _summary = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit))]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand), nameof(CopyCommand), nameof(RenameCommand), nameof(DeleteCommand))]
    private bool _isRunning;

    [ObservableProperty]
    private int _done;

    [ObservableProperty]
    private int _total;

    /// <summary>What the last export did, once it is finished.</summary>
    [ObservableProperty]
    private string? _result;

    public int SheetCount => _pages?.Imposed.Sheets.Count ?? 0;

    /// <summary>"Sheet 2 of 3" or "Back of sheet 2 of 3".</summary>
    public string SheetLabel
    {
        get
        {
            if (_pages is null || SheetCount == 0)
            {
                return "";
            }

            var sheet = _pages.Imposed.Sheets[Math.Clamp(SheetIndex, 0, SheetCount - 1)];
            return Wording.Format(sheet.Side == SheetSide.Front ? Strings.PrintSetup_SheetFront : Strings.PrintSetup_SheetBack, sheet.Number, _pages.FrontSheets);
        }
    }

    /// <summary>A preview being drawn; tests wait for it.</summary>
    public Task Drawing { get; private set; } = Task.CompletedTask;

    /// <summary>Preflight's lines for the setup: problems first, then notes.</summary>
    public ObservableCollection<PreflightRow> Checks { get; } = [];

    /// <summary>"Checking…", "No problems found." or "3 problems".</summary>
    [ObservableProperty]
    private string _checkSummary = "";

    /// <summary>Preflight running; tests wait for it.</summary>
    public Task Checking { get; private set; } = Task.CompletedTask;

    private CancellationTokenSource? _checking;

    /// <summary>Asks the window to close, before <see cref="ShowCommand"/> shows a card in the Design tab.</summary>
    public event EventHandler? CloseRequested;

    private int Problems => Checks.Count(c => !c.IsNote);

    /// <summary>Preflight has lines to show.</summary>
    public bool HasChecks => Checks.Count > 0;

    // ---- Setups -------------------------------------------------------------------------------------------------

    partial void OnSelectedSetupChanged(PrintSetup? value)
    {
        if (!_loading)
        {
            Load();
        }
    }

    private void RefreshSetups(PrintSetupId select)
    {
        _loading = true;
        try
        {
            Setups.Clear();
            foreach (var setup in Current.AllPrintSetups)
            {
                Setups.Add(setup);
            }

            SelectedSetup = Setups.FirstOrDefault(s => s.Id == select) ?? Setups.FirstOrDefault();
        }
        finally
        {
            _loading = false;
        }

        Load();
    }

    private void OnDocumentChanged(object? sender, ChangeSet e)
    {
        // Undo, redo or an edit here: show the setups as they now are, keeping the one chosen if it's still there.
        RefreshSetups(SelectedSetup?.Id ?? Current.AllPrintSetups.First().Id);
    }

    [RelayCommand(CanExecute = nameof(CanCopy))]
    private void Copy()
    {
        if (SelectedSetup is { } from)
        {
            var id = Commands.Copy(from.Id, Strings.PrintSetup_CopyWord);
            RefreshSetups(id);
        }
    }

    private bool CanCopy => SelectedSetup is not null && !IsRunning;

    [RelayCommand(CanExecute = nameof(CanChangeName))]
    private async Task RenameAsync()
    {
        if (SelectedSetup is not { } setup)
        {
            return;
        }

        string? Check(string name) =>
            string.IsNullOrWhiteSpace(name) ? Strings.PrintSetup_NameEmpty
            : Current.AllPrintSetups.Any(s => s.Id != setup.Id && string.Equals(s.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)) ? Strings.PrintSetup_NameTaken
            : null;
        var name = await _dialogs.PromptAsync(Strings.PrintSetup_RenameTitle, Strings.PrintSetup_Name, setup.Name, Check);
        if (name is not null)
        {
            Commands.Rename(setup.Id, name.Trim());
        }
    }

    [RelayCommand(CanExecute = nameof(CanChangeName))]
    private void Delete()
    {
        if (SelectedSetup is { } setup)
        {
            var index = Setups.IndexOf(setup);
            Commands.Delete(setup.Id);
            RefreshSetups(Setups.ElementAtOrDefault(Math.Max(0, index - 1))?.Id ?? Current.AllPrintSetups.First().Id);
        }
    }

    private bool CanChangeName => SelectedSetup is not null && !IsStarting && !IsRunning;

    // ---- Settings -----------------------------------------------------------------------------------------------

    private static string Mm(Length length) => LengthText.Format(length, LengthUnit.Millimetre, Culture);

    // Shows the chosen setup's settings, and its preview.
    private void Load()
    {
        var setup = SelectedSetup;
        if (setup is null)
        {
            return;
        }

        _loading = true;
        try
        {
            Paper = setup.Paper is not { } paper ? Papers[^1]
                : Papers.FirstOrDefault(p => p.Size == paper) ?? Papers.First(p => p.Custom);
            PaperWidth = setup.Paper is { } w ? Mm(w.Width) : "";
            PaperHeight = setup.Paper is { } h ? Mm(h.Height) : "";
            Orientation = Orientations.First(o => o.Value == setup.Orientation);
            (MarginTop, MarginRight, MarginBottom, MarginLeft) = (Mm(setup.Margins.Top), Mm(setup.Margins.Right), Mm(setup.Margins.Bottom), Mm(setup.Margins.Left));
            Columns = setup.Columns?.ToString(Culture) ?? "";
            Rows = setup.Rows?.ToString(Culture) ?? "";
            Spacing = Spacings.First(s => s.Value == setup.Spacing);
            Gutter = Mm(setup.Gutter);
            Bleed = setup.Bleed is { } b ? Mm(b) : "";
            ShowMarks = setup.Marks.Show;
            MarkLength = Mm(setup.Marks.Size);
            MarkOffset = Mm(setup.Marks.Offset);
            MarkWeight = LengthText.Format(setup.Marks.Weight, LengthUnit.Point, Culture);
            Backs = BackChoices.First(c => c.Value == setup.Backs);
            BackOffsetX = Mm(setup.BackOffsetX);
            BackOffsetY = Mm(setup.BackOffsetY);
            Resolution = setup.PictureResolution.ToString(Culture);
            InkLimit = setup.InkLimit?.ToString(Culture) ?? "";
            Slug = setup.Slug;

            Profiles.Clear();
            Profiles.Add(new(Strings.PrintSetup_NoProfile, null));
            foreach (var name in _project.Session.Profiles.Names().Append(setup.Profile).OfType<string>().Distinct(StringComparer.Ordinal))
            {
                Profiles.Add(new(name, name));
            }

            Profile = Profiles.First(p => p.Value == setup.Profile);

            CopiesFields.Clear();
            CopiesFields.Add(new(Strings.PrintSetup_OneEach, null));
            foreach (var field in Current.Schema.Fields.Where(f => f.Type == FieldType.Number))
            {
                CopiesFields.Add(new(field.Name, field.Id));
            }

            Copies = CopiesFields.FirstOrDefault(c => c.Value == setup.Copies) ?? CopiesFields[0];
            OnlyText = setup.Only is { AllOf.Count: > 0 } only
                ? Wording.Format(Strings.PrintSetup_OnlySome, only.AllOf.Count == 1 ? Strings.PrintSetup_OneCondition : Wording.Format(Strings.PrintSetup_Conditions, only.AllOf.Count))
                : Strings.PrintSetup_OnlyNone;

            Sets.Clear();
            foreach (var set in Current.Sets)
            {
                Sets.Add(new PrintSetChoice(this, set) { IsChecked = setup.Sets.Contains(set.Id) });
            }

            Problem = null;
        }
        finally
        {
            _loading = false;
        }

        Redraw();
    }

    /// <summary>A set was ticked or unticked.</summary>
    internal void SetsChanged() => Apply();

    // Every setting goes through here: read what's typed, and if it all reads, change the setup.
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (!_loading && e.PropertyName is nameof(Paper) or nameof(PaperWidth) or nameof(PaperHeight) or nameof(Orientation)
            or nameof(MarginTop) or nameof(MarginRight) or nameof(MarginBottom) or nameof(MarginLeft) or nameof(Columns) or nameof(Rows)
            or nameof(Spacing) or nameof(Gutter) or nameof(Bleed) or nameof(ShowMarks) or nameof(MarkLength) or nameof(MarkOffset)
            or nameof(MarkWeight) or nameof(Backs) or nameof(BackOffsetX) or nameof(BackOffsetY) or nameof(Profile) or nameof(Resolution)
            or nameof(InkLimit) or nameof(Copies) or nameof(Slug))
        {
            Apply();
        }
    }

    private void Apply()
    {
        // While a setup's settings are being shown, the boxes being filled in aren't changes.
        if (_loading || SelectedSetup is not { } setup || !CanEdit)
        {
            return;
        }

        var changed = Read(setup, out var problem);
        Problem = problem;
        if (changed is null || changed == setup)
        {
            return;
        }

        if (!Commands.Change(changed))
        {
            Problem = Strings.PrintSetup_Invalid;
        }
    }

    // The setup as the settings now say, or null (with the problem) when something typed doesn't read.
    private PrintSetup? Read(PrintSetup setup, out string? problem)
    {
        problem = null;
        string? bad = null;
        Length Len(string text, string label, LengthUnit unit = LengthUnit.Millimetre, bool positive = false)
        {
            if (LengthText.TryParse(text, Culture, unit, out var length) && (positive ? length > Length.Zero : length >= Length.Zero))
            {
                return length;
            }

            bad ??= label;
            return Length.Zero;
        }

        int? Count(string text, string label)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                return null;
            }

            if (int.TryParse(text.Trim(), NumberStyles.Integer, Culture, out var n) && n is >= 1 and <= 99)
            {
                return n;
            }

            bad ??= label;
            return null;
        }

        Length Offset(string text, string label)
        {
            if (LengthText.TryParse(text, Culture, LengthUnit.Millimetre, out var length) && length.Abs() <= Length.Millimetre(50))
            {
                return length;
            }

            bad ??= label;
            return Length.Zero;
        }

        PhysicalSize? paper = Paper switch
        {
            { Custom: true } => new PhysicalSize(Len(PaperWidth, Strings.PrintSetup_Width, positive: true), Len(PaperHeight, Strings.PrintSetup_Height, positive: true)),
            { Size: { } size } => size,
            _ => null,
        };
        var margins = new PageMargins(Len(MarginTop, Strings.PrintSetup_Top), Len(MarginRight, Strings.PrintSetup_Right), Len(MarginBottom, Strings.PrintSetup_Bottom), Len(MarginLeft, Strings.PrintSetup_Left));
        var resolutionOk = int.TryParse(Resolution.Trim(), NumberStyles.Integer, Culture, out var resolution)
            && resolution is >= PrintSetup.MinPictureResolution and <= PrintSetup.MaxPictureResolution;
        int? ink = int.TryParse(InkLimit.Trim().TrimEnd('%').TrimEnd(), NumberStyles.Integer, Culture, out var most) ? most : null;
        var inkOk = string.IsNullOrWhiteSpace(InkLimit) || ink is >= PrintSetup.MinInkLimit and <= PrintSetup.MaxInkLimit;
        var result = setup with
        {
            Paper = paper,
            Orientation = Orientation?.Value ?? setup.Orientation,
            Margins = margins,
            Columns = Count(Columns, Strings.PrintSetup_Columns),
            Rows = Count(Rows, Strings.PrintSetup_Rows),
            Spacing = Spacing?.Value ?? setup.Spacing,
            Gutter = Len(Gutter, Strings.PrintSetup_Gutter),
            Bleed = string.IsNullOrWhiteSpace(Bleed) ? null : Len(Bleed, Strings.PrintSetup_Bleed),
            Marks = new CropMarks(ShowMarks, Len(MarkLength, Strings.PrintSetup_MarkLength), Len(MarkOffset, Strings.PrintSetup_MarkOffset), Len(MarkWeight, Strings.PrintSetup_MarkWeight, LengthUnit.Point, positive: true)),
            Backs = Backs?.Value ?? setup.Backs,
            BackOffsetX = Offset(BackOffsetX, Strings.PrintSetup_BackOffsetX),
            BackOffsetY = Offset(BackOffsetY, Strings.PrintSetup_BackOffsetY),
            Profile = Profile?.Value,
            PictureResolution = resolutionOk ? resolution : setup.PictureResolution,
            InkLimit = inkOk ? ink : setup.InkLimit,
            Sets = [.. Sets.Where(s => s.IsChecked).Select(s => s.Id)],
            Copies = Copies?.Value,
            Slug = Slug,
        };
        if (bad is not null)
        {
            problem = Wording.Format(Strings.PrintSetup_BadValue, bad);
            return null;
        }

        if (!resolutionOk)
        {
            problem = Wording.Format(Strings.PrintSetup_BadResolution, PrintSetup.MinPictureResolution, PrintSetup.MaxPictureResolution);
            return null;
        }

        if (!inkOk)
        {
            problem = Wording.Format(Strings.PrintSetup_BadInkLimit, PrintSetup.MinInkLimit, PrintSetup.MaxInkLimit);
            return null;
        }

        if (ProjectValidator.PrintSetupProblems(Current, result).Any())
        {
            problem = Strings.PrintSetup_Invalid;
            return null;
        }

        return result;
    }

    [RelayCommand(CanExecute = nameof(CanEditNow))]
    private async Task AddProfileAsync()
    {
        var file = await _dialogs.PickProfileAsync(Strings.PrintSetup_AddProfileTitle);
        if (file is null || SelectedSetup is not { } setup)
        {
            return;
        }

        AddProfileResult added;
        string? name;
        try
        {
            added = _project.Session.Profiles.Add(file, out name);
        }
        catch (IOException e)
        {
            Problem = Wording.Format(Strings.PrintSetup_ProfileFailed, e.Message);
            return;
        }

        Problem = added switch
        {
            AddProfileResult.NotAProfile => Strings.PrintSetup_NotAProfile,
            AddProfileResult.NotCmyk => Strings.PrintSetup_NotCmyk,
            AddProfileResult.NotForPrinting => Strings.PrintSetup_NotForPrinting,
            _ => null,
        };
        if (name is not null && added is AddProfileResult.Added or AddProfileResult.AlreadyThere)
        {
            Commands.Change(setup with { Profile = name });
        }
    }

    private bool CanEditNow() => CanEdit;

    /// <summary>Which cards print: the conditions a card must meet, in the Show only when window.</summary>
    [RelayCommand(CanExecute = nameof(CanEditNow))]
    private async Task ChooseOnlyAsync()
    {
        if (SelectedSetup is not { } setup)
        {
            return;
        }

        // Counted among the cards of the setup's sets, as printing them would.
        var everyCard = PrintJob.Cards(Current, setup with { Only = null, Copies = null });
        var dialog = new ShowWhenViewModel(Current, Strings.PrintSetup_OnlyTitle, setup.Only, everyCard,
            Strings.PrintSetup_OnlyIntro, Strings.PrintSetup_OnlyNone, Strings.PrintSetup_OnlyAlways, Strings.PrintSetup_OnlyMatches);
        if (await _dialogs.ShowWhenAsync(dialog) && dialog.Result != setup.Only && Current.FindPrintSetup(setup.Id) is { } now)
        {
            if (!Commands.Change(now with { Only = dialog.Result }))
            {
                Problem = Strings.PrintSetup_Invalid;
            }
        }
    }

    // ---- Preview ------------------------------------------------------------------------------------------------

    // Lays the setup's cards out again and draws the sheet showing.
    private void Redraw()
    {
        _pages?.Dispose();
        _pages = SelectedSetup is { } setup ? new PrintPages(_project, setup) : null;
        Summary = Describe(_pages);
        OnPropertyChanged(nameof(SheetCount));
        var index = Math.Clamp(SheetIndex, 0, Math.Max(0, SheetCount - 1));
        if (index != SheetIndex)
        {
            SheetIndex = index;
        }
        else
        {
            DrawSheet();
        }

        OnPropertyChanged(nameof(SheetLabel));
        PreviousSheetCommand.NotifyCanExecuteChanged();
        NextSheetCommand.NotifyCanExecuteChanged();
        Check();
    }

    // Preflight for the setup as it now is; a change while it runs starts it again.
    private void Check()
    {
        _checking?.Cancel();
        _checking?.Dispose();
        _checking = null;
        Checks.Clear();
        if (_pages is not { } pages)
        {
            CheckSummary = "";
            return;
        }

        _checking = new CancellationTokenSource();
        CheckSummary = Strings.Preflight_Checking;
        Checking = CheckAsync(pages, _checking.Token);
    }

    private async Task CheckAsync(PrintPages pages, CancellationToken cancel)
    {
        IReadOnlyList<PreflightItem> items;
        try
        {
            items = await Preflight.RunAsync(_project, pages, cancel: cancel);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cancel.IsCancellationRequested || pages != _pages)
        {
            return;
        }

        foreach (var item in items)
        {
            Checks.Add(new PreflightRow(item, Describe(item)));
        }

        var problems = Problems;
        CheckSummary = problems == 0 ? Strings.Preflight_None : ProblemCount(problems);
    }

    private static string ProblemCount(int count) => count == 1 ? Strings.Preflight_OneProblem : Wording.Format(Strings.Preflight_Problems, count);

    private string Describe(PreflightItem item)
    {
        var template = item.Template is { } t ? Current.FindTemplate(t)?.Name ?? "" : "";
        var where = Wording.Format(item.Back ? Strings.Preflight_WhereBack : Strings.Preflight_Where, template, item.Name);
        var on = item.Kind is PreflightKind.Overset or PreflightKind.UnknownSymbol or PreflightKind.ArtMissing or PreflightKind.ArtLowResolution && item.Card is { } card
            ? _project.CardLabel(card)
            : Wording.Cards(item.Cards);
        var ppi = Math.Floor(item.Ppi).ToString(Culture);
        var wanted = (SelectedSetup?.PictureResolution ?? 0).ToString(Culture);
        return item.Kind switch
        {
            PreflightKind.FontMissing => Wording.Format(Strings.Preflight_FontMissing, where, on),
            PreflightKind.Overset => Wording.Format(Strings.Preflight_Overset, where, on),
            PreflightKind.UnknownSymbol => Wording.Format(Strings.Preflight_UnknownSymbol, where, on),
            PreflightKind.PictureMissing => Wording.Format(Strings.Preflight_PictureMissing, where, on),
            PreflightKind.ArtMissing => Wording.Format(Strings.Preflight_ArtMissing, where, on),
            PreflightKind.PictureLowResolution => Wording.Format(Strings.Preflight_PictureLowResolution, where, on, ppi, wanted),
            PreflightKind.ArtLowResolution => Wording.Format(Strings.Preflight_ArtLowResolution, where, on, ppi, wanted),
            PreflightKind.TextOutsideSafeArea => Wording.Format(Strings.Preflight_TextOutsideSafeArea, where, on),
            PreflightKind.ArtEndsNearTrim => Wording.Format(Strings.Preflight_ArtEndsNearTrim, where, on),
            PreflightKind.TooMuchInk => Wording.Format(Strings.Preflight_TooMuchInk, where, on, Math.Round(item.Ink), SelectedSetup?.InkLimit ?? 0),
            PreflightKind.OutlineTooThin => Wording.Format(Strings.Preflight_OutlineTooThin, where, on),
            PreflightKind.BlendsInInk => Wording.Format(item.Cards == 1 ? Strings.Preflight_BlendsInInkOne : Strings.Preflight_BlendsInInk, item.Name, item.Cards),
            PreflightKind.PicturesConverted => Wording.Format(Strings.Preflight_PicturesConverted, item.Name),
            PreflightKind.LookLowResolution => Wording.Format(Strings.Preflight_LookLowResolution, where, on, ppi, wanted),
            PreflightKind.LookSlow => Wording.Format(Strings.Preflight_LookSlow, where, Duration(item.Time), Wording.Format(item.Cards == 1 ? Strings.Preflight_LookOnce : Strings.Preflight_LookTimes, item.Cards)),
            _ => item.Kind.ToString(),
        };
    }

    // "about 40 seconds", "about 3 minutes": how long a slow look takes, rounded as a person would say it.
    private static string Duration(TimeSpan time) => time.TotalSeconds < 90
        ? Wording.Format(Strings.Preflight_Seconds, Math.Round(time.TotalSeconds / 5) * 5)
        : Wording.Format(Strings.Preflight_Minutes, Math.Round(time.TotalMinutes));

    /// <summary>Closes the window and shows the line's card, template side and layer in the Design tab.</summary>
    [RelayCommand]
    private void Show(PreflightRow row)
    {
        if (row.Item is { Card: { } card, Front: { } front })
        {
            CloseRequested?.Invoke(this, EventArgs.Empty);
            _project.ShowInDesign(card, front, row.Item.Back, row.Item.Layer);
        }
    }

    partial void OnSheetIndexChanged(int value) => DrawSheet();

    private void DrawSheet()
    {
        var drawn = ++_drawn;
        if (_pages is not { } pages || SheetCount == 0)
        {
            Preview = null;
            return;
        }

        var sheet = pages.Imposed.Sheets[Math.Clamp(SheetIndex, 0, SheetCount - 1)];
        Drawing = DrawAsync(pages, sheet, drawn);
    }

    private async Task DrawAsync(PrintPages pages, Sheet sheet, int drawn)
    {
        var slug = PrintPages.Slug(sheet, SlugText(sheet, pages.FrontSheets));
        using var sources = await pages.SourcesAsync(sheet, PreviewDpi, slug);
        if (drawn != _drawn || pages != _pages)
        {
            return; // a newer preview is on its way
        }

        var bitmap = await Task.Run(() =>
        {
            using var image = SheetRenderer.Render(sheet, c => pages.Drawing(c, sheet.Side), sources.Sources, PreviewDpi, slug);
            using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            using var stream = data.AsStream();
            return new Bitmap(stream);
        });
        if (drawn == _drawn)
        {
            var old = Preview;
            Preview = bitmap;
            old?.Dispose();
        }
        else
        {
            bitmap.Dispose();
        }
    }

    private string SlugText(Sheet sheet, int sheets) => Wording.Format(
        Strings.PrintSetup_SlugText, Current.Name, SelectedSetup?.Name, sheet.Number, sheets, DateTime.Now.ToString("d", Culture));

    private string Describe(PrintPages? pages)
    {
        if (pages is null)
        {
            return "";
        }

        var lines = new List<string>();
        if (pages.CardCount == 0)
        {
            lines.Add(Strings.PrintSetup_NoCards);
        }
        else if (pages.Imposed.Problems.Contains(ImpositionProblem.CardTooBig))
        {
            lines.Add(Strings.PrintSetup_TooBig);
        }
        else
        {
            var perSheet = pages.Setup.Sheet is null ? Strings.PrintSetup_OnePerPage : Wording.Format(Strings.PrintSetup_PerSheet, Wording.Cards(pages.Imposed.PerSheet));
            lines.Add(Wording.Format(Strings.PrintSetup_Summary, perSheet, Wording.Cards(pages.CardCount), Sheets(pages.Imposed.Sheets.Count)));
        }

        if (pages.Imposed.Problems.Contains(ImpositionProblem.FewerThanAsked))
        {
            lines.Add(Strings.PrintSetup_FewerThanAsked);
        }

        if (pages.NoTemplate.Count > 0)
        {
            lines.Add(Wording.Format(Strings.PrintSetup_NoTemplate, Wording.Cards(pages.NoTemplate.Count)));
        }

        if (pages.Setup.Profile is { } profile && _project.Session.Profiles.Load(profile) is null)
        {
            lines.Add(Wording.Format(Strings.PrintSetup_ProfileMissing, profile));
        }

        return string.Join("\n", lines);
    }

    private static string Sheets(int count) => count == 1 ? Strings.PrintSetup_OneSheet : Wording.Format(Strings.PrintSetup_Sheets, count);

    [RelayCommand(CanExecute = nameof(CanGoBack))]
    private void PreviousSheet() => SheetIndex--;

    private bool CanGoBack => SheetIndex > 0;

    [RelayCommand(CanExecute = nameof(CanGoOn))]
    private void NextSheet() => SheetIndex++;

    private bool CanGoOn => SheetIndex < SheetCount - 1;

    // ---- Export -------------------------------------------------------------------------------------------------

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (SelectedSetup is not { } setup || !await GoOnDespiteProblemsAsync())
        {
            return;
        }

        var suggested = ExportNames.Safe($"{Current.Name} – {setup.Name}") + ".pdf";
        if (await _dialogs.PickPdfToSaveAsync(Strings.PrintSetup_SaveTitle, suggested) is { } path)
        {
            await WriteAsync(setup, path, SlugText, null);
        }
    }

    /// <summary>
    /// Playtest build (step 8): a snapshot named for the build, so History keeps exactly what was printed, and the PDF
    /// with the build's name in the slug line.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task PlaytestBuildAsync()
    {
        if (SelectedSetup is not { } setup || !await GoOnDespiteProblemsAsync())
        {
            return;
        }

        var snapshots = _project.Session.Snapshots;
        var prefix = Strings.Playtest_Suggested.Split("{0}")[0];
        var earlier = await Task.Run(() => snapshots.List().Count(s => s.Message.StartsWith(prefix, StringComparison.CurrentCulture)));
        var name = await _dialogs.PromptAsync(Strings.Playtest_Title, Strings.Playtest_Label, Wording.Format(Strings.Playtest_Suggested, earlier + 1),
            n => string.IsNullOrWhiteSpace(n) ? Strings.Name_Empty : null);
        if (name is null)
        {
            return;
        }

        name = name.Trim();
        string snapshot;
        try
        {
            snapshot = await _project.Session.TakeSnapshotAsync(name) == SnapshotResult.Taken
                ? Wording.Format(Strings.Playtest_SnapshotTaken, name)
                : Strings.Playtest_NothingNew;
        }
        catch (Exception e) when (e is SnapshotException or IOException or UnauthorizedAccessException)
        {
            Problem = Wording.Format(Strings.Error_SnapshotFailed, e.Message);
            return;
        }

        var suggested = ExportNames.Safe($"{Current.Name} – {name}") + ".pdf";
        if (await _dialogs.PickPdfToSaveAsync(Strings.PrintSetup_SaveTitle, suggested) is { } path)
        {
            await WriteAsync(setup, path, (sheet, sheets) => Wording.Format(
                Strings.Playtest_SlugText, Current.Name, name, sheet.Number, sheets, DateTime.Now.ToString("d", Culture)), snapshot);
        }
        else
        {
            Result = snapshot;
        }
    }

    // Preflight's problems first: export goes on only if the person says so.
    private async Task<bool> GoOnDespiteProblemsAsync()
    {
        await Checking;
        if (Problems is > 0 and var problems)
        {
            var answer = await _dialogs.ChooseAsync(Strings.Preflight_ExportTitle, Wording.Format(Strings.Preflight_ExportMessage, ProblemCount(problems)),
                [new DialogOption(Strings.Preflight_ExportAnyway), new DialogOption(Strings.Button_Cancel, IsDefault: true)]);
            return answer == 0;
        }

        return true;
    }

    private async Task WriteAsync(PrintSetup setup, string path, Func<Sheet, int, string> slugText, string? firstLine)
    {
        Result = null;
        Problem = null;
        Done = 0;
        Total = _pages?.Imposed.Sheets.Count ?? 0;
        IsRunning = true;
        _cancel = new CancellationTokenSource();
        try
        {
            var result = await PdfExporter.ExportAsync(_project, setup, path, slugText, new Progress<int>(n => Done = n), _cancel.Token);
            if (result.ProfileMissing)
            {
                Problem = Wording.Format(Strings.PrintSetup_ProfileMissing, setup.Profile);
            }
            else if (result.Sheets == 0)
            {
                Problem = Strings.PrintSetup_NothingToPrint;
            }
            else
            {
                Result = firstLine is null ? DescribeExport(result, path) : firstLine + "\n" + DescribeExport(result, path);
            }
        }
        catch (OperationCanceledException)
        {
            Result = Strings.Export_Cancelled;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Problem = Wording.Format(Strings.Export_Failed, e.Message);
        }
        finally
        {
            IsRunning = false;
            _cancel.Dispose();
            _cancel = null;
        }
    }

    private bool CanExport => SelectedSetup is not null && !IsRunning;

    [RelayCommand]
    private void Cancel() => _cancel?.Cancel();

    private string DescribeExport(PdfResult result, string path)
    {
        var lines = new List<string> { Wording.Format(Strings.PrintSetup_Done, Path.GetFileName(path), Wording.Cards(result.Cards), Sheets(result.Sheets)) };
        if (result.NoTemplate.Count > 0)
        {
            lines.Add(Wording.Format(Strings.PrintSetup_NoTemplate, Wording.Cards(result.NoTemplate.Count)));
        }

        if (result.MissingPictures.Count > 0)
        {
            lines.Add(Wording.Format(Strings.Export_MissingPictures, Wording.List(result.MissingPictures.Select(_project.CardLabel))));
        }

        if (result.FontsMissing.Count > 0)
        {
            lines.Add(Wording.Format(Strings.Export_FontsMissing, Wording.List(result.FontsMissing.Select(_project.CardLabel))));
        }

        if (result.UnknownSymbols.Count > 0)
        {
            lines.Add(Wording.Format(Strings.Export_UnknownSymbols, Wording.List(result.UnknownSymbols.Select(_project.CardLabel))));
        }

        return string.Join("\n", lines);
    }

    public void Dispose()
    {
        _checking?.Cancel();
        _checking?.Dispose();
        _checking = null;
        _cancel?.Cancel();
        _project.Document.Changed -= OnDocumentChanged;
        _drawn++; // a preview still being drawn isn't wanted any more
        _pages?.Dispose();
        _pages = null;
        Preview?.Dispose();
    }
}
