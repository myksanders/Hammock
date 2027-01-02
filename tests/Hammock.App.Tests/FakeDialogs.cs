using Hammock.App.ViewModels;

namespace Hammock.App.Tests;

/// <summary>Answers the view models' dialogs from a script, and records what was asked.</summary>
internal sealed class FakeDialogs : IDialogs
{
    public Queue<string?> Folders { get; } = [];

    public Queue<string?> Files { get; } = [];

    public Queue<IReadOnlyList<string>> FontFiles { get; } = [];

    public Queue<IReadOnlyList<string>> GraphicFiles { get; } = [];

    public Queue<string?> Prompts { get; } = [];

    public Queue<int?> Choices { get; } = [];

    /// <summary>What to do in the import window before pressing Import (true) or Cancel (false).</summary>
    public Func<ImportViewModel, bool> Import { get; set; } = _ => true;

    public List<string> Asked { get; } = [];

    /// <summary>Where the guide was opened, in order.</summary>
    public List<string?> Guide { get; } = [];

    public void ShowGuide(string? place) => Guide.Add(place);

    public List<string> ShownFolders { get; } = [];

    public Task<bool> ShowFolderAsync(string folder)
    {
        ShownFolders.Add(folder);
        return Task.FromResult(true);
    }

    public Task<string?> PickProjectFolderAsync(string title) => Answer(title, Folders);

    public Task<string?> PickCsvToOpenAsync(string title) => Answer(title, Files);

    public Task<string?> PickArtFolderAsync(string title) => Answer(title, Folders);

    public Task<string?> PickArtFileAsync(string title) => Answer(title, Files);

    /// <summary>What to do in the Card art window before it closes.</summary>
    public Func<ArtLinksViewModel, Task> ArtLinks { get; set; } = links => links.LoadAsync();

    public async Task ShowArtLinksAsync(ArtLinksViewModel links)
    {
        Asked.Add(nameof(ShowArtLinksAsync));
        await ArtLinks(links);
    }

    public Task<string?> PickCsvToSaveAsync(string title, string suggestedName) => Answer(title, Files);

    public Task<string?> PickRecipeToOpenAsync(string title) => Answer(title, Files);

    public Task<string?> PickRecipeToSaveAsync(string title, string suggestedName) => Answer(title, Files);

    public Task<string?> PickLayoutToOpenAsync(string title) => Answer(title, Files);

    public Task<string?> PickLayoutToSaveAsync(string title, string suggestedName) => Answer(title, Files);

    public Task<IReadOnlyList<string>> PickFontFilesAsync(string title)
    {
        Asked.Add(title);
        return Task.FromResult(FontFiles.Dequeue());
    }

    public Task<IReadOnlyList<string>> PickGraphicFilesAsync(string title)
    {
        Asked.Add(title);
        return Task.FromResult(GraphicFiles.Dequeue());
    }

    /// <summary>What each prompt offered before it was answered.</summary>
    public List<string> Suggested { get; } = [];

    public Task<string?> PromptAsync(string title, string label, string initial, Func<string, string?> validate)
    {
        Asked.Add(title);
        Suggested.Add(initial);
        var answer = Prompts.Dequeue();
        Assert.True(answer is null || validate(answer) is null, $"The prompt would refuse \"{answer}\".");
        return Task.FromResult(answer);
    }

    /// <summary>What the questions said, in order.</summary>
    public List<string> Messages { get; } = [];

    public Task<int?> ChooseAsync(string title, string message, IReadOnlyList<DialogOption> options)
    {
        Messages.Add(message);
        return Answer(title, Choices);
    }

    public Task ShowFieldsEditorAsync(FieldsEditorViewModel editor)
    {
        Asked.Add(nameof(ShowFieldsEditorAsync));
        return Task.CompletedTask;
    }

    public Task<string?> PickExportFolderAsync(string title) => Answer(title, Folders);

    /// <summary>What to do in the export window before it closes.</summary>
    public Func<ExportViewModel, Task> Export { get; set; } = _ => Task.CompletedTask;

    public async Task ShowExportAsync(ExportViewModel export)
    {
        Asked.Add(nameof(ShowExportAsync));
        using (export)
        {
            await Export(export);
        }
    }

    /// <summary>What to do in the Export for 3D window before it closes.</summary>
    public Func<Export3DViewModel, Task> Export3D { get; set; } = _ => Task.CompletedTask;

    public async Task ShowExport3DAsync(Export3DViewModel export)
    {
        Asked.Add(nameof(ShowExport3DAsync));
        using (export)
        {
            await Export3D(export);
        }
    }

    /// <summary>What to do in the Print Setup window before it closes.</summary>
    public Func<PrintSetupViewModel, Task> PrintSetup { get; set; } = _ => Task.CompletedTask;

    public async Task ShowPrintSetupAsync(PrintSetupViewModel setup)
    {
        Asked.Add(nameof(ShowPrintSetupAsync));
        using (setup)
        {
            await PrintSetup(setup);
        }
    }

    public Task<string?> PickPdfToSaveAsync(string title, string suggestedName) => Answer(title, Files);

    public Task<string?> PickProfileAsync(string title) => Answer(title, Files);

    /// <summary>What to do in the rules editor before it closes.</summary>
    public Func<RulesEditorViewModel, Task> RulesEditor { get; set; } = _ => Task.CompletedTask;

    public async Task ShowRulesEditorAsync(RulesEditorViewModel rules)
    {
        Asked.Add(nameof(ShowRulesEditorAsync));
        using (rules)
        {
            await RulesEditor(rules);
        }
    }

