using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.App.ViewModels;

/// <summary>
/// The Finish panel (ADR 0062): foil, gloss and raised for the selected layers, whether they let finishes beneath through, and,
/// once anything is finished, the foil and height the whole project's cards share.
/// </summary>
internal sealed partial class FinishViewModel(DesignViewModel design) : ObservableObject
{
    private bool _refreshing;

    private ProjectViewModel Owner => design.Owner;

    private Project Current => Owner.Document.Current;

    private DesignSession? Session => design.Session;

    /// <summary>Something is selected that can be finished: a layer of a template, not of a symbol drawn into text.</summary>
    [ObservableProperty]
    private bool _hasLayers;

    /// <summary>Why there is nothing to set: nothing is selected, or a symbol is being drawn.</summary>
    [ObservableProperty]
    private string _hint = "";

    [ObservableProperty]
    private bool _isFoil;

    [ObservableProperty]
    private bool _isGloss;

    [ObservableProperty]
    private bool _isRaised;

    [ObservableProperty]
    private bool _letsThrough;

    /// <summary>"Its look decides: foil", when the selected layer's look has something wired into a finish; null otherwise.</summary>
    [ObservableProperty]
    private string? _lookNote;

    /// <summary>Whether the project's cards have finishes anywhere, so its foil matters.</summary>
    [ObservableProperty]
    private bool _showsStock;

    /// <summary>The kinds of foil, in the order of <see cref="FoilKind"/>.</summary>
    public IReadOnlyList<string> Foils { get; } = [Strings.Foil_Silver, Strings.Foil_Gold, Strings.Foil_Holographic, Strings.Foil_Coloured];

    /// <summary>The patterns of holographic foil, in the order of <see cref="FoilPattern"/>.</summary>
    public IReadOnlyList<string> Patterns { get; } = [Strings.FoilPattern_Plain, Strings.FoilPattern_Sparkle, Strings.FoilPattern_Rays, Strings.FoilPattern_Cracked];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsHolographic), nameof(IsColoured))]
    private int _foil;

    public bool IsHolographic => Foil == (int)FoilKind.Holographic;

    public bool IsColoured => Foil == (int)FoilKind.Coloured;

    [ObservableProperty]
    private int _pattern;

    [ObservableProperty]
    private IBrush? _foilChip;

    [ObservableProperty]
    private string _height = "";

    public void Refresh()
    {
        _refreshing = true;
        try
        {
            var layers = Session is { } s && !design.IsEditingSymbol ? s.Selection.Select(s.Template.FindLayer).OfType<Layer>().ToList() : [];
            HasLayers = layers.Count > 0;
            Hint = design.IsEditingSymbol ? Strings.Finish_NotForSymbols : Strings.Finish_NoSelection;
            IsFoil = All(LayerFinish.Foil);
            IsGloss = All(LayerFinish.Gloss);
            IsRaised = All(LayerFinish.Raised);
            LetsThrough = HasLayers && layers.TrueForAll(l => l.LetsFinishesThrough);

            var wired = layers is [var only] ? FinishUse.Wired(Session!.Template.LookOf(only.Id)) : [];
            LookNote = wired.Count > 0 ? Wording.Format(Strings.Finish_LookDecides, string.Join(", ", wired.Select(NameOf))) : null;

            ShowsStock = FinishUse.Any(Current);
            var stock = Current.Finishes;
            Foil = (int)stock.Foil;
            Pattern = (int)stock.Pattern;
            FoilChip = ColourBrushes.For(stock.FoilColour, Current);
            Height = LengthText.Format(stock.Height, LengthUnit.Millimetre, Wording.Culture);

            bool All(LayerFinish finish) => HasLayers && layers.TrueForAll(l => l.Finish.HasFlag(finish));
        }
        finally
        {
            _refreshing = false;
        }
    }

    private static string NameOf(Finish finish) => finish switch
    {
        Finish.Foil => Strings.Finish_Foil,
        Finish.Gloss => Strings.Finish_Gloss,
        _ => Strings.NodePort_Height,
    };

    [RelayCommand]
    private void ToggleFoil() => Toggle(LayerFinish.Foil, !IsFoil);

    [RelayCommand]
    private void ToggleGloss() => Toggle(LayerFinish.Gloss, !IsGloss);

    [RelayCommand]
    private void ToggleRaised() => Toggle(LayerFinish.Raised, !IsRaised);

    private void Toggle(LayerFinish finish, bool on) => design.Do(() => Session?.SetFinish(finish, on));

    partial void OnLetsThroughChanged(bool value)
    {
        if (!_refreshing)
        {
            design.Do(() => Session?.LetFinishesThrough(value));
        }
    }

    partial void OnFoilChanged(int value) => ChangeStock(value, s => s with { Foil = (FoilKind)value });

    partial void OnPatternChanged(int value) => ChangeStock(value, s => s with { Pattern = (FoilPattern)value });

    // A list without a choice (-1) is one being filled, not a wish.
    private void ChangeStock(int chosen, Func<ProjectFinishes, ProjectFinishes> change)
    {
        if (!_refreshing && chosen >= 0)
        {
            design.Do(() => Owner.Session.Templates.SetFinishes(change(Current.Finishes)));
        }
    }

    /// <summary>The colour of coloured foil, from the colour picker: as it looks on screen, as metal has no inks.</summary>
    [RelayCommand]
    private async Task PickFoilColourAsync()
    {
        if (await design.PickColourAsync(Current.Finishes.FoilColour) is { } picked)
        {
            var colour = ColourBrushes.ToColor(picked, Current);
            ChangeStock(0, s => s with { FoilColour = new RgbColour(colour.R, colour.G, colour.B) });
        }
    }

    /// <summary>Applies the height as typed; one that doesn't read, or is no height, is put back.</summary>
    public void CommitHeight()
    {
        if (Height == LengthText.Format(Current.Finishes.Height, LengthUnit.Millimetre, Wording.Culture))
        {
            return;
        }

        if (LengthText.TryParse(Height, Wording.Culture, LengthUnit.Millimetre, out var height) && height > Length.Zero)
        {
            ChangeStock(0, s => s with { Height = height > ProjectFinishes.MaxHeight ? ProjectFinishes.MaxHeight : height });
        }

        Refresh();
    }
}
