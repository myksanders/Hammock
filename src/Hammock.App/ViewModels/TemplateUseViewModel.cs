using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>What a template list in the Templates for cards window can choose.</summary>
internal enum TemplateOptionKind
{
    /// <summary>One of the project's templates, or one this window will make.</summary>
    Template,

    /// <summary>The template every other card has.</summary>
    SameAsOthers,

    /// <summary>No template: the cards aren't drawn.</summary>
    None,

    /// <summary>A new template, copied from the one every other card has.</summary>
    NewCopy,
}

/// <summary>One line of a template list.</summary>
internal sealed record TemplateOption(TemplateOptionKind Kind, TemplateId? Id, string Label);

/// <summary>
/// A list to choose a template from, with how many cards it decides. The window fills the list anew after every choice,
/// since choosing can make a template the others should offer.
/// </summary>
internal abstract partial class TemplatePicker(TemplateUseViewModel owner) : ObservableObject
{
    private bool _loading;

    protected TemplateUseViewModel Owner { get; } = owner;

    [ObservableProperty]
    private IReadOnlyList<TemplateOption> _choices = [];

    [ObservableProperty]
    private TemplateOption? _choice;

    [ObservableProperty]
    private string _count = "";

    /// <summary>The chosen template; null for none, or the same as every other card.</summary>
    public TemplateId? Template { get; set; }

    /// <summary>What a template made from this list is called.</summary>
    public abstract string NewName { get; }

    /// <summary>What the list offers when no template is chosen.</summary>
    protected abstract TemplateOption? Empty { get; }

    public void Load(IReadOnlyList<TemplateOption> templates, TemplateOption newCopy, int cards)
    {
        _loading = true;
        try
        {
            IReadOnlyList<TemplateOption> choices = Empty is { } empty ? [empty, .. templates, newCopy] : [.. templates, newCopy];
            if (!choices.SequenceEqual(Choices))
            {
                Choices = choices;
            }

            Choice = Template is { } id ? Choices.FirstOrDefault(c => c.Id == id) : Empty is null ? null : Choices[0];
            Count = Wording.Cards(cards);
        }
        finally
        {
            _loading = false;
        }
    }

    partial void OnChoiceChanged(TemplateOption? value)
    {
        if (!_loading && value is not null)
        {
            Template = value.Kind == TemplateOptionKind.NewCopy ? Owner.MakeCopy(NewName) : value.Id;
            Owner.Refresh();
        }
    }
}

/// <summary>The template for cards with one value of the chosen field, e.g. Spell.</summary>
internal sealed class ValueRow(TemplateUseViewModel owner, FieldValue value, string label) : TemplatePicker(owner)
{
    public FieldValue Value { get; } = value;

    public string Label { get; } = label;

    public override string NewName => Label;

    protected override TemplateOption Empty => new(TemplateOptionKind.SameAsOthers, null, Strings.Templates_SameAsOthers);
}

/// <summary>The template for every card nothing else decides.</summary>
internal sealed class EveryOtherRow(TemplateUseViewModel owner) : TemplatePicker(owner)
{
    public override string NewName => Strings.Design_DefaultTemplateName;

    protected override TemplateOption Empty => new(TemplateOptionKind.None, null, Strings.Templates_None);
}

/// <summary>
/// An exception: cards that meet its conditions use its template, whatever their value of the chosen field. One without
/// conditions, or without a template, does nothing yet, and isn't kept.
/// </summary>
internal sealed partial class ExceptionRow(TemplateUseViewModel owner, ValueList<Clause> when) : TemplatePicker(owner), IConditionEditor
{
    private ValueList<Clause> _when = when;

    public ObservableCollection<ClauseRow> Clauses { get; } = [];

    public IReadOnlyList<FieldChoice> Fields => Owner.AllFields;

    public Project Project => Owner.Project;

    public override string NewName => Strings.Templates_ExceptionName;

    protected override TemplateOption? Empty => null;

    /// <summary>The rule it stands for, or null while it does nothing.</summary>
    public TemplateRule? Rule => !_when.IsEmpty && Template is { } id ? new TemplateRule(new Condition(_when), id) : null;

    /// <summary>What it still needs before it does anything, or null.</summary>
    public string? Missing => _when.IsEmpty ? Strings.Templates_NeedsCondition : Template is null ? Strings.Templates_NeedsTemplate : null;

