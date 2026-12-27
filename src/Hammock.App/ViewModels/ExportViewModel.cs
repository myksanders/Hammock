using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Model;

namespace Hammock.App.ViewModels;

/// <summary>
/// Export set as PNG (step 9): every card of the selected set as a PNG file at a chosen resolution, with or without
/// bleed, named from its fields.
/// </summary>
internal sealed partial class ExportViewModel : CardFilesViewModel
{
    public ExportViewModel(ProjectViewModel project, IDialogs dialogs)
        : base(project, dialogs, "300") => Total = Cards.Count;

    public string Title => Wording.Format(Strings.Export_Title, Project.SelectedSet?.Name ?? "");

    protected override IReadOnlyList<Card> Cards => CardsOfTheSet;

    protected override string Extension => ".png";

    protected override string FolderQuestion => Strings.Export_ChooseFolder;

    protected override bool HasBleed => WithBleed;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SizeText))]
    private bool _withBleed = true;

    /// <summary>Whether cards with a back (decision X) get a second picture of it, named after the front with " back".</summary>
    [ObservableProperty]
    private bool _withBacks;

    /// <summary>Whether the pictures show foil, gloss and height as the screen does. Off, they are the ink alone, for printing.</summary>
    [ObservableProperty]
    private bool _showsFinishes;

    /// <summary>Whether any of the project's cards has foil, gloss or height to show.</summary>
    public bool HasFinishes => Evaluation.FinishUse.Any(Project.Document.Current);

    protected override Task<ExportResult> WriteAsync(string folder, double dpi, IReadOnlyList<Card> cards, IReadOnlyList<string> names, IProgress<int> progress, CancellationToken cancel) =>
        SetExporter.ExportAsync(Project, cards, names, new ExportOptions(folder, dpi, WithBleed, WithBacks && HasBacks) { ShowsFinishes = ShowsFinishes && HasFinishes }, progress, cancel);
}
