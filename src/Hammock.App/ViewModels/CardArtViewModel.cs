using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Art;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>
/// The Card art panel, for a selected art frame: how the frame fits art (for every card), and the preview card's
/// own art: where it is found, its effective resolution in the frame, and its placement by hand (moved with the
/// Direct Selection tool, scaled here), which belongs to that card alone.
/// </summary>
internal sealed partial class CardArtViewModel : ObservableObject
{
    private readonly DesignViewModel _design;
    private readonly IDialogs _dialogs;
    private bool _refreshing;
    private int _reading;

    public CardArtViewModel(DesignViewModel design, IDialogs dialogs)
    {
        _design = design;
        _dialogs = dialogs;
    }

    private ProjectViewModel Project => _design.Owner;

    private DesignSession? Session => _design.Session;

    private Card? Card => _design.PreviewCard is { } p && Project.Document.Current.Cards.TryGetValue(p.Id, out var c) ? c : null;

    private ArtFrameLayer? Frame =>
        Session is { Selection: [var only] } s && s.Template.FindLayer(only) is ArtFrameLayer frame ? frame : null;

    /// <summary>The ways a frame fits art, in the order of <see cref="ImageFit"/>: fill, fit, by hand.</summary>
    public IReadOnlyList<string> Fits { get; } = [Strings.Art_FitFill, Strings.Art_FitFit, Strings.Art_FitManual];

    [ObservableProperty]
    private bool _hasFrame;

    [ObservableProperty]
    private int _fit;

    /// <summary>A card to show art for: there is a preview card.</summary>
    [ObservableProperty]
    private bool _hasCard;

    /// <summary>Where the card's art is found, or why it isn't.</summary>
    [ObservableProperty]
    private string _status = "";

    [ObservableProperty]
    private bool _isMissing;

    /// <summary>The art's effective resolution in this frame, e.g. "312 ppi"; empty when unknown.</summary>
    [ObservableProperty]
    private string _resolution = "";

    /// <summary>The art may print soft at this size.</summary>
    [ObservableProperty]
    private bool _isLowResolution;

    /// <summary>The card's art scale in percent of its own size: placed by hand, or what filling or fitting works out to.</summary>
    [ObservableProperty]
    private string _scale = "";

    [ObservableProperty]
    private bool _isPlacedByHand;

    [ObservableProperty]
    private bool _isLinkedByHand;

    partial void OnFitChanged(int value)
    {
        if (_refreshing || Session is not { } session || Frame is not { } frame || !Enum.IsDefined((ImageFit)value) || frame.Fit == (ImageFit)value)
        {
            return;
        }

        var id = frame.Id;
        _design.Owner.Try(() => Project.Session.Templates.Apply(EditLabels.EditLayer, session.TemplateId,
            t => t.UpdateLayer(id, l => ((ArtFrameLayer)l) with { Fit = (ImageFit)value })));
    }

    /// <summary>Brings the panel up to date with the selection, the preview card and its art.</summary>
    public void Refresh()
    {
        _refreshing = true;
        try
        {
            var frame = Frame;
            HasFrame = frame is not null;
            Fit = frame is null ? 0 : (int)frame.Fit;
            var card = Card;
            HasCard = frame is not null && card is not null;
            IsLinkedByHand = card?.Art?.File is not null;
            IsPlacedByHand = card?.Art?.Crop is not null;
            Scale = card?.Art?.Crop is { } crop ? (crop.Scale * 100).ToString("0.#", Wording.Culture) : "";
            if (card is null)
            {
                Status = Resolution = "";
                IsMissing = IsLowResolution = false;
                SetPreviewArt(null, null);
                return;
            }

            var location = Project.LocateArt(card);
            Status = ArtText.Status(location, Project.Document.Current.Schema);
            IsMissing = location.HasLink && !location.Found;
            Resolution = "";
            IsLowResolution = false;
            if (location.Path is { } path)
            {
                _ = ReadArtAsync(card.Id, path);
            }
            else
            {
                SetPreviewArt(null, null);
            }
        }
        finally
        {
            _refreshing = false;
        }
    }