    [RelayCommand]
    private void AddCondition()
    {
        if (Fields is [{ Id: { } field }, ..])
        {
            _when = _when.Add(new Clause(field, Test.IsNotEmpty, []));
            Owner.Refresh();
        }
    }

    [RelayCommand]
    private void Remove() => Owner.RemoveException(this);

    [RelayCommand]
    private void MoveUp() => Owner.MoveException(this, -1);

    public bool SetClause(int index, Clause clause)
    {
        if (index >= _when.Count)
        {
            return false;
        }

        _when = _when.SetItem(index, clause);
        Owner.Refresh();
        return true;
    }

    public void RemoveClause(int index)
    {
        if (index < _when.Count)
        {
            _when = _when.RemoveAt(index);
            Owner.Refresh();
        }
    }

    public void ShowProblem(string? problem) => Owner.Problem = problem;

    public void LoadClauses()
    {
        if (Clauses.Count != _when.Count)
        {
            Clauses.Clear();
            for (var i = 0; i < _when.Count; i++)
            {
                Clauses.Add(new ClauseRow(this, i));
            }
        }

        for (var i = 0; i < _when.Count; i++)
        {
            Clauses[i].Load(_when[i]);
        }

        OnPropertyChanged(nameof(Missing));
    }
}

/// <summary>
/// The Templates for cards window (ADR 0054): which template each card of a set is drawn with. A template for each value of a
/// field, normally Type, one for every other card, and exceptions that come before both. Nothing changes until OK, which
/// also makes the new templates asked for here.
/// </summary>
internal sealed partial class TemplateUseViewModel : ObservableObject
{
    private readonly CardSet _set;
    private readonly IReadOnlyList<Card> _cards;
    private readonly List<TemplateCopy> _copies = [];
    private readonly Dictionary<FieldId, IReadOnlyList<ValueRow>> _rows = [];
    private bool _loading;

    public TemplateUseViewModel(Project project, CardSet set)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(set);
        Project = project;
        _set = set;
        _cards = [.. project.CardsIn(set.Id)];
        AllFields = [.. project.Schema.Fields.Select(f => new FieldChoice(f.Id, f.Name))];
        Fields = [.. project.Schema.Fields.Where(f => TemplateUse.CanChooseBy(f) && TemplateUse.ValuesOf(f).Count > 0).Select(f => new FieldChoice(f.Id, f.Name))];
        EveryOther = new EveryOtherRow(this);

        var use = TemplateUse.Of(set, project.Schema);
        EveryOther.Template = use.EveryOther;
        foreach (var rule in use.Exceptions)
        {
            Exceptions.Add(new ExceptionRow(this, rule.When.AllOf) { Template = rule.Template });
        }

        _loading = true;
        ChooseBy = Fields.FirstOrDefault(f => f.Id == (use.ChooseBy ?? TemplateUse.FieldToStartWith(project.Schema))) ?? (Fields is [var first, ..] ? first : null);
        _loading = false;
        foreach (var row in RowsOf(ChooseBy))
        {
            row.Template = use.ByValue.FirstOrDefault(b => b.Value == row.Value)?.Template;
        }

