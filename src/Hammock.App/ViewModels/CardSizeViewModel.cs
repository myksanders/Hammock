using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Drawing;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>A card in the Card size window, at its size beside the others.</summary>
internal sealed partial class SizedCard(string label, string tip, ResizeDesign? design) : ObservableObject
{
    public string Label { get; } = label;

    public string Tip { get; } = tip;

    /// <summary>What was done to its design; null for the card as it is now.</summary>
    public ResizeDesign? Design { get; } = design;

    [ObservableProperty]
    private Bitmap? _picture;

    [ObservableProperty]
    private double _width;

    [ObservableProperty]
    private double _height;
}

/// <summary>
/// The Card size window (ADR 0065): a size, which cards get it, and what happens to their design, shown on one of them at
/// its size beside the card as it is now.
/// </summary>
internal sealed partial class CardSizeViewModel : ObservableObject, IAsyncDisposable
{
    // The room a card gets in the window.
    private const double Widest = 190;
    private const double Tallest = 280;

    private readonly Project _project;
    private readonly CardSet _set;
    private readonly TemplateId? _template;
    private readonly Card? _card;
    private readonly TemplatePreviews _previews;

    /// <param name="project">The open project.</param>
    /// <param name="set">The set whose cards get another size.</param>
    /// <param name="template">The template that is open in Design, which can get a size of its own; null from Cards.</param>
    /// <param name="card">The card to show; null when the set has none.</param>
    public CardSizeViewModel(ProjectViewModel project, CardSet set, TemplateId? template, Card? card)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(set);
        _project = project.Document.Current;
        _set = set;
        _template = template;
        _card = card;
        _previews = new TemplatePreviews(
            new PreviewSource(() => _project, set.Id, () => card, project.Session.Assets.PathOf, c => project.LocateArt(c).Path) { FontFiles = [.. project.Session.Fonts.Files()] }, 0);