    // The art's size comes from its file's header, read in the background; the panel and the canvas follow once it is known.
    private async Task ReadArtAsync(CardId card, string path)
    {
        var reading = ++_reading;
        var info = await Project.InspectArtAsync(path);
        if (reading != _reading || Card?.Id != card)
        {
            return;
        }

        if (info is null)
        {
            Status = ArtText.Unreadable(path);
            IsMissing = true;
            SetPreviewArt(null, null);
            return;
        }

        SetPreviewArt(card, info);
        if (Frame is { } shown && Session?.CurrentCrop(shown) is { } crop)
        {
            // Filled or fitted, the scale it works out to: typing another places the art by hand.
            _refreshing = true;
            Scale = (crop.Scale * 100).ToString("0.#", Wording.Culture);
            _refreshing = false;
        }

        if (Frame is { } frame && _design.Drawing?.Arts().FirstOrDefault(a => a.Art.Layer == frame.Id) is { } placed)
        {
            var ppi = ArtResolution.Effective(placed, info.PixelWidth, info.PixelHeight, info.PixelsPerInch);
            Resolution = ArtText.Ppi(ppi);
            IsLowResolution = placed.Art.Scaling == PictureScaling.Smooth && ArtResolution.IsLow(ppi);
        }
    }

    private void SetPreviewArt(CardId? card, Imaging.PictureInfo? info)
    {
        if (Session is { } session)
        {
            session.Art = card is { } id && info is not null ? new PreviewArt(id, info.PixelWidth, info.PixelHeight, info.PixelsPerInch) : null;
        }
    }

    /// <summary>Applies the typed scale to the card's art, keeping its centre where it is. Text that isn't a positive number is put back.</summary>
    public void CommitScale()
    {
        if (Card is not { } card || Frame is not { } frame || Session?.CurrentCrop(frame) is not { } crop || Session.Art is not { } art)
        {
            Refresh();
            return;
        }

        var shown = (crop.Scale * 100).ToString("0.#", Wording.Culture);
        if (Scale.Trim() == shown)
        {
            return;
        }

        if (!double.TryParse(Scale.Trim().TrimEnd('%'), NumberStyles.Float, Wording.Culture, out var percent) || !(percent > 0) || !double.IsFinite(percent))
        {
            Refresh();
            return;
        }

        // Scale around the art's centre, so it grows or shrinks in place.
        var size = 72 / art.PixelsPerInch;
        var (oldW, oldH) = (art.PixelWidth * size * crop.Scale, art.PixelHeight * size * crop.Scale);
        var scale = percent / 100;
        var (newW, newH) = (art.PixelWidth * size * scale, art.PixelHeight * size * scale);
        var offset = new LengthPoint(
            Model.Units.Length.From(crop.Offset.X.Points - ((newW - oldW) / 2), Model.Units.LengthUnit.Point),
            Model.Units.Length.From(crop.Offset.Y.Points - ((newH - oldH) / 2), Model.Units.LengthUnit.Point));
        Project.Try(() => Project.Session.Art.Place(card.Id, new ArtCrop(offset, scale)));
    }

    /// <summary>Links the preview card to a file chosen by hand.</summary>
    [RelayCommand]
    private async Task LinkAsync()
    {
        if (Card is not { } card)
        {
            return;
        }

        if (await _dialogs.PickArtFileAsync(Strings.Art_LinkTitle) is { } file)
        {
            Project.Try(() => Project.Session.Art.LinkByHand([card.Id], file));
        }
    }

    /// <summary>Finds the preview card's art by the file name pattern again.</summary>
    [RelayCommand]
    private void UsePattern()
    {
        if (Card is { } card)
        {
            Project.Try(() => Project.Session.Art.UsePattern([card.Id]));
        }
    }

    /// <summary>Lets the frame fill or fit the preview card's art again.</summary>
    [RelayCommand]
    private void ResetPlacement()
    {
        if (Card is { } card)
        {
            Project.Try(() => Project.Session.Art.ResetPlacement([card.Id]));
        }
    }

    /// <summary>Opens the Card art window: every card's art, the folder and the name pattern.</summary>
    [RelayCommand]
    private Task ShowLinksAsync() => Project.ShowArtLinksCommand.ExecuteAsync(null);
}
