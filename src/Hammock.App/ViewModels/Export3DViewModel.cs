using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;

namespace Hammock.App.ViewModels;

/// <summary>
/// Export for 3D (ADR 0063): the selected cards, or the whole set, as objects and as maps for a 3D program. How round and thick
/// the cards are belongs to the project and is changed there when the export starts, so it can be undone and is remembered.
/// </summary>
internal sealed partial class Export3DViewModel : CardFilesViewModel
{
    private readonly IReadOnlyList<CardId> _selected;

    public Export3DViewModel(ProjectViewModel project, IDialogs dialogs)
        : base(project, dialogs, "600")
    {
        _selected = [.. project.Grid.Selection];
        _onlySelected = _selected.Count > 0;
        _corners = Mm(Stock.Corners);
        _thickness = Mm(Stock.Thickness);
        Total = Cards.Count;
    }

    private ProjectFinishes Stock => Project.Document.Current.Finishes;

    protected override IReadOnlyList<Card> Cards => OnlySelected
        ? [.. _selected.Select(id => Project.Document.Current.Cards.GetValueOrDefault(id)).OfType<Card>()]
        : CardsOfTheSet;

    protected override string Extension => CardMapFiles.Extension;

    // Pictures of 3,000 × 4,200 pixels for a poker card: past what a render needs, and heights take much more memory to draw than colours.
    protected override int MostDpi => 1200;

    protected override string FolderQuestion => Strings.Export3D_ChooseFolder;

    public bool HasSelection => _selected.Count > 0;

    /// <summary>"The card selected", "The 3 cards selected".</summary>
    public string SelectedText => _selected.Count == 1 ? Strings.Export3D_SelectedOne : Wording.Format(Strings.Export3D_Selected, _selected.Count);

    public string AllText => Wording.Format(Strings.Export3D_All, Project.SelectedSet?.Name ?? "", CardsOfTheSet.Count);

    /// <summary>Whether only the cards selected in Cards are written, rather than the set.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WholeSet), nameof(SizeText), nameof(HasBacks))]
    private bool _onlySelected;

    public bool WholeSet
    {
        get => !OnlySelected;
        set => OnlySelected = !value;
    }

    /// <summary>Whether each card is written as an object, a .glb file.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private bool _objects = true;

    /// <summary>Whether each card gets a folder of maps.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private bool _maps = true;

    /// <summary>The place of the chosen <see cref="NormalStyle"/> in the list.</summary>
    [ObservableProperty]
    private int _normals;

    [ObservableProperty]
    private bool _withBacks = true;

    /// <summary>The radius of the corners in millimetres, as typed.</summary>
    [ObservableProperty]
    private string _corners;

    /// <summary>How thick the card is in millimetres, as typed.</summary>
    [ObservableProperty]
    private string _thickness;

    /// <summary>What white in a height map stands for, which the program can't tell from the file.</summary>
    public string HeightText => Wording.Format(Strings.Export3D_Height, Mm(Stock.Height));

    protected override bool CanStart => Objects || Maps;

    protected override string? Check()
    {
        if (!TryMm(Corners, out var corners) || corners < Length.Zero || corners > ProjectFinishes.MaxCorners)
        {
            return Wording.Format(Strings.Export3D_BadCorners, Mm(ProjectFinishes.MaxCorners));
        }

        if (!TryMm(Thickness, out var thickness) || thickness <= Length.Zero || thickness > ProjectFinishes.MaxThickness)
        {
            return Wording.Format(Strings.Export3D_BadThickness, Mm(ProjectFinishes.MaxThickness));
        }

        Project.Session.Templates.SetFinishes(Stock with { Corners = corners, Thickness = thickness });
        return null;
    }

    protected override Task<ExportResult> WriteAsync(string folder, double dpi, IReadOnlyList<Card> cards, IReadOnlyList<string> names, IProgress<int> progress, CancellationToken cancel) =>
        CardMapFiles.ExportAsync(Project, cards, [.. names.Select(n => n[..^Extension.Length])], new Export3DOptions(folder, dpi, Objects, Maps, (NormalStyle)Normals, WithBacks), progress, cancel);

    private static string Mm(Length length) => LengthText.Format(length, LengthUnit.Millimetre, Wording.Culture);

    private static bool TryMm(string text, out Length length) => LengthText.TryParse(text, Wording.Culture, LengthUnit.Millimetre, out length);
}
