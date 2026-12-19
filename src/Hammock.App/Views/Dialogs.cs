using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Hammock.App.ViewModels;

namespace Hammock.App.Views;

/// <summary>The real dialogs, shown over the main window.</summary>
internal sealed class Dialogs(Window owner) : IDialogs
{
    private static readonly FilePickerFileType CsvType = new("CSV") { Patterns = ["*.csv"], MimeTypes = ["text/csv"] };

    public async Task<string?> PickProjectFolderAsync(string title)
    {
        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
        return folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickCsvToOpenAsync(string title)
    {
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, FileTypeFilter = [CsvType] });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    public async Task<string?> PickCsvToSaveAsync(string title, string suggestedName)
    {
        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = "csv",
            FileTypeChoices = [CsvType],
        });
        return file?.TryGetLocalPath();
    }

    public Task<string?> PromptAsync(string title, string label, string initial, Func<string, string?> validate) =>
        new PromptWindow(title, label, initial, validate).ShowDialog<string?>(owner);

    public Task<int?> ChooseAsync(string title, string message, IReadOnlyList<DialogOption> options) =>
        new ChooseWindow(title, message, options).ShowDialog<int?>(owner);

    public async Task ShowFieldsEditorAsync(FieldsEditorViewModel editor)
    {
        using (editor)
        {
            await new FieldsWindow { DataContext = editor, Dialogs = new Dialogs(owner) }.ShowDialog(owner);
        }
    }

    public Task<bool> ShowImportAsync(ImportViewModel import) => new ImportWindow { DataContext = import }.ShowDialog<bool>(owner);
}