    /// <summary>What to do in the history window before it closes.</summary>
    public Func<HistoryViewModel, Task> History { get; set; } = _ => Task.CompletedTask;

    public async Task ShowHistoryAsync(HistoryViewModel history)
    {
        Asked.Add(nameof(ShowHistoryAsync));
        await History(history);
    }

    public Func<PreferencesViewModel, Task> Preferences { get; set; } = _ => Task.CompletedTask;

    public async Task ShowPreferencesAsync(PreferencesViewModel preferences)
    {
        Asked.Add(nameof(ShowPreferencesAsync));
        await Preferences(preferences);
    }

    /// <summary>
    /// What to do in the New project window: true for Create. Unless set, it makes an empty project, in a folder from
    /// <see cref="Folders"/> with a name from <see cref="Prompts"/>.
    /// </summary>
    public Func<NewGameViewModel, Task<bool>>? NewGame { get; set; }

    public async Task<bool> NewGameAsync(NewGameViewModel game)
    {
        Asked.Add(nameof(NewGameAsync));
        if (NewGame is { } answer)
        {
            return await answer(game);
        }

        game.StartWithCommand.Execute(NewGameRoute.Empty);
        await game.ChooseFolderCommand.ExecuteAsync(null);
        game.Name = Prompts.Dequeue()!;
        return game.CanCreate;
    }

    public Task<bool> ShowImportAsync(ImportViewModel import)
    {
        Asked.Add(nameof(ShowImportAsync));
        return Task.FromResult(Import(import));
    }

    private Task<T> Answer<T>(string title, Queue<T> answers)
    {
        Asked.Add(title);
        return Task.FromResult(answers.Dequeue());
    }

    /// <summary>What the colour picker does: choose in it and return true for OK; cancels when not set.</summary>
    public Func<ColourPickerViewModel, bool> Colour { get; set; } = _ => false;

    /// <summary>What to do in the Show only when window: true for OK. Cancels unless set.</summary>
    public Func<ShowWhenViewModel, bool> ShowWhen { get; set; } = _ => false;

    public Task<bool> ShowWhenAsync(ShowWhenViewModel showWhen)
    {
        Asked.Add(nameof(ShowWhenAsync));
        return Task.FromResult(ShowWhen(showWhen));
    }

    /// <summary>
    /// What to do in the New template window: true to make it. Unless set, it takes its name from <see cref="Prompts"/>.
    /// </summary>
    public Func<NewTemplateViewModel, bool>? NewTemplate { get; set; }

    /// <summary>What happens in the New template window first, for what takes a while (its pictures being drawn).</summary>
    public Func<NewTemplateViewModel, Task> InNewTemplate { get; set; } = _ => Task.CompletedTask;

    public async Task<bool> NewTemplateAsync(NewTemplateViewModel template)
    {
        Asked.Add(nameof(NewTemplateAsync));
        await InNewTemplate(template);
        if (NewTemplate is { } answer)
        {
            return answer(template);
        }

        if (Prompts.Dequeue() is not { } name)
        {
            return false;
        }

        template.Name = name;
        Assert.True(template.CanCreate, $"The window would refuse \"{name}\".");
        return true;
    }

    /// <summary>What to do in the Templates for cards window: true for OK. Cancels unless set.</summary>
    public Func<TemplateUseViewModel, bool> Templates { get; set; } = _ => false;

    /// <summary>What to do in the Card size window before pressing Change size (true) or Cancel (false).</summary>
    public Func<CardSizeViewModel, Task<bool>> CardSize { get; set; } = _ => Task.FromResult(false);

    public Task<bool> ChangeCardSizeAsync(CardSizeViewModel size)
    {
        Asked.Add(nameof(ChangeCardSizeAsync));
        return CardSize(size);
    }

    public Task<bool> ChooseTemplatesAsync(TemplateUseViewModel use)
    {
        Asked.Add(nameof(ChooseTemplatesAsync));
        return Task.FromResult(Templates(use));
    }

    public Task<bool> PickColourAsync(ColourPickerViewModel picker)
    {
        Asked.Add(nameof(PickColourAsync));
        return Task.FromResult(Colour(picker));
    }

    public Func<CardWindowViewModel, Task> Card { get; set; } = _ => Task.CompletedTask;

    /// <summary>What to do in the Save picture or Save turning card window before it closes.</summary>
    public Func<Save3DViewModel, Task> Save3D { get; set; } = _ => Task.CompletedTask;

    public async Task ShowSave3DAsync(Card3DViewModel card, Save3DViewModel save)
    {
        Asked.Add(nameof(ShowSave3DAsync));
        using (save)
        {
            await Save3D(save);
        }
    }

    public Task<string?> PickPictureToSaveAsync(string title, string suggestedName, string extension) => Answer(title, Files);

    /// <summary>The cards shown in 3D whose window is still open.</summary>
    public List<Card3DViewModel> In3D { get; } = [];

    public void ShowCard3D(Card3DViewModel card)
    {
        Asked.Add(nameof(ShowCard3D));
        if (!In3D.Contains(card))
        {
            In3D.Add(card);
            card.Gone += (_, _) => In3D.Remove(card);
        }
    }

    public async Task ShowCardAsync(CardWindowViewModel card)
    {
        Asked.Add(nameof(ShowCardAsync));
        using (card)
        {
            await Card(card);
        }
    }

    public Func<FindReplaceViewModel, Task> FindReplace { get; set; } = _ => Task.CompletedTask;

    public Task ShowFindReplaceAsync(FindReplaceViewModel find)
    {
        Asked.Add(nameof(ShowFindReplaceAsync));
        return FindReplace(find);
    }
}
