using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Resources;
using Hammock.Model;

namespace Hammock.App.ViewModels;

/// <summary>
/// The form for the selected cards: one editor per field. With several cards selected it edits them all at
/// once (bulk edit): a field whose cards disagree shows "Several values" until it's given one.
/// </summary>
internal sealed partial class CardDetailViewModel(ProjectViewModel project) : ObservableObject
{
    public ObservableCollection<FieldEditor> Editors { get; } = [];

    [ObservableProperty]
    private string _heading = Strings.Detail_NoSelection;

    [ObservableProperty]
    private bool _hasSelection;

    public void Refresh()
    {
        var p = project.Document.Current;
        var cards = project.Grid.Selection.Where(p.Cards.ContainsKey).Select(id => p.Cards[id]).ToList();
        HasSelection = cards.Count > 0;
        Heading = cards.Count switch
        {
            0 => Strings.Detail_NoSelection,
            1 => Strings.Detail_OneCard,
            _ => Text.Format(Strings.Detail_SeveralCards, cards.Count),
        };

        if (!Editors.Select(e => e.Field).SequenceEqual(p.Schema.Fields))
        {
            Editors.Clear();
            foreach (var field in p.Schema.Fields)
            {
                Editors.Add(FieldEditor.For(field, project));
            }
        }

        foreach (var editor in Editors)
        {
            editor.Load(cards);
        }
    }
}

/// <summary>An editor for one field of the selected cards.</summary>
internal abstract partial class FieldEditor(FieldDef field, ProjectViewModel project) : ObservableObject
{
    private IReadOnlyList<CardId> _cards = [];
    private bool _loading;

    public FieldDef Field { get; } = field;

    public string Name => Field.Name;

    /// <summary>True when the selected cards hold different values in this field.</summary>
    [ObservableProperty]
    private bool _isMixed;

    public string MixedHint => IsMixed ? Strings.Detail_SeveralValues : "";

    partial void OnIsMixedChanged(bool value) => OnPropertyChanged(nameof(MixedHint));

    public static FieldEditor For(FieldDef field, ProjectViewModel project) => field.Type switch
    {
        FieldType.Choice => new ChoiceEditor(field, project),
        FieldType.MultiChoice => new MultiChoiceEditor(field, project),
        FieldType.YesNo => new YesNoEditor(field, project),
        _ => new TextEditor(field, project),
    };

    public void Load(IReadOnlyList<Card> cards)
    {
        _cards = [.. cards.Select(c => c.Id)];
        var values = cards.Select(c => c.Get(Field.Id)).ToList();
        _loading = true;
        try
        {
            IsMixed = values.Distinct().Count() > 1;
            Show(IsMixed ? null : values.FirstOrDefault());
        }
        finally
        {
            _loading = false;
        }
    }

    protected abstract void Show(FieldValue? value);

    protected void CommitText(string text)
    {
        if (!_loading && _cards.Count > 0)
        {
            project.SetFromText(_cards, Field.Id, text);
        }
    }

    protected void Commit(FieldValue? value)
    {
        if (!_loading && _cards.Count > 0)
        {
            project.SetValue(_cards, Field.Id, value);
        }
    }
}

/// <summary>Text, multi-line text and numbers (with placeholders): typed, saved when the box loses focus.</summary>
internal sealed partial class TextEditor(FieldDef field, ProjectViewModel project) : FieldEditor(field, project)
{
    [ObservableProperty]
    private string _text = "";

    public bool IsMultiline => Field.Type == FieldType.MultilineText;

    partial void OnTextChanged(string value) => CommitText(value);

    protected override void Show(FieldValue? value) => Text = ViewModels.Text.Of(value);
}

/// <summary>One choice from the field's list, or none.</summary>
internal sealed partial class ChoiceEditor(FieldDef field, ProjectViewModel project) : FieldEditor(field, project)
{
    public IReadOnlyList<string> Options { get; } = ["", .. field.Choices];

    [ObservableProperty]
    private string? _selected;

    partial void OnSelectedChanged(string? value) => Commit(string.IsNullOrEmpty(value) ? null : new ChoiceValue(value));

    protected override void Show(FieldValue? value) => Selected = (value as ChoiceValue)?.Choice ?? "";
}

/// <summary>A box per choice; ticking one adds it to every selected card.</summary>
internal sealed partial class MultiChoiceEditor : FieldEditor
{
    public MultiChoiceEditor(FieldDef field, ProjectViewModel project)
        : base(field, project) => Options = [.. field.Choices.Select(c => new ChoiceOption(c, this))];

    public IReadOnlyList<ChoiceOption> Options { get; }

    protected override void Show(FieldValue? value)
    {
        var chosen = (value as MultiChoiceValue)?.Choices ?? [];
        foreach (var option in Options)
        {
            option.Load(chosen.Contains(option.Choice));
        }
    }

    internal void Toggled() =>
        Commit(new MultiChoiceValue([.. Options.Where(o => o.IsChecked).Select(o => o.Choice)]));
}

internal sealed partial class ChoiceOption(string choice, MultiChoiceEditor editor) : ObservableObject
{
    private bool _loading;

    public string Choice { get; } = choice;

    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value)
    {
        if (!_loading)
        {
            editor.Toggled();
        }
    }

    public void Load(bool value)
    {
        _loading = true;
        IsChecked = value;
        _loading = false;
    }
}

/// <summary>Yes, no, or (for several cards that disagree) undecided.</summary>
internal sealed partial class YesNoEditor(FieldDef field, ProjectViewModel project) : FieldEditor(field, project)
{
    [ObservableProperty]
    private bool? _isChecked;

    partial void OnIsCheckedChanged(bool? value) => Commit(value is { } v ? new YesNoValue(v) : null);

    protected override void Show(FieldValue? value) => IsChecked = (value as YesNoValue)?.Value;
}
