using CommunityToolkit.Mvvm.ComponentModel;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Services.Csv;

namespace Hammock.App.ViewModels;

/// <summary>What a column of the sheet holds, or that it is left out; <see cref="Type"/> is null for that.</summary>
internal sealed record SheetKind(string Label, FieldType? Type)
{
    public static IReadOnlyList<SheetKind> All { get; } =
        [.. Wording.AllTypes.Select(t => new SheetKind(Wording.Of(t), t)), new SheetKind(Strings.NewTemplate_LeaveOut, null)];
}

/// <summary>A column of the sheet in the New project window: what is in it, and the one thing to check, its kind.</summary>
internal sealed partial class SheetColumn : ObservableObject
{
    private readonly ImportColumn _column;

    public SheetColumn(ImportColumn column)
    {
        _column = column;
        _kind = SheetKind.All.First(k => k.Type == (column.IsNew ? column.NewType : null));
    }

    public string Header => _column.Header;

    public string Sample => _column.Sample;

    [ObservableProperty]
    private SheetKind _kind;

    partial void OnKindChanged(SheetKind value)
    {
        if (value is null)
        {
            return;
        }

        if (value.Type is { } type)
        {
            _column.NewType = type;
        }

        _column.Target = _column.Targets.First(t => t.Kind == (value.Type is null ? ColumnTarget.Ignore : ColumnTarget.NewField));
    }
}

/// <summary>Something a card can have, to tick in the New project window; for a choice, its choices are typed beside it.</summary>
internal sealed partial class IdeaField : ObservableObject
{
    private readonly Action _changed;
    private readonly FieldDef[] _fields;

    public IdeaField(string label, string hint, bool isOn, Action changed, params FieldDef[] fields)
    {
        Label = label;
        Hint = hint;
        _isOn = isOn;
        _changed = changed;
        _fields = fields;
        _choices = string.Join(", ", fields.SelectMany(f => f.Choices));
    }

    public string Label { get; }

    public string Hint { get; }

    /// <summary>A card can't do without it: its name.</summary>
    public bool IsFixed { get; init; }

    public bool CanTurnOff => !IsFixed;

    public bool HasChoices => _fields[0].HasChoices;

    public bool ShowsChoices => IsOn && HasChoices;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsChoices))]
    private bool _isOn;

    /// <summary>The choices, with commas between them.</summary>
    [ObservableProperty]
    private string _choices;

    /// <summary>The fields it adds to the project, none when it isn't ticked.</summary>
    public IEnumerable<FieldDef> Fields => !IsOn ? [] : HasChoices ? _fields.Select(f => f with { Choices = [.. ValueText.SplitChoices(Choices ?? "")] }) : _fields;

    partial void OnIsOnChanged(bool value) => _changed();

    partial void OnChoicesChanged(string value) => _changed();
}

/// <summary>One box of a card typed in the New project window.</summary>
internal sealed partial class IdeaCell : ObservableObject
{
    private readonly IdeaCard _card;

    public IdeaCell(IdeaCard card, FieldDef field, string text)
    {
        _card = card;
        Field = field;
        _text = field.HasChoices && !field.Choices.Contains(text) ? "" : text;
    }

    public FieldDef Field { get; }

    public string Label => Field.Name;

    public bool IsChoice => Field.HasChoices;

    public bool IsLong => Field.Type == FieldType.MultilineText;

    public bool IsShort => !IsChoice && !IsLong;

    public double Width => IsLong ? 300 : Field.Type == FieldType.Number ? 70 : 170;

    public IReadOnlyList<string> Choices => Field.Choices;

    [ObservableProperty]
    private string? _text;

    partial void OnTextChanged(string? value) => _card.Typed();
}

/// <summary>A card typed in the New project window.</summary>
internal sealed partial class IdeaCard(Action<IdeaCard> typed) : ObservableObject
{
    private readonly Dictionary<FieldId, string> _typed = [];

    public CardId Id { get; } = CardId.New();

    [ObservableProperty]
    private IReadOnlyList<IdeaCell> _cells = [];

    /// <summary>Shows a box for each of these fields; what was typed in one that comes back is still there.</summary>
    public void Show(IReadOnlyList<FieldDef> fields)
    {
        Keep();
        Cells = [.. fields.Select(f => new IdeaCell(this, f, _typed.GetValueOrDefault(f.Id, "")))];
    }

    public bool IsBlank => Cells.All(c => string.IsNullOrWhiteSpace(c.Text));

    public Card ToCard(SetId set) => Cells.Aggregate(new Card(Id, set, Card.Create(set).Values), (card, cell) =>
        card.With(cell.Field.Id, ValueText.FromText(cell.Text ?? "", cell.Field.Type, Wording.Culture, Wording.YesNo).Value));

    internal void Typed()
    {
        Keep();
        typed(this);
    }

    private void Keep()
    {
        foreach (var cell in Cells)
        {
            _typed[cell.Field.Id] = cell.Text ?? "";
        }
    }
}
