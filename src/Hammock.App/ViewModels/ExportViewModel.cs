using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Conversion;
using Hammock.Services.Export;

namespace Hammock.App.ViewModels;

/// <summary>
/// Export set as PNG (step 9): every card of the selected set as a PNG file at a chosen resolution, with or without
/// bleed, named from its fields. Says what it wrote, and names the cards drawn with a placeholder or a missing font.
/// </summary>
internal sealed partial class ExportViewModel : ObservableObject, IDisposable
{
    private readonly ProjectViewModel _project;
    private readonly IDialogs _dialogs;
    private CancellationTokenSource? _cancel;

    public ExportViewModel(ProjectViewModel project, IDialogs dialogs)
    {
        _project = project;
        _dialogs = dialogs;
        var name = project.Document.Current.Schema.Fields.FirstOrDefault(f => f.Type == FieldType.Text);
        _pattern = name is null ? "" : $"{{{name.Name}}}";
        Total = Cards.Count;
    }

    public string Title => Wording.Format(Strings.Export_Title, _project.SelectedSet?.Name ?? "");

    private List<Card> Cards
    {
        get
        {
            var set = _project.SelectedSet?.Id;
            return [.. _project.Document.Current.Cards.Values.Where(c => c.Set == set)];
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private string? _folder;

    /// <summary>Pixels per inch, as typed.</summary>
    [ObservableProperty]
    private string _dpi = "300";

    [ObservableProperty]
    private bool _withBleed = true;

    /// <summary>Whether cards with a back (decision X) get a second picture of it, named after the front with " back".</summary>
    [ObservableProperty]
    private bool _withBacks;

    /// <summary>Whether any of the set's cards has a back to export.</summary>
    public bool HasBacks
    {
        get
        {
            var project = _project.Document.Current;
            return Cards.Any(c => project.FindSet(c.Set)?.TemplateFor(c) is { } id && project.FindTemplate(id)?.Back is not null);
        }
    }

    /// <summary>Whether the pictures show foil, gloss and height as the screen does. Off, they are the ink alone, for printing.</summary>
    [ObservableProperty]
    private bool _showsFinishes;

    /// <summary>Whether any of the project's cards has foil, gloss or height to show.</summary>
    public bool HasFinishes => Evaluation.FinishUse.Any(_project.Document.Current);

    /// <summary>File names, typed like a text frame's words: <c>{Name}</c>, <c>{Set} – {Name}</c>.</summary>
    [ObservableProperty]
    private string _pattern;

    [ObservableProperty]
    private string? _problem;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private bool _isRunning;

    [ObservableProperty]
    private int _done;

    [ObservableProperty]
    private int _total;

    /// <summary>What the last export did, once it is finished.</summary>
    [ObservableProperty]
    private string? _result;

    /// <summary>What the pixel size of a card will be, e.g. "744 × 1039 px".</summary>
    public string SizeText
    {
        get
        {
            if (!TryDpi(out var dpi))
            {
                return "";
            }

            // Sideways templates make pictures of another size than the rest.
            var project = _project.Document.Current;
            var sizes = Cards.Select(c => project.FindSet(c.Set)?.TemplateFor(c)).Distinct()
                .Select(id => id is { } t ? project.FindTemplate(t) : null).OfType<Template>()
                .Select(template =>
                {
                    var bleed = WithBleed ? template.Bleed.Inches * 2 : 0;
                    int Pixels(double inches) => (int)Math.Ceiling(((inches + bleed) * dpi) - 1e-9);
                    return Wording.Format(Strings.Export_PixelSize, Pixels(template.Size.Width.Inches), Pixels(template.Size.Height.Inches));
                }).Distinct().ToList();
            return sizes.Count == 0 ? "" : Wording.Format(Strings.Export_Size, string.Join(Strings.Templates_Or, sizes));
        }
    }

    partial void OnDpiChanged(string value) => OnPropertyChanged(nameof(SizeText));

    partial void OnWithBleedChanged(bool value) => OnPropertyChanged(nameof(SizeText));

    private bool CanExport => !IsRunning && !string.IsNullOrWhiteSpace(Folder);

    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        if (await _dialogs.PickExportFolderAsync(Strings.Export_ChooseFolder) is { } folder)
        {
            Folder = folder;
        }
    }

    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        Problem = null;
        Result = null;
        if (!TryDpi(out var dpi))
        {
            Problem = Strings.Export_BadDpi;
            return;
        }

        var reading = TextContent.Parse(Pattern.Trim(), _project.Document.Current.Schema);
        if (!reading.Succeeded)
        {
            Problem = reading.Problem == TextContentProblem.UnknownField ? Wording.Format(Strings.Text_UnknownField, reading.Field) : Strings.Text_Unclosed;
            return;
        }

        var cards = Cards;
        var names = ExportNames.For(cards, reading.Parts, ProjectViewModel.ArtNames, ".png");
        Total = cards.Count;
        Done = 0;
        IsRunning = true;
        _cancel = new CancellationTokenSource();
        try
        {
            var result = await SetExporter.ExportAsync(_project, cards, names, new ExportOptions(Folder!, dpi, WithBleed, WithBacks && HasBacks) { ShowsFinishes = ShowsFinishes && HasFinishes }, new Progress<int>(n => Done = n), _cancel.Token);
            Result = Describe(result);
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

    [RelayCommand]
    private void Cancel() => _cancel?.Cancel();

    public void Dispose() => _cancel?.Cancel();

    private bool TryDpi(out double dpi) =>
        double.TryParse(Dpi.Trim(), NumberStyles.Number, Wording.Culture, out dpi) && dpi is >= 36 and <= 2400;

    private string Describe(ExportResult result)
    {
        var lines = new List<string> { Wording.Format(Strings.Export_Done, Wording.Cards(result.Written), Folder) };
        if (result.NoTemplate.Count > 0)
        {
            lines.Add(Wording.Format(Strings.Export_NoTemplate, Wording.Cards(result.NoTemplate.Count)));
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
}
