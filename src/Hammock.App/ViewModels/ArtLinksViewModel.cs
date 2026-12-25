using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Evaluation;
using Hammock.Imaging;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Conversion;
using Hammock.Model.Editing;
using Hammock.Services.Art;

namespace Hammock.App.ViewModels;

/// <summary>One card in the Card art window: its art file, state and effective resolution.</summary>
internal sealed record ArtRow(CardId Card, string Label, string File, ArtStatus Status, string Detail, string Resolution, bool IsLowResolution, bool LinkedByHand, bool PlacedByHand)
{
    public string StatusText => ArtText.Of(Status);

    public bool IsProblem => Status is ArtStatus.Missing or ArtStatus.NoArt || IsLowResolution;

    public bool IsMissing => Status == ArtStatus.Missing;

    public bool IsChanged => Status == ArtStatus.Changed;
}

/// <summary>
/// The Card art window (the links panel of decision E): the art folder and the file name pattern, and every card's
/// art: found, changed since last seen, missing, or not linked yet, with its effective resolution. Cards can be
/// linked by hand, found by name again, or have their placement reset; changed art can be taken as seen.
/// The states are worked out in the background and again whenever the project or the art changes.
/// </summary>
internal sealed partial class ArtLinksViewModel : ObservableObject, IDisposable
{
    private readonly ProjectViewModel _project;
    private readonly IDialogs _dialogs;
    private List<ArtRow> _all = [];
    private int _loading;

    public ArtLinksViewModel(ProjectViewModel project, IDialogs dialogs)
    {
        _project = project;
        _dialogs = dialogs;
        _project.Document.Changed += OnDocumentChanged;
        _project.ArtFilesChanged += OnArtFilesChanged;
        ShowSource();
    }

    private Project Current => _project.Document.Current;

    /// <summary>The art folder, or a note that none is chosen.</summary>
    [ObservableProperty]
    private string _folder = "";

    [ObservableProperty]
    private bool _hasFolder;

    /// <summary>The file name pattern as typed: fixed words with fields in braces, e.g. <c>{CardArt}.png</c>.</summary>
    [ObservableProperty]
    private string _pattern = "";

    /// <summary>Why the typed pattern can't be used; null when it can.</summary>
    [ObservableProperty]
    private string? _patternProblem;

