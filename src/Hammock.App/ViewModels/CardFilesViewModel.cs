using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Templates;
using Hammock.Services.Export;

namespace Hammock.App.ViewModels;

/// <summary>
/// What the windows that write cards as files share: the folder, the resolution, names from the cards' fields, and how far it is.
/// Says what it wrote, and names the cards drawn with a placeholder or a missing font.
/// </summary>
internal abstract partial class CardFilesViewModel : ObservableObject, IDisposable
{
    private readonly IDialogs _dialogs;
    private CancellationTokenSource? _cancel;

    protected CardFilesViewModel(ProjectViewModel project, IDialogs dialogs, string dpi)
    {
        Project = project;
        _dialogs = dialogs;
        _dpi = dpi;
        var name = project.Document.Current.Schema.Fields.FirstOrDefault(f => f.Type == FieldType.Text);
        _pattern = name is null ? "" : $"{{{name.Name}}}";
    }

    protected ProjectViewModel Project { get; }

    /// <summary>The cards that will be written.</summary>
    protected abstract IReadOnlyList<Card> Cards { get; }

    /// <summary>What the names end in, so two never become the same file.</summary>
    protected abstract string Extension { get; }

    /// <summary>What to ask for the folder with.</summary>
    protected abstract string FolderQuestion { get; }

    /// <summary>Whether the pictures have the bleed round them.</summary>
    protected virtual bool HasBleed => false;

    /// <summary>The highest resolution that can be asked for.</summary>
    protected virtual int MostDpi => 2400;

    protected abstract Task<ExportResult> WriteAsync(string folder, double dpi, IReadOnlyList<Card> cards, IReadOnlyList<string> names, IProgress<int> progress, CancellationToken cancel);

    /// <summary>What else is typed wrong, in words, or null when it can start.</summary>
    protected virtual string? Check() => null;

    protected virtual bool CanStart => true;

    protected IReadOnlyList<Card> CardsOfTheSet
    {
        get
        {
            var set = Project.SelectedSet?.Id;
            return [.. Project.Document.Current.Cards.Values.Where(c => c.Set == set)];
        }
    }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private string? _folder;

    /// <summary>Pixels per inch, as typed.</summary>
    [ObservableProperty]
    private string _dpi;

    /// <summary>Whether any of the cards has a back to export.</summary>
    public bool HasBacks
    {
        get
        {
            var project = Project.Document.Current;
            return Cards.Any(c => project.FindSet(c.Set)?.TemplateFor(c) is { } id && project.FindTemplate(id)?.Back is not null);
        }
    }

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
            var project = Project.Document.Current;
            var sizes = Cards.Select(c => project.FindSet(c.Set)?.TemplateFor(c)).Distinct()
                .Select(id => id is { } t ? project.FindTemplate(t) : null).OfType<Template>()
                .Select(template =>
                {
                    var bleed = HasBleed ? template.Bleed.Inches * 2 : 0;
                    int Pixels(double inches) => (int)Math.Ceiling(((inches + bleed) * dpi) - 1e-9);
                    return Wording.Format(Strings.Export_PixelSize, Pixels(template.Size.Width.Inches), Pixels(template.Size.Height.Inches));
                }).Distinct().ToList();
            return sizes.Count == 0 ? "" : Wording.Format(Strings.Export_Size, string.Join(Strings.Templates_Or, sizes));
        }
    }

    partial void OnDpiChanged(string value) => OnPropertyChanged(nameof(SizeText));

    private bool CanExport => !IsRunning && !string.IsNullOrWhiteSpace(Folder) && CanStart;

    [RelayCommand]
    private async Task ChooseFolderAsync()
    {
        if (await _dialogs.PickExportFolderAsync(FolderQuestion) is { } folder)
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
            Problem = Wording.Format(Strings.Export_BadDpi, MostDpi);
            return;
        }

        var reading = TextContent.Parse(Pattern.Trim(), Project.Document.Current.Schema);
        if (!reading.Succeeded)
        {
            Problem = reading.Problem == TextContentProblem.UnknownField ? Wording.Format(Strings.Text_UnknownField, reading.Field) : Strings.Text_Unclosed;
            return;
        }

        if (Check() is { } wrong)
        {
            Problem = wrong;
            return;
        }

        var cards = Cards;
        var names = ExportNames.For(cards, reading.Parts, ProjectViewModel.ArtNames, Extension);
        Total = cards.Count;
        Done = 0;
        IsRunning = true;
        _cancel = new CancellationTokenSource();
        try
        {
            Result = Describe(await WriteAsync(Folder!, dpi, cards, names, new Progress<int>(n => Done = n), _cancel.Token));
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

    public void Dispose()
    {
        _cancel?.Cancel();
        GC.SuppressFinalize(this);
    }

    private bool TryDpi(out double dpi) =>
        double.TryParse(Dpi.Trim(), NumberStyles.Number, Wording.Culture, out dpi) && dpi >= 36 && dpi <= MostDpi;

    private string Describe(ExportResult result)
    {
        var lines = new List<string> { Wording.Format(Strings.Export_Done, Wording.Cards(result.Written), Folder) };
        if (result.NoTemplate.Count > 0)
        {
            lines.Add(Wording.Format(Strings.Export_NoTemplate, Wording.Cards(result.NoTemplate.Count)));
        }

        if (result.MissingPictures.Count > 0)
        {
            lines.Add(Wording.Format(Strings.Export_MissingPictures, Wording.List(result.MissingPictures.Select(Project.CardLabel))));
        }

        if (result.FontsMissing.Count > 0)
        {
            lines.Add(Wording.Format(Strings.Export_FontsMissing, Wording.List(result.FontsMissing.Select(Project.CardLabel))));
        }

        if (result.UnknownSymbols.Count > 0)
        {
            lines.Add(Wording.Format(Strings.Export_UnknownSymbols, Wording.List(result.UnknownSymbols.Select(Project.CardLabel))));
        }

        return string.Join("\n", lines);
    }
}
