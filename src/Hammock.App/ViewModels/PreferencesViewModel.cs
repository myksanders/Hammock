using Avalonia.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Resources;
using Hammock.Services.Preferences;

namespace Hammock.App.ViewModels;

/// <summary>
/// The Preferences window. A change applies at once, so the canvas behind shows it; there is nothing to
/// confirm or cancel.
/// </summary>
internal sealed partial class PreferencesViewModel : ObservableObject
{
    private const string FirstCustomColour = "#FFFFFF";
    private readonly PreferencesStore _store;
    private bool _refreshing;

    public PreferencesViewModel(PreferencesStore store)
    {
        _store = store;
        Refresh();
    }

    public IReadOnlyList<string> ArtboardStyles { get; } = [Strings.Prefs_ArtboardOutline, Strings.Prefs_ArtboardFilled];

    public IReadOnlyList<string> NumberDrags { get; } = [Strings.Prefs_NumberDragUpDown, Strings.Prefs_NumberDragLeftRight];

    /// <summary>The index of the <see cref="Hammock.Services.Preferences.NumberDrag"/> in <see cref="NumberDrags"/>.</summary>
    [ObservableProperty]
    private int _numberDrag;

    partial void OnNumberDragChanged(int value) => Apply();

    public IReadOnlyList<string> TiltDrags { get; } = [Strings.Prefs_TiltDragWith, Strings.Prefs_TiltDragAgainst];

    /// <summary>The index of the <see cref="Hammock.Services.Preferences.TiltDrag"/> in <see cref="TiltDrags"/>.</summary>
    [ObservableProperty]
    private int _tiltDrag;

    partial void OnTiltDragChanged(int value) => Apply();

    public IReadOnlyList<string> ColourChoices { get; } = [Strings.Prefs_ColourAccent, Strings.Prefs_ColourCustom];

    /// <summary>The index of the <see cref="ArtboardStyle"/> in <see cref="ArtboardStyles"/>.</summary>
    [ObservableProperty]
    private int _artboardStyle;

    /// <summary>0 for the accent colour, 1 for a colour of the person's own.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsCustomColour))]
    private int _colourChoice;

    public bool IsCustomColour => ColourChoice == 1;

    [ObservableProperty]
    private string _customColour = FirstCustomColour;

    [ObservableProperty]
    private IBrush? _chip;

    /// <summary>Whether Hammock looks for a newer version when it starts.</summary>
    [ObservableProperty]
    private bool _checkForUpdates;

    partial void OnArtboardStyleChanged(int value) => Apply();

    partial void OnCheckForUpdatesChanged(bool value) => Apply();

    partial void OnColourChoiceChanged(int value) => Apply();

    /// <summary>Applies the typed colour; text that isn't <c>#RRGGBB</c> is put back.</summary>
    public void CommitCustomColour()
    {
        var text = CustomColour.Trim();
        if (!text.StartsWith('#'))
        {
            text = "#" + text;
        }

        if (UserPreferences.IsColour(text))
        {
            CustomColour = text.ToUpperInvariant();
            Apply();
        }
        else
        {
            Refresh();
        }
    }

    private void Apply()
    {
        if (_refreshing)
        {
            return;
        }

        // From the current ones, so settings kept elsewhere (the View menu's) stay as they are.
        _store.Set(_store.Current with
        {
            Artboard = (Hammock.Services.Preferences.ArtboardStyle)ArtboardStyle,
            ArtboardColour = IsCustomColour && UserPreferences.IsColour(CustomColour) ? CustomColour : null,
            CheckForUpdates = CheckForUpdates,
            NumberDrag = (Hammock.Services.Preferences.NumberDrag)NumberDrag,
            TiltDrag = (Hammock.Services.Preferences.TiltDrag)TiltDrag,
        });
        Refresh();
    }

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            var current = _store.Current;
            ArtboardStyle = (int)current.Artboard;
            ColourChoice = current.ArtboardColour is null ? 0 : 1;
            CheckForUpdates = current.CheckForUpdates;
            NumberDrag = (int)current.NumberDrag;
            TiltDrag = (int)current.TiltDrag;
            if (current.ArtboardColour is { } colour)
            {
                CustomColour = colour;
            }

            Chip = UserPreferences.IsColour(CustomColour) ? new SolidColorBrush(Color.Parse(CustomColour)) : null;
        }
        finally
        {
            _refreshing = false;
        }
    }
}