    public ObservableCollection<ArtRow> Rows { get; } = [];

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LinkByHandCommand), nameof(UsePatternCommand), nameof(ResetPlacementCommand))]
    private ArtRow? _selected;

    /// <summary>Show only cards whose art is missing, not linked, or too low in resolution.</summary>
    [ObservableProperty]
    private bool _onlyProblems;

    /// <summary>The counts: "120 found · 3 changed · 2 missing · 5 without art".</summary>
    [ObservableProperty]
    private string _summary = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AcceptChangesCommand))]
    private bool _hasChanges;

    [ObservableProperty]
    private bool _isLoading;

    partial void OnOnlyProblemsChanged(bool value) => ShowRows();

    /// <summary>Works out every card's art state, off the UI thread.</summary>
    public async Task LoadAsync()
    {
        var loading = ++_loading;
        IsLoading = true;
        var project = Current;
        var seen = _project.Session.ArtSeen;
        var labels = project.Cards.Values.ToDictionary(c => c.Id, _project.CardLabel);
        var rows = await Task.Run(() => Check(project, seen, labels));
        if (loading != _loading)
        {
            return;
        }

        _all = rows;
        IsLoading = false;
        ShowRows();
    }

    private static List<ArtRow> Check(Project project, ArtSeen seen, Dictionary<CardId, string> labels)
    {
        var rows = new List<ArtRow>();
        var info = new Dictionary<string, PictureInfo?>(StringComparer.Ordinal);
        foreach (var set in project.Sets)
        {
            foreach (var card in project.CardsIn(set.Id))
            {
                var status = ArtReport.Check(project.Art, card, ProjectViewModel.ArtNames, seen);
                var location = status.Location;
                var (resolution, low) = ("", false);
                if (location.Path is { } path)
                {
                    if (!info.TryGetValue(path, out var picture))
                    {
                        picture = Inspect(path);
                        info[path] = picture;
                    }

                    if (picture is not null && CardEvaluator.Evaluate(project, card, ProjectViewModel.ArtNames)?.Arts() is [var placed, ..])
                    {
                        var ppi = ArtResolution.Effective(placed, picture.PixelWidth, picture.PixelHeight, picture.PixelsPerInch);
                        (resolution, low) = (ArtText.Ppi(ppi), placed.Art.Scaling == PictureScaling.Smooth && ArtResolution.IsLow(ppi));
                    }
                }

                rows.Add(new ArtRow(
                    card.Id,
                    labels.GetValueOrDefault(card.Id, ""),
                    location.Name ?? "",
                    status.Status,
                    ArtText.Status(location, project.Schema),
                    resolution,
                    low,
                    card.Art?.File is not null,
                    card.Art?.Crop is not null));
            }
        }

        seen.Save();
        return rows;
    }

    private static PictureInfo? Inspect(string path)
    {
        try
        {
            return PictureFiles.Inspect(path);
        }
        catch (UnreadablePictureException)
        {
            return null;
        }
    }

    private void ShowRows()
    {
        var keep = Selected?.Card;
        Rows.Clear();
        foreach (var row in _all.Where(r => !OnlyProblems || r.IsProblem))
        {
            Rows.Add(row);
        }

        Selected = Rows.FirstOrDefault(r => r.Card == keep);
        var counts = _all.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count());
        Summary = Wording.Format(Strings.Art_Summary,
            counts.GetValueOrDefault(ArtStatus.Found), counts.GetValueOrDefault(ArtStatus.Changed),
            counts.GetValueOrDefault(ArtStatus.Missing), counts.GetValueOrDefault(ArtStatus.NoArt));
        HasChanges = counts.GetValueOrDefault(ArtStatus.Changed) > 0;
    }

    private void ShowSource()
    {
        var art = Current.Art;
        HasFolder = art.Folder is not null;
        Folder = art.Folder ?? Strings.Art_NoFolderChosen;
        Pattern = TextContent.Format(art.Pattern, Current.Schema);
        PatternProblem = null;
    }

    private void OnDocumentChanged(object? sender, ChangeSet changes)
    {
        if (changes.ArtSourceChanged || !changes.Fields.IsEmpty)
        {
            ShowSource();
        }

        _ = LoadAsync();
    }

    private void OnArtFilesChanged(object? sender, EventArgs e) => _ = LoadAsync();

    // --- The folder and the pattern ---

    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        if (await _dialogs.PickArtFolderAsync(Strings.Art_ChooseFolderTitle) is { } folder)
        {
            _project.Try(() => _project.Session.Art.SetFolder(folder));
        }
    }

    /// <summary>Applies the typed pattern. A pattern naming a field that doesn't exist, or a brace left open, is refused with the reason.</summary>
    public void CommitPattern()
    {
        var reading = TextContent.Parse(Pattern.Trim(), Current.Schema);
        if (!reading.Succeeded)
        {
            PatternProblem = reading.Problem == TextContentProblem.UnknownField
                ? Wording.Format(Strings.Text_UnknownField, reading.Field)
                : Strings.Text_Unclosed;
            return;
        }

        PatternProblem = null;
        _project.Try(() => _project.Session.Art.SetPattern(reading.Parts));
    }

    // --- The selected card ---

    private bool HasSelection => Selected is not null;

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private async Task LinkByHandAsync()
    {
        if (Selected is { } row && await _dialogs.PickArtFileAsync(Wording.Format(Strings.Art_LinkCardTitle, row.Label)) is { } file)
        {
            _project.Try(() => _project.Session.Art.LinkByHand([row.Card], file));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void UsePattern()
    {
        if (Selected is { } row)
        {
            _project.Try(() => _project.Session.Art.UsePattern([row.Card]));
        }
    }

    [RelayCommand(CanExecute = nameof(HasSelection))]
    private void ResetPlacement()
    {
        if (Selected is { } row)
        {
            _project.Try(() => _project.Session.Art.ResetPlacement([row.Card]));
        }
    }

    /// <summary>Takes every changed art file as seen: Hammock already draws the new art; this clears the flag.</summary>
    [RelayCommand(CanExecute = nameof(HasChanges))]
    private async Task AcceptChangesAsync()
    {
        var current = Current;
        var paths = _all.Where(r => r.IsChanged && current.Cards.TryGetValue(r.Card, out _))
            .Select(r => _project.LocateArt(current.Cards[r.Card]).Path).OfType<string>().ToList();
        var seen = _project.Session.ArtSeen;
        await Task.Run(() =>
        {
            seen.Accept(paths);
            seen.Save();
        });
        await LoadAsync();
    }

    public void Dispose()
    {
        _project.Document.Changed -= OnDocumentChanged;
        _project.ArtFilesChanged -= OnArtFilesChanged;
    }
}