        Refresh();
    }

    public Project Project { get; }

    public string Title => Wording.Format(Strings.Templates_WindowTitle, _set.Name);

    /// <summary>Every field, for an exception's conditions.</summary>
    public IReadOnlyList<FieldChoice> AllFields { get; }

    /// <summary>The fields templates can be chosen by.</summary>
    public IReadOnlyList<FieldChoice> Fields { get; }

    public bool HasFields => Fields.Count > 0;

    [ObservableProperty]
    private FieldChoice? _chooseBy;

    /// <summary>A row for each value of the chosen field.</summary>
    [ObservableProperty]
    private IReadOnlyList<ValueRow> _values = [];

    public EveryOtherRow EveryOther { get; }

    public ObservableCollection<ExceptionRow> Exceptions { get; } = [];

    /// <summary>Why the last thing typed wasn't used, or null.</summary>
    [ObservableProperty]
    private string? _problem;

    /// <summary>How the set's cards choose their templates once OK is pressed.</summary>
    public TemplateUse Result => new(
        EveryOther.Template,
        ChooseBy?.Id,
        [.. Values.Where(r => r.Template is not null).Select(r => new ValueTemplate(r.Value, r.Template!.Value))],
        [.. Exceptions.Select(e => e.Rule).OfType<TemplateRule>()]);

    /// <summary>The new templates <see cref="Result"/> uses, to be made on OK.</summary>
    public IReadOnlyList<TemplateCopy> Copies
    {
        get
        {
            var used = Result.Apply(_set).Templates.ToHashSet();
            return [.. _copies.Where(c => used.Contains(c.Id))];
        }
    }

    partial void OnChooseByChanged(FieldChoice? value)
    {
        if (!_loading)
        {
            Refresh();
        }
    }

    // A field's rows are kept while another is tried, so going back finds them as they were.
    private IReadOnlyList<ValueRow> RowsOf(FieldChoice? field)
    {
        if (field?.Id is not { } id || Project.Schema.Find(id) is not { } def)
        {
            return [];
        }

        if (!_rows.TryGetValue(id, out var rows))
        {
            // Yes and No would say little on their own.
            _rows[id] = rows = [.. TemplateUse.ValuesOf(def).Select(v => new ValueRow(this, v,
                v is ChoiceValue c ? c.Choice : Wording.Format(Strings.Templates_YesNoValue, def.Name, Wording.Of(v))))];
        }

        return rows;
    }

    [RelayCommand]
    private void AddException()
    {
        // It starts with a condition that reads as one, on the chosen field, for the person to change.
        ValueList<Clause> when = Values is [var first, ..] && ChooseBy?.Id is { } field ? [Clause.Is(field, first.Value)] : [];
        Exceptions.Add(new ExceptionRow(this, when));
        Refresh();
    }

    public void RemoveException(ExceptionRow row)
    {
        Problem = null;
        Exceptions.Remove(row);
        Refresh();
    }

    public void MoveException(ExceptionRow row, int by)
    {
        var from = Exceptions.IndexOf(row);
        if (from >= 0 && from + by is var to && to >= 0 && to < Exceptions.Count)
        {
            Exceptions.Move(from, to);
            Refresh();
        }
    }

    /// <summary>Adds a template to make on OK: a copy of the one every other card has, or an empty one when they have none.</summary>
    public TemplateId MakeCopy(string name)
    {
        var copy = new TemplateCopy(TemplateId.New(), CopyFrom, FreeName(name));
        _copies.Add(copy);
        return copy.Id;
    }

    // What "New copy" copies. A template this window will make is a copy itself, so its original stands in for it.
    private TemplateId? CopyFrom => EveryOther.Template is { } id ? _copies.FirstOrDefault(c => c.Id == id) is { } copy ? copy.Of : id : null;

    private string FreeName(string wanted)
    {
        var taken = Project.Templates.Values.Select(t => t.Name).Concat(_copies.Select(c => c.Name)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var name = wanted.Trim();
        for (var n = 2; taken.Contains(name); n++)
        {
            name = $"{wanted.Trim()} {n}";
        }

        return name;
    }

    /// <summary>Fills every list and count anew from what is chosen.</summary>
    public void Refresh()
    {
        Values = RowsOf(ChooseBy);
        var templates = Project.Templates.Values.Where(t => !Project.IsBack(t.Id))
            .Select(t => new TemplateOption(TemplateOptionKind.Template, t.Id, t.Name))
            .Concat(_copies.Select(c => new TemplateOption(TemplateOptionKind.Template, c.Id, Wording.Format(Strings.Templates_New, c.Name))))
            .OrderBy(t => t.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
        var newCopy = new TemplateOption(TemplateOptionKind.NewCopy, null, CopyFrom is { } from && Project.FindTemplate(from) is { } original
            ? Wording.Format(Strings.Templates_NewCopyOf, original.Name)
            : Strings.Templates_NewEmpty);

        // As when cards are drawn: exceptions first, then values. A value without a template of its own shows how many cards
        // have it, and they count among every other card.
        var left = _cards.ToList();
        foreach (var row in Exceptions)
        {
            var mine = row.Rule is { } rule ? left.Where(rule.When.Matches).ToHashSet() : [];
            left.RemoveAll(mine.Contains);
            row.LoadClauses();
            row.Load(templates, newCopy, mine.Count);
        }

        foreach (var row in Values)
        {
            var mine = left.Where(c => c.Get(ChooseBy!.Id!.Value) == row.Value).ToHashSet();
            row.Load(templates, newCopy, mine.Count);
            if (row.Template is not null)
            {
                left.RemoveAll(mine.Contains);
            }
        }

        EveryOther.Load(templates, newCopy, left.Count);
    }
}
