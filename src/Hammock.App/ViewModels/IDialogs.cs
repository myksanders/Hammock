namespace Hammock.App.ViewModels;

/// <summary>One choice in a <see cref="IDialogs.Choose"/> dialog.</summary>
internal sealed record DialogOption(string Text, bool IsDefault = false, bool IsDestructive = false);

/// <summary>
/// The dialogs view models ask for. The app shows real windows; tests answer with a script. Every method
/// returns null (or false) when the person cancels.
/// </summary>
internal interface IDialogs
{
    Task<string?> PickProjectFolderAsync(string title);

    Task<string?> PickCsvToOpenAsync(string title);

    /// <summary>Asks for the folder the card art is kept in.</summary>
    Task<string?> PickArtFolderAsync(string title);

    /// <summary>Asks for one picture to link a card's art to.</summary>
    Task<string?> PickArtFileAsync(string title);

    /// <summary>Shows the Card art window until it is closed.</summary>
    Task ShowArtLinksAsync(ArtLinksViewModel links);

    Task<string?> PickCsvToSaveAsync(string title, string suggestedName);

    /// <summary>Asks for one or more font files (TrueType, OpenType); none when cancelled.</summary>
    Task<IReadOnlyList<string>> PickFontFilesAsync(string title);

    /// <summary>Asks for one or more pictures or SVG drawings to place; none when cancelled.</summary>
    Task<IReadOnlyList<string>> PickGraphicFilesAsync(string title);

    /// <summary>Asks for a look recipe file to bring in; null when cancelled.</summary>
    Task<string?> PickRecipeToOpenAsync(string title);

    /// <summary>Asks where a look recipe file goes, to share it; null when cancelled.</summary>
    Task<string?> PickRecipeToSaveAsync(string title, string suggestedName);

    /// <summary>Chooses a starting layout's file to bring in, or null.</summary>
    Task<string?> PickLayoutToOpenAsync(string title);

    /// <summary>Chooses where to write a starting layout's file, or null.</summary>
    Task<string?> PickLayoutToSaveAsync(string title, string suggestedName);

    /// <summary>Asks for a line of text; <paramref name="validate"/> returns an error to show, or null when the text is fine.</summary>
    Task<string?> PromptAsync(string title, string label, string initial, Func<string, string?> validate);

    /// <summary>Shows a message with buttons; returns the index of the button chosen, or null if closed.</summary>
    Task<int?> ChooseAsync(string title, string message, IReadOnlyList<DialogOption> options);

    Task ShowFieldsEditorAsync(FieldsEditorViewModel editor);

    /// <summary>Asks for the folder exported cards go in; null when cancelled.</summary>
    Task<string?> PickExportFolderAsync(string title);

    /// <summary>Shows the Export set as PNG window until it is closed.</summary>
    Task ShowExportAsync(ExportViewModel export);

    /// <summary>Opens the window with a card in 3D, or brings it to the front. It stays beside the work, and stops <paramref name="card"/> when it closes.</summary>
    void ShowCard3D(Card3DViewModel card);

    /// <summary>Shows Save picture or Save turning card over the window of <paramref name="card"/> until it is closed.</summary>
    Task ShowSave3DAsync(Card3DViewModel card, Save3DViewModel save);

    /// <summary>Asks where to save a picture; <paramref name="extension"/> is ".png" or ".gif". Null if cancelled.</summary>
    Task<string?> PickPictureToSaveAsync(string title, string suggestedName, string extension);

    /// <summary>Shows the Export for 3D window until it is closed.</summary>
    Task ShowExport3DAsync(Export3DViewModel export);

    /// <summary>Shows the Print Setup window until it is closed.</summary>
    Task ShowPrintSetupAsync(PrintSetupViewModel setup);

    /// <summary>Asks where a print PDF goes; null when cancelled.</summary>
    Task<string?> PickPdfToSaveAsync(string title, string suggestedName);

    /// <summary>Asks for a colour profile file (.icc, .icm) to add; null when cancelled.</summary>
    Task<string?> PickProfileAsync(string title);

    /// <summary>Shows a template's variant rules editor until it is closed.</summary>
    Task ShowRulesEditorAsync(RulesEditorViewModel rules);

    /// <summary>The New project window; true when the person pressed Create.</summary>
    Task<bool> NewGameAsync(NewGameViewModel game);

    Task<bool> ShowImportAsync(ImportViewModel import);

    Task ShowHistoryAsync(HistoryViewModel history);

    Task ShowPreferencesAsync(PreferencesViewModel preferences);

    /// <summary>The Show only when window; true when the person chose OK.</summary>
    Task<bool> ShowWhenAsync(ShowWhenViewModel showWhen);

    /// <summary>Asks for a new template's name and what it starts from; false when cancelled.</summary>
    Task<bool> NewTemplateAsync(NewTemplateViewModel template);

    /// <summary>The Card size window; true when the person chose to change it.</summary>
    Task<bool> ChangeCardSizeAsync(CardSizeViewModel size);

    /// <summary>Shows which template each kind of card uses; true for OK.</summary>
    Task<bool> ChooseTemplatesAsync(TemplateUseViewModel use);

    /// <summary>The colour picker; true when the person chose OK.</summary>
    Task<bool> PickColourAsync(ColourPickerViewModel picker);

    /// <summary>The Find and Replace window, until it's closed.</summary>
    Task ShowFindReplaceAsync(FindReplaceViewModel find);

    /// <summary>
    /// Opens the guide beside the work, at a place such as "printing.md#preflight"; null opens it where it was last, or at
    /// its contents. Returns at once: the guide isn't a dialog.
    /// </summary>
    void ShowGuide(string? place);

    /// <summary>Shows a folder in the system's file manager; false when it can't.</summary>
    Task<bool> ShowFolderAsync(string folder);

    /// <summary>Shows a card large, from the gallery, until the window is closed; disposes it then.</summary>
    Task ShowCardAsync(CardWindowViewModel card);
}