        var used = set.Templates.Distinct().ToList();
        HasScope = template is { } t && !(used.Count == 1 && used[0] == t);
        var whole = CardResize.Of(_project, set.Id, null, set.CardSize, ResizeDesign.Scale);
        _onlyTemplate = HasScope && !whole.Fronts.Contains(template!.Value);
        Size = new SizePickerViewModel(Now, Refresh);
        _chosen = Designs[0];
        Refresh();
    }

    public string WholeSetText => Wording.Format(Strings.CardSize_WholeSet, _set.Name, Wording.Cards(_project.CardsIn(_set.Id).Count()));

    public string OnlyTemplateText => _template is { } t
        ? Wording.Format(Strings.CardSize_OnlyTemplate, _project.Templates[t].Name, Wording.Cards(_project.Cards.Values.Count(c => _project.FindSet(c.Set)?.TemplateFor(c) == t)))
        : string.Empty;

    /// <summary>Whether there is a choice between the whole set and one template's cards.</summary>
    public bool HasScope { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WholeSet))]
    private bool _onlyTemplate;

    public bool WholeSet
    {
        get => !OnlyTemplate;
        set => OnlyTemplate = !value;
    }

    public SizePickerViewModel Size { get; }

    /// <summary>The card as it is.</summary>
    public SizedCard Before { get; } = new(Strings.CardSize_Now, Strings.CardSize_Now, null);

    /// <summary>The ways to fit the design, each drawn.</summary>
    public IReadOnlyList<SizedCard> Designs { get; } =
    [
        new(Strings.CardSize_Scale, Strings.CardSize_ScaleTip, ResizeDesign.Scale),
        new(Strings.CardSize_Keep, Strings.CardSize_KeepTip, ResizeDesign.Keep),
    ];

    [ObservableProperty]
    private SizedCard _chosen;

    /// <summary>Whether the cards have a design, so there is something to show.</summary>
    public bool HasDesign => Shown is not null;

    /// <summary>What else happens, or doesn't: cards that keep a size of their own, copies, and text that loses its link.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNotes))]
    private IReadOnlyList<string> _notes = [];

    public bool HasNotes => Notes.Count > 0;

    /// <summary>The change chosen; null while there is none to make.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanChange))]
    private CardResize? _result;

    public bool CanChange => Result is not null;

    /// <summary>Every picture asked for has been drawn; for tests waiting on the window.</summary>
    public Task Pictures => _previews.Finished;

    private TemplateId? Only => OnlyTemplate ? _template : null;

    // The size the cards in question have now. A set's may say otherwise, from before its cards followed it.
    private PhysicalSize Now => Only is { } t ? _project.Templates[t].Size : _set.CardSize;

    // The front to show: the one that is open, when it changes.
    private TemplateId? Shown
    {
        get
        {
            var fronts = CardResize.Of(_project, _set.Id, Only, Now, ResizeDesign.Scale).Fronts;
            return fronts.Count == 0 ? null
                : _template is { } open && fronts.Contains(open) ? open
                : _card is { } card && _set.TemplateFor(card) is { } own && fronts.Contains(own) ? own
                : fronts[0];
        }
    }

    partial void OnOnlyTemplateChanged(bool value)
    {
        Size.Show(Now);
        Refresh();
    }

    partial void OnChosenChanged(SizedCard value) => RefreshResult();

    private void Refresh()
    {
        RefreshResult();
        if (Size.Size is not { } size || Shown is not { } shown)
        {
            return;
        }

        var before = _project.Templates[shown];
        var after = Designs.Select(d => (Card: d, Change: CardResize.Of(_project, _set.Id, Only, size, d.Design!.Value))).ToList();

        // One measure for every card, so a larger card is larger.
        var largest = new[] { before.Size, size.IsPortrait == before.Size.IsPortrait ? size : size.Rotated };
        var scale = Math.Min(Widest / largest.Max(s => s.Width.Points), Tallest / largest.Max(s => s.Height.Points));
        Draw(Before, _project, before, scale);
        foreach (var (card, change) in after)
        {
            var copy = new Document(_project);
            var copies = new ProjectCommands(copy).ChangeCardSize(change);
            Draw(card, copy.Current, copy.Current.Templates[copies.GetValueOrDefault(shown, shown)], scale);
        }
    }

    private void Draw(SizedCard into, Project project, Template template, double scale)
    {
        (into.Width, into.Height) = (template.Size.Width.Points * scale, template.Size.Height.Points * scale);

        // Another of the set's cards when the one that is open is drawn with something else, and the card as it is in this project.
        var front = _project.Templates.ContainsKey(template.Id) ? template.Id : Shown!.Value;
        var own = _card is { } c && _set.TemplateFor(c) == front ? _card : _project.CardsIn(_set.Id).FirstOrDefault(x => _set.TemplateFor(x) == front) ?? _card;
        _previews.Draw(into, project, template, own is null ? null : project.Cards[own.Id], (int)Math.Ceiling(into.Width * 2), picture => into.Picture = picture);
    }

    private void RefreshResult()
    {
        var change = Size.Size is { } size ? CardResize.Of(_project, _set.Id, Only, size, Chosen?.Design ?? ResizeDesign.Scale) : null;
        Result = change?.IsChange == true ? change : null;
        Notes = Result is null ? [] : [.. NotesOn(Result)];
    }

    private IEnumerable<string> NotesOn(CardResize change)
    {
        foreach (var own in change.OwnSize.Select(t => _project.Templates[t]))
        {
            yield return Wording.Format(Strings.CardSize_OwnSize, own.Name, ProjectViewModel.SizeText(own.Size));
        }

        if (change.Copied.Count > 0)
        {
            yield return Wording.Format(Strings.CardSize_Copied, Wording.List(change.Copied.Select(t => _project.Templates[t].Name)), _set.Name);
        }

        if (change.Unlinked.Count > 0)
        {
            yield return Wording.Format(Strings.CardSize_Unlinked, Wording.List(change.Unlinked.Select(s => _project.FindParagraphStyle(s)!.Name)));
        }
    }

    public ValueTask DisposeAsync() => _previews.DisposeAsync();
}
