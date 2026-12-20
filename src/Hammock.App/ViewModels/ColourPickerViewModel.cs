using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;

namespace Hammock.App.ViewModels;

/// <summary>A swatch in the colour picker.</summary>
internal sealed partial class SwatchChoice(SwatchId id, string name, IBrush chip) : ObservableObject
{
    public SwatchId Id { get; } = id;

    public string Name { get; } = name;

    public IBrush Chip { get; } = chip;

    [ObservableProperty]
    private bool _isChosen;
}

/// <summary>One value the chosen field has on the cards, and the colour it gives them (or why it gives none).</summary>
internal sealed record FieldColourRow(string Value, IBrush? Chip, string Cards, bool IsProblem);

/// <summary>
/// The colour picker (ADR 0027), modelled on Adobe's: a square of saturation and brightness for a hue chosen on a
/// strip beside it, the new colour above the one it started from, and the same colour as hue, saturation and
/// brightness, as RGB, as hex and as CMYK inks, each editable. The project's swatches sit underneath; choosing one
/// makes the colour that swatch, so it follows the swatch when it changes.
/// <para>
/// The colour keeps the kind the designer last worked in: typed inks give CMYK, the square, strip, RGB or hex give
/// RGB in the starting colour's space, a swatch gives the swatch. Nothing changes in the project until OK, except
/// <see cref="AddSwatchCommand"/>, which makes a swatch at once (and is undone like any other edit).
/// </para>
/// </summary>
internal sealed partial class ColourPickerViewModel : ObservableObject
{
    private readonly ProjectViewModel _project;
    private readonly IDialogs _dialogs;
    private readonly RgbSpace _space;
    private bool _updating;

    /// <param name="start">The colour being changed.</param>
    /// <param name="offerSwatches">Whether swatches can be chosen; not when the colour being changed is a swatch's own.</param>
    /// <param name="cards">
    /// For a layer's colour, the cards it is drawn for: the picker then offers to colour each card from one of their
    /// fields (Colour by field) and shows what each value gives. Null where a colour can't come from a field.
    /// </param>
    /// <param name="field">The field the colour comes from now, if it does.</param>
    public ColourPickerViewModel(ProjectViewModel project, IDialogs dialogs, Colour start, bool offerSwatches = true,
        IReadOnlyCollection<Card>? cards = null, FieldId? field = null)
    {
        _project = project;
        _dialogs = dialogs;
        _cards = cards ?? [];
        Original = start;
        OfferSwatches = offerSwatches;
        OffersFields = cards is not null;
        FieldChoices = [.. Current.Schema.Fields.Where(f => Binding.Accepts(BoundProperty.Fill, f.Type)).Select(f => new FieldChoice(f.Id, f.Name))];
        _chosenField = FieldChoices.FirstOrDefault(f => f.Id == field) ?? (FieldChoices.Count > 0 ? FieldChoices[0] : null);
        _byField = OffersFields && field is not null;
        RefreshFieldValues();
        _space = Current.Resolve(start) is RgbColour rgb ? rgb.Space : RgbSpace.Srgb;
        OriginalChip = ColourBrushes.For(start, Current);
        RefreshSwatches();
        Show(start);
    }

    private readonly IReadOnlyCollection<Card> _cards;

    private Project Current => _project.Document.Current;

    // --- Colour by field ---

    /// <summary>Whether the colour can come from a card field (it's a layer's colour).</summary>
    public bool OffersFields { get; }

    /// <summary>The fields that can name a colour: text and choice fields.</summary>
    public IReadOnlyList<FieldChoice> FieldChoices { get; }

    public bool HasFieldChoices => FieldChoices.Count > 0;

    /// <summary>Each card takes its colour from <see cref="ChosenField"/>, rather than all having <see cref="Colour"/>.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageIndex))]
    private bool _byField;

    /// <summary>The picker's page: 0 for a colour, 1 for colour by field.</summary>
    public int PageIndex
    {
        get => ByField ? 1 : 0;
        set => ByField = value == 1;
    }

    [ObservableProperty]
    private FieldChoice? _chosenField;

    /// <summary>The chosen field's values on the cards, each with the colour it gives.</summary>
    public ObservableCollection<FieldColourRow> FieldValues { get; } = [];

    /// <summary>The field OK binds the colour to, or null for a plain colour.</summary>
    public FieldId? Field => ByField ? ChosenField?.Id : null;

    partial void OnChosenFieldChanged(FieldChoice? value) => RefreshFieldValues();

    [RelayCommand]
    private void ShowColourPage() => ByField = false;

    [RelayCommand]
    private void ShowFieldPage() => ByField = true;

