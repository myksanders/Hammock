using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>A field in the fields editor's list.</summary>
internal sealed record FieldItem(FieldId Id, string Name, string Type, bool HasChoices);

/// <summary>
/// Edits the game's fields and their choices. Changing a field's type shows what will happen to the cards
/// first; deleting a field or a choice says how many cards hold it. Every change is one undo step.
/// </summary>
internal sealed partial class FieldsEditorViewModel : ObservableObject, IDisposable
{
    private readonly ProjectCommands _commands;
    private readonly IDialogs _dialogs;
    private readonly Action<string> _showError;

    public FieldsEditorViewModel(ProjectCommands commands, IDialogs dialogs, Action<string> showError)
    {
        _commands = commands;
        _dialogs = dialogs;
        _showError = showError;
        _commands.Document.Changed += OnChanged;
        Refresh();
    }

    public ObservableCollection<FieldItem> Fields { get; } = [];

    public ObservableCollection<string> Choices { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(SelectedHasChoices))]
    private FieldItem? _selected;

    [ObservableProperty]
    private string? _selectedChoice;

    public bool HasSelection => Selected is not null;

    public bool SelectedHasChoices => Selected?.HasChoices == true;

    partial void OnSelectedChanged(FieldItem? value) => RefreshChoices();

    public void Dispose() => _commands.Document.Changed -= OnChanged;

    [RelayCommand]
    private async Task AddFieldAsync()
    {
        var name = await _dialogs.PromptAsync(Strings.Fields_AddTitle, Strings.Fields_Name, _commands.FreeFieldName(Strings.DefaultFieldName),
            n => Wording.Of(_commands.CheckFieldName(n)));
        if (name is null || await ChooseTypeAsync(Strings.Fields_AddTitle, null) is not { } type)
        {
            return;
        }

        if (Try(() => _commands.AddField(name, type)) )
        {
            Selected = Fields.LastOrDefault();
        }
    }

    [RelayCommand]
    private async Task RenameFieldAsync()
    {
        if (Selected is not { } f)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(Strings.Fields_RenameTitle, Strings.Fields_Name, f.Name, n => Wording.Of(_commands.CheckFieldName(n, f.Id)));
        if (name is not null)
        {
            Try(() => _commands.RenameField(f.Id, name));
        }
    }

    [RelayCommand]
    private async Task ChangeTypeAsync()
    {
        if (Selected is not { } f || _commands.Document.Current.Schema.Find(f.Id) is not { } field
            || await ChooseTypeAsync(Strings.Fields_ChangeTypeTitle, field.Type) is not { } type)
        {
            return;
        }

        var plan = FieldTypeChange.Plan(_commands.Document.Current, f.Id, type, Wording.Culture, Wording.YesNo);
        var lines = new List<string> { Wording.Format(Strings.Fields_ChangeTypeIntro, field.Name, Wording.Of(field.Type), Wording.Of(type), plan.Values.Count) };
        if (plan.Altered.Length > 0)
        {
            lines.Add(Wording.Format(Strings.Fields_ChangeTypeAltered, plan.Altered.Length));
        }

        if (plan.Lost.Length > 0)
        {
            lines.Add(Wording.Format(Strings.Fields_ChangeTypeLost, plan.Lost.Length));
        }

        var merges = plan.Suggestions.Select(m => Wording.Format(Strings.Fields_ChangeTypeMerge, string.Join(", ", m.From.Select(s => $"\"{s}\"")), m.Into)).ToList();
        lines.AddRange(merges);
        if (_commands.UsesBrokenBy(plan) is { Count: > 0 } uses)
        {
            lines.Add(WithUses(Strings.Fields_ChangeTypeUses, uses, undo: false));
        }

        lines.Add(Strings.Fields_ChangeTypeUndo);
        List<DialogOption> options = [new(Strings.Fields_ChangeTypeApply, IsDefault: merges.Count == 0)];
        if (merges.Count > 0)
        {
            options.Insert(0, new(Strings.Fields_ChangeTypeApplyMerge, IsDefault: true));
        }

        options.Add(new(Strings.Button_Cancel));
        var choice = await _dialogs.ChooseAsync(Strings.Fields_ChangeTypeTitle, string.Join("\n\n", lines), options);
        if (choice is not { } i || i == options.Count - 1)
        {
            return;
        }

        var final = merges.Count > 0 && i == 0 ? plan.WithMerges(plan.Suggestions) : plan;
        Try(() => _commands.ChangeFieldType(final));
    }

    [RelayCommand]
    private async Task DeleteFieldAsync()
    {
        if (Selected is not { } f)
        {
            return;
        }

        var count = _commands.CountValues(f.Id);
        var uses = _commands.UsesOf(f.Id);
        if (count > 0 || uses.Count > 0)
        {
            var message = count > 0 ? Wording.Format(Strings.Fields_DeleteMessage, f.Name, count) : Wording.Format(Strings.Fields_DeleteUsedMessage, f.Name);
            var choice = await _dialogs.ChooseAsync(Strings.Fields_DeleteTitle, WithUses(message, uses),
                [new(Strings.Fields_DeleteConfirm, IsDestructive: true), new(Strings.Button_Cancel, IsDefault: true)]);
            if (choice != 0)
            {
                return;
            }
        }

        Try(() => _commands.DeleteField(f.Id));
    }

    [RelayCommand]
    private void MoveFieldUp() => MoveField(-1);

    [RelayCommand]
    private void MoveFieldDown() => MoveField(+1);

    [RelayCommand]
    private async Task AddChoiceAsync()
    {
        if (Selected is not { HasChoices: true } f)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(Strings.Choices_AddTitle, Strings.Choices_Name, "", n => Wording.Of(_commands.CheckChoiceName(f.Id, n)));
        if (name is not null)
        {
            Try(() => _commands.AddChoice(f.Id, name));
        }
    }

    [RelayCommand]
    private async Task RenameChoiceAsync()
    {
        if (Selected is not { HasChoices: true } f || SelectedChoice is not { } c)
        {
            return;
        }

        var name = await _dialogs.PromptAsync(Strings.Choices_RenameTitle, Strings.Choices_Name, c, n => Wording.Of(_commands.CheckChoiceName(f.Id, n, c)));
        if (name is not null)
        {
            Try(() => _commands.RenameChoice(f.Id, c, name));
        }
    }

    [RelayCommand]
    private async Task RemoveChoiceAsync()
    {
        if (Selected is not { HasChoices: true } f || SelectedChoice is not { } c)
        {
            return;
        }

        var count = _commands.CountCardsUsing(f.Id, c);
        var uses = _commands.UsesOf(f.Id, c);
        if (count > 0 || uses.Count > 0)
        {
            var message = count > 0 ? Wording.Format(Strings.Choices_RemoveMessage, c, count) : Wording.Format(Strings.Choices_RemoveUsedMessage, c);
            var choice = await _dialogs.ChooseAsync(Strings.Choices_RemoveTitle, WithUses(message, uses),
                [new(Strings.Choices_RemoveConfirm, IsDestructive: true), new(Strings.Button_Cancel, IsDefault: true)]);
            if (choice != 0)
            {
                return;
            }
        }

        Try(() => _commands.RemoveChoice(f.Id, c));
    }

    [RelayCommand]
    private void MoveChoiceUp() => MoveChoice(-1);

    [RelayCommand]
    private void MoveChoiceDown() => MoveChoice(+1);

    private void MoveField(int by)
    {
        if (Selected is { } f && Fields.IndexOf(f) + by is var to && to >= 0 && to < Fields.Count)
        {
            Try(() => _commands.MoveField(f.Id, to));
        }
    }

    private void MoveChoice(int by)
    {
        if (Selected is { } f && SelectedChoice is { } c && Choices.IndexOf(c) + by is var to && to >= 0 && to < Choices.Count)
        {
            Try(() => _commands.MoveChoice(f.Id, c, to));
        }
    }

    private async Task<FieldType?> ChooseTypeAsync(string title, FieldType? current)
    {
        var types = Wording.AllTypes.Where(t => t != current).ToList();
        var choice = await _dialogs.ChooseAsync(title, Strings.Fields_ChooseType, [.. types.Select(t => new DialogOption(Wording.Of(t))), new DialogOption(Strings.Button_Cancel)]);
        return choice is { } i && i < types.Count ? types[i] : null;
    }

    // The message, then what templates and sets lose with the change, one per line.
    private static string WithUses(string message, IReadOnlyList<FieldUse> uses, bool undo = true)
    {
        if (uses.Count == 0)
        {
            return message;
        }

        var lines = uses.Select(u => "• " + FieldUseText.Of(u));
        var text = $"{message}\n\n{Strings.FieldUses_Intro}\n{string.Join('\n', lines)}";
        return undo ? $"{text}\n\n{Strings.FieldUses_Undo}" : text;
    }

    private bool Try(Action action)
    {
        try
        {
            action();
            return true;
        }
        catch (InvalidEditException)
        {
            _showError(Strings.Error_EditRefused);
            return false;
        }
    }

    private void OnChanged(object? sender, ChangeSet changes)
    {
        if (!changes.Fields.IsEmpty || changes.FieldOrderChanged)
        {
            Refresh();
        }
    }

    private void Refresh()
    {
        var selected = Selected?.Id;
        var choice = SelectedChoice;
        Fields.Clear();
        foreach (var f in _commands.Document.Current.Schema.Fields)
        {
            Fields.Add(new FieldItem(f.Id, f.Name, Wording.Of(f.Type), f.HasChoices));
        }

        Selected = Fields.FirstOrDefault(f => f.Id == selected);
        RefreshChoices();
        SelectedChoice = Choices.Contains(choice ?? "") ? choice : null;
    }

    private void RefreshChoices()
    {
        Choices.Clear();
        if (Selected is { } f && _commands.Document.Current.Schema.Find(f.Id) is { } field)
        {
            foreach (var c in field.Choices)
            {
                Choices.Add(c);
            }
        }
    }
}
