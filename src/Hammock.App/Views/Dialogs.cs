using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Hammock.App.ViewModels;
using Hammock.Services.Help;

namespace Hammock.App.Views;

/// <summary>
/// The real dialogs. Each one opens over the window on top (the main window, or a dialog such as the fields
/// editor that asked for it), so a question never hides behind the window that asked it.
/// </summary>
internal sealed class Dialogs : IDialogs
{
    private static readonly FilePickerFileType CsvType = new("CSV") { Patterns = ["*.csv"], MimeTypes = ["text/csv"] };
    private static readonly FilePickerFileType RecipeType = new(Resources.Strings.FileType_Recipe) { Patterns = ["*" + Services.Looks.RecipeLibrary.Extension] };
    private static readonly FilePickerFileType LayoutType = new(Resources.Strings.FileType_Layout) { Patterns = ["*" + Services.Layouts.LayoutLibrary.Extension] };
    private static readonly FilePickerFileType PdfType = new(Resources.Strings.FileType_Pdf) { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] };
    private static readonly FilePickerFileType PngType = new(Resources.Strings.FileType_Png) { Patterns = ["*.png"], MimeTypes = ["image/png"] };
    private static readonly FilePickerFileType GifType = new(Resources.Strings.FileType_Gif) { Patterns = ["*.gif"], MimeTypes = ["image/gif"] };
    private static readonly FilePickerFileType ProfileType = new(Resources.Strings.FileType_Profiles) { Patterns = ["*.icc", "*.icm", "*.ICC", "*.ICM"], MimeTypes = ["application/vnd.iccprofile"] };
    private static readonly FilePickerFileType GraphicType = new(Resources.Strings.FileType_Graphics)
    {
        Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.tif", "*.tiff", "*.psd", "*.svg"],
        MimeTypes = ["image/png", "image/jpeg", "image/webp", "image/tiff", "image/vnd.adobe.photoshop", "image/svg+xml"],
    };

    private static readonly FilePickerFileType PictureType = new(Resources.Strings.FileType_Pictures)
    {
        Patterns = ["*.png", "*.jpg", "*.jpeg", "*.webp", "*.tif", "*.tiff", "*.psd"],
        MimeTypes = ["image/png", "image/jpeg", "image/webp", "image/tiff", "image/vnd.adobe.photoshop"],
    };

    private static readonly FilePickerFileType FontType = new(Resources.Strings.FileType_Fonts) { Patterns = ["*.ttf", "*.otf", "*.ttc"], MimeTypes = ["font/ttf", "font/otf", "font/collection"] };
    private readonly Window _main;
    private readonly List<Window> _open = [];
    private GuideWindow? _guide;

    public Dialogs(Window main)
    {
        _main = main;
        Controls.Help.Listen(main, ShowGuide);
    }

    private Window Top => _open.Count > 0 ? _open[^1] : _main;

    public async Task<string?> PickProjectFolderAsync(string title)
    {
        var folders = await Top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickArtFolderAsync(string title)
    {
        var folders = await Top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickArtFileAsync(string title)
    {
        var files = await Top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false, FileTypeFilter = [PictureType] });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task ShowArtLinksAsync(ArtLinksViewModel links)
    {
        var load = links.LoadAsync();
        await ShowAsync<object?>(new ArtLinksWindow { DataContext = links });
        await load;
    }

    public async Task<string?> PickCsvToOpenAsync(string title)
    {
        var files = await Top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = [CsvType] });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<IReadOnlyList<string>> PickFontFilesAsync(string title)
    {
        var files = await Top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = true, FileTypeFilter = [FontType] });
        return [.. files.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }

    public async Task<IReadOnlyList<string>> PickGraphicFilesAsync(string title)
    {
        var files = await Top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = true, FileTypeFilter = [GraphicType] });
        return [.. files.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }

    public async Task<string?> PickCsvToSaveAsync(string title, string suggestedName)
    {
        var file = await Top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "csv",
            FileTypeChoices = [CsvType],
        });
        return file?.TryGetLocalPath();
    }

    public Task<string?> PickRecipeToOpenAsync(string title) => OpenAsync(title, RecipeType);

    public Task<string?> PickRecipeToSaveAsync(string title, string suggestedName) =>
        SaveAsync(title, suggestedName, RecipeType, Services.Looks.RecipeLibrary.Extension);

    public Task<string?> PickLayoutToOpenAsync(string title) => OpenAsync(title, LayoutType);

    public Task<string?> PickLayoutToSaveAsync(string title, string suggestedName) =>
        SaveAsync(title, suggestedName, LayoutType, Services.Layouts.LayoutLibrary.Extension);

    private async Task<string?> OpenAsync(string title, FilePickerFileType type)
    {
        var files = await Top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = [type] });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    private async Task<string?> SaveAsync(string title, string suggestedName, FilePickerFileType type, string extension)
    {
        var file = await Top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = extension.TrimStart('.'),
            FileTypeChoices = [type],
        });
        return file?.TryGetLocalPath();
    }

    public Task<string?> PromptAsync(string title, string label, string initial, Func<string, string?> validate) =>
        ShowAsync<string?>(new PromptWindow(title, label, initial, validate));

    public Task<int?> ChooseAsync(string title, string message, IReadOnlyList<DialogOption> options) =>
        ShowAsync<int?>(new ChooseWindow(title, message, options));

    public async Task ShowFieldsEditorAsync(FieldsEditorViewModel editor)
    {
        using (editor)
        {
            await ShowAsync<object?>(new FieldsWindow { DataContext = editor });
        }
    }

    public async Task<string?> PickExportFolderAsync(string title)
    {
        var folders = await Top.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task ShowExportAsync(ExportViewModel export)
    {
        using (export)
        {
            await ShowAsync<object?>(new ExportWindow { DataContext = export });
        }
    }

    public async Task ShowExport3DAsync(Export3DViewModel export)
    {
        using (export)
        {
            await ShowAsync<object?>(new Export3DWindow { DataContext = export });
        }
    }

    public async Task ShowPrintSetupAsync(PrintSetupViewModel setup)
    {
        using (setup)
        {
            await ShowAsync<object?>(new PrintSetupWindow { DataContext = setup });
        }
    }

    public async Task<string?> PickPdfToSaveAsync(string title, string suggestedName)
    {
        var file = await Top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "pdf",
            FileTypeChoices = [PdfType],
        });
        return file?.TryGetLocalPath();
    }

    public async Task<string?> PickProfileAsync(string title)
    {
        var files = await Top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false, FileTypeFilter = [ProfileType] });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task ShowRulesEditorAsync(RulesEditorViewModel rules)
    {
        using (rules)
        {
            await ShowAsync<object?>(new RulesWindow { DataContext = rules });
        }
    }

    public Task ShowHistoryAsync(HistoryViewModel history)
    {
        var window = new HistoryWindow { DataContext = history };
        history.Restored += (_, _) => window.Close();
        return ShowAsync<object?>(window);
    }

    public Task ShowPreferencesAsync(PreferencesViewModel preferences) => ShowAsync<object?>(new PreferencesWindow { DataContext = preferences });

    public Task<bool> PickColourAsync(ColourPickerViewModel picker)
    {
        var window = new ColourPickerWindow { DataContext = picker };

        // A dialog is a window of its own: it takes the number-drag preference from the main window.
        Controls.NumberBox.SetDragsAcross(window, Controls.NumberBox.GetDragsAcross(_main));
        return ShowAsync<bool>(window);
    }

    public Task ShowFindReplaceAsync(FindReplaceViewModel find) => ShowAsync<object?>(new FindReplaceWindow { DataContext = find });

    public async Task ShowCardAsync(CardWindowViewModel card)
    {
        using (card)
        {
            await ShowAsync<object?>(new CardWindow { DataContext = card });
        }
    }

    public void ShowCard3D(Card3DViewModel card)
    {
        if (_in3D.TryGetValue(card, out var open))
        {
            open.Activate();
            return;
        }

        var window = new Card3DWindow { DataContext = card };
        _in3D.Add(card, window);
        card.Gone += (_, _) => window.Close();
        window.Closed += (_, _) =>
        {
            _in3D.Remove(card);
            _ = card.StopAsync();
        };

        // Of a card's own window when it was opened there, so that it goes with it.
        window.Show(card.IsOfCardWindow ? Top : _main);
    }

    private readonly Dictionary<Card3DViewModel, Card3DWindow> _in3D = [];

    public async Task ShowSave3DAsync(Card3DViewModel card, Save3DViewModel save)
    {
        using (save)
        {
            await ShowAsync<object?>(new Save3DWindow { DataContext = save }, _in3D.TryGetValue(card, out var window) ? window : Top);
        }
    }

    public Task<string?> PickPictureToSaveAsync(string title, string suggestedName, string extension) =>
        SaveAsync(title, suggestedName, extension == ".gif" ? GifType : PngType, extension);

    public Task<bool> ShowWhenAsync(ShowWhenViewModel showWhen) => ShowAsync<bool>(new ShowWhenWindow { DataContext = showWhen });

    public Task<bool> NewTemplateAsync(NewTemplateViewModel template) => ShowAsync<bool>(new NewTemplateWindow { DataContext = template });

    public Task<bool> ChangeCardSizeAsync(CardSizeViewModel size) => ShowAsync<bool>(new CardSizeWindow { DataContext = size });

    public Task<bool> ChooseTemplatesAsync(TemplateUseViewModel use) => ShowAsync<bool>(new TemplateUseWindow { DataContext = use });

    public Task<bool> NewGameAsync(NewGameViewModel game) => ShowAsync<bool>(new NewGameWindow { DataContext = game });

    public Task<bool> ShowImportAsync(ImportViewModel import) => ShowAsync<bool>(new ImportWindow { DataContext = import });

    public void ShowGuide(string? place)
    {
        if (_guide is null)
        {
            _guide = new GuideWindow { DataContext = new GuideViewModel(GuideWindow.LoadGuide()) };
            _guide.Closed += (_, _) => _guide = null;
        }

        if (place is not null)
        {
            ((GuideViewModel)_guide.DataContext!).Go(GuideLink.Parse(place));
        }

        if (_guide.IsVisible)
        {
            _guide.Activate();
        }
        else
        {
            // Of the main window, not a dialog that may be open, so it stays when the dialog closes.
            _guide.Show(_main);
        }
    }

    public async Task<bool> ShowFolderAsync(string folder) => await Top.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(folder));

    private Task<T> ShowAsync<T>(Window dialog) => ShowAsync<T>(dialog, Top);

    private async Task<T> ShowAsync<T>(Window dialog, Window owner)
    {
        Controls.Help.Listen(dialog, ShowGuide);
        _open.Add(dialog);
        try
        {
            return await dialog.ShowDialog<T>(owner);
        }
        finally
        {
            // Not always the last: over a 3D window, a dialog leaves the main window free to open another.
            _open.Remove(dialog);
        }
    }
}