    private void RefreshFieldValues()
    {
        FieldValues.Clear();
        if (ChosenField is not { Id: { } id })
        {
            return;
        }

        var groups = _cards
            .Select(c => c.Get(id) is { } v ? Wording.Of(v) : "")
            .GroupBy(v => v.Trim(), StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key.Length == 0)
            .ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase);
        foreach (var group in groups)
        {
            var count = Wording.Format(group.Count() == 1 ? Strings.Picker_OneCard : Strings.Picker_Cards, group.Count());
            if (group.Key.Length == 0)
            {
                FieldValues.Add(new FieldColourRow(Strings.Picker_EmptyValue, null, count, false));
            }
            else if (ColourNames.TryParse(group.Key, Current.Swatches, Culture, _space, out var colour))
            {
                FieldValues.Add(new FieldColourRow(group.Key, ColourBrushes.For(colour, Current), count, false));
            }
            else
            {
                FieldValues.Add(new FieldColourRow(group.Key, null, count, true));
            }
        }
    }

    private static CultureInfo Culture => Wording.Culture;

    /// <summary>The colour the picker opened with.</summary>
    public Colour Original { get; }

    public IBrush OriginalChip { get; }

    /// <summary>The colour chosen so far: what OK gives.</summary>
    [ObservableProperty]
    private Colour _colour = RgbColour.Black;

    [ObservableProperty]
    private IBrush? _newChip;

    /// <summary>The pure hue at full saturation and brightness, the square's top-right corner.</summary>
    [ObservableProperty]
    private IBrush? _hueChip;

    public bool OfferSwatches { get; }

    public ObservableCollection<SwatchChoice> Swatches { get; } = [];

    public bool HasSwatches => OfferSwatches && Swatches.Count > 0;

    /// <summary>The name of the swatch chosen, or null when the colour is not a swatch.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SwatchNote))]
    private string? _swatchName;

    /// <summary>Says the colour is a swatch, and so follows it; null when it isn't one.</summary>
    public string? SwatchNote => SwatchName is { } name ? Wording.Format(Strings.Picker_SwatchChosen, name) : null;

    // The square and the strip, 0–360 and 0–1.
    [ObservableProperty]
    private double _hue;

    [ObservableProperty]
    private double _saturation;

    [ObservableProperty]
    private double _brightness;

    // The boxes, as typed.
    [ObservableProperty]
    private string _hueText = "";

    [ObservableProperty]
    private string _saturationText = "";

    [ObservableProperty]
    private string _brightnessText = "";

    [ObservableProperty]
    private string _red = "";

    [ObservableProperty]
    private string _green = "";

    [ObservableProperty]
    private string _blue = "";

    [ObservableProperty]
    private string _hex = "";

    [ObservableProperty]
    private string _cyan = "";

    [ObservableProperty]
    private string _magenta = "";

    [ObservableProperty]
    private string _yellow = "";

    [ObservableProperty]
    private string _black = "";

    partial void OnHueChanged(double value) => FromSquare();

    partial void OnSaturationChanged(double value) => FromSquare();

    partial void OnBrightnessChanged(double value) => FromSquare();

    /// <summary>Takes hue, saturation and brightness as typed.</summary>
    public void CommitHsb()
    {
        if (Read(HueText, 0, 360, out var h) && Read(SaturationText, 0, 100, out var s) && Read(BrightnessText, 0, 100, out var b))
        {
            Choose(ColourModel.ToRgb(new Hsb(h % 360, s / 100, b / 100), _space), new Hsb(h % 360, s / 100, b / 100));
        }
        else
        {
            Show(Colour);
        }
    }

    /// <summary>Takes red, green and blue as typed.</summary>
    public void CommitRgb()
    {
        if (Read(Red, 0, 255, out var r) && Read(Green, 0, 255, out var g) && Read(Blue, 0, 255, out var b))
        {
            Choose(new RgbColour(Byte(r), Byte(g), Byte(b), _space));
        }
        else
        {
            Show(Colour);
        }
    }

    /// <summary>Takes the hex code as typed, with or without its #.</summary>
    public void CommitHex()
    {
        var text = Hex.Trim();
        if (RgbColour.TryFromHex(text.StartsWith('#') ? text : "#" + text, _space, out var colour))
        {
            Choose(colour);
        }
        else
        {
            Show(Colour);
        }
    }

    /// <summary>Takes the four inks as typed; the colour becomes CMYK.</summary>
    public void CommitCmyk()
    {
        if (Read(Cyan, 0, 100, out var c) && Read(Magenta, 0, 100, out var m) && Read(Yellow, 0, 100, out var y) && Read(Black, 0, 100, out var k))
        {
            Choose(new CmykColour(Ink(c), Ink(m), Ink(y), Ink(k)));
        }
        else
        {
            Show(Colour);
        }
    }

    /// <summary>Makes the colour a swatch, which it will then follow.</summary>
    [RelayCommand]
    private void ChooseSwatch(SwatchChoice swatch) => Choose(new SwatchColour(swatch.Id));

    /// <summary>Goes back to the colour the picker opened with (a click on its chip).</summary>
    [RelayCommand]
    private void Revert() => Choose(Original);

    /// <summary>Keeps the colour as a new swatch, named by the designer, and chooses it.</summary>
    [RelayCommand]
    private async Task AddSwatchAsync()
    {
        var swatches = _project.Session.Swatches;
        var name = await _dialogs.PromptAsync(Strings.Swatch_NewTitle, Strings.Swatch_Name, swatches.FreeName(Strings.Swatch_DefaultName), text =>
            string.IsNullOrWhiteSpace(text) ? Strings.Name_Empty
            : Current.Swatches.Any(s => string.Equals(s.Name, text.Trim(), StringComparison.OrdinalIgnoreCase)) ? Strings.Name_Taken
            : null);
        SwatchId? id = null;
        if (name is not null && _project.Try(() => id = swatches.Add(name, Current.Resolve(Colour))) && id is { } made)
        {
            RefreshSwatches();
            Choose(new SwatchColour(made));
        }
    }

    /// <summary>Sets the colour from outside (tests, and the dialogs' stand-in).</summary>
    public void Choose(Colour colour) => Choose(colour, null);

    private void Choose(Colour colour, Hsb? hsb)
    {
        ByField = false;
        Show(colour, hsb);
    }

    private void FromSquare()
    {
        if (!_updating)
        {
            var hsb = new Hsb(Hue, Saturation, Brightness);
            Choose(ColourModel.ToRgb(hsb, _space), hsb);
        }
    }

    // Shows a colour everywhere: chips, square and strip, and every box.
    private void Show(Colour colour, Hsb? exact = null)
    {
        _updating = true;
        try
        {
            Colour = colour;
            var plain = Current.Resolve(colour);
            var rgb = plain switch
            {
                RgbColour r => r,
                CmykColour c => ColourModel.ToRgb(c),
                _ => RgbColour.Black,
            };
            var cmyk = plain as CmykColour ?? ColourModel.ToCmyk(rgb);

            // A grey has no hue of its own: keep the strip where it was, as Adobe's picker does.
            var hsb = exact ?? ColourModel.ToHsb(rgb);
            if (exact is null && hsb.Saturation == 0)
            {
                hsb = hsb with { Hue = Hue };
            }

            if (exact is null && hsb.Brightness == 0)
            {
                hsb = hsb with { Saturation = Saturation };
            }

            Hue = hsb.Hue;
            Saturation = hsb.Saturation;
            Brightness = hsb.Brightness;
            HueText = Math.Round(hsb.Hue).ToString(Culture);
            SaturationText = Math.Round(hsb.Saturation * 100).ToString(Culture);
            BrightnessText = Math.Round(hsb.Brightness * 100).ToString(Culture);
            Red = rgb.R.ToString(Culture);
            Green = rgb.G.ToString(Culture);
            Blue = rgb.B.ToString(Culture);
            Hex = rgb.Hex[1..];
            Cyan = cmyk.C.ToString("0.##", Culture);
            Magenta = cmyk.M.ToString("0.##", Culture);
            Yellow = cmyk.Y.ToString("0.##", Culture);
            Black = cmyk.K.ToString("0.##", Culture);
            NewChip = ColourBrushes.For(colour, Current);
            var pure = ColourModel.ToRgb(new Hsb(hsb.Hue, 1, 1));
            HueChip = new SolidColorBrush(Avalonia.Media.Color.FromRgb(pure.R, pure.G, pure.B));
            SwatchName = colour is SwatchColour s ? Current.FindSwatch(s.Swatch)?.Name : null;
            foreach (var choice in Swatches)
            {
                choice.IsChosen = colour is SwatchColour chosen && chosen.Swatch == choice.Id;
            }
        }
        finally
        {
            _updating = false;
        }
    }

    private void RefreshSwatches()
    {
        Swatches.Clear();
        if (OfferSwatches)
        {
            foreach (var swatch in Current.Swatches)
            {
                Swatches.Add(new SwatchChoice(swatch.Id, swatch.Name, ColourBrushes.For(swatch.Colour, Current)));
            }
        }

        OnPropertyChanged(nameof(HasSwatches));
    }

    private static bool Read(string text, double minimum, double maximum, out double value) =>
        double.TryParse(text.Trim().TrimEnd('%', '°').Trim(), NumberStyles.Float, Culture, out value) && value >= minimum && value <= maximum;

    private static byte Byte(double value) => (byte)Math.Round(value, MidpointRounding.AwayFromZero);

    private static decimal Ink(double value) => Math.Round((decimal)value, 2, MidpointRounding.AwayFromZero);
}
