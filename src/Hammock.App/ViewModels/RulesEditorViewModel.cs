using System.Collections.Immutable;
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>A variant rule in the editor's list: its number, what it looks for, and how many cards it matches.</summary>
internal sealed record RuleItem(int Index, string Number, string When, string Then, string Matches);

/// <summary>A card a rule matches, which can be shown on the canvas.</summary>
internal sealed record MatchedCard(CardId Id, string Label);

/// <summary>A test the rules editor offers for a field, e.g. "is" or "is at least".</summary>
internal sealed record TestChoice(Test Test, string Label);

/// <summary>A layer a rule can change, indented as in the layers panel.</summary>
internal sealed record LayerChoice(LayerId Id, string Label);

/// <summary>What a rule's change does to its layer.</summary>
internal enum ChangeKind
{
    Hide,
    Show,
    Opacity,
    Fill,
    NoFill,
    Outline,
    TextColour,
    Finish,
}

/// <summary>A kind of change the editor offers for a layer.</summary>
internal sealed record ChangeKindChoice(ChangeKind Kind, string Label);

/// <summary>
/// The variant rules of a template (ADR 0017, step 8): <c>when</c> a card's fields pass every condition, <c>then</c>
/// change layers. Every change applies at once as one undo step, so the canvas behind shows it with the preview card.
/// Conditions are always complete: a field starts at "is not empty", and a test that needs a value the editor can't
/// choose (words, a number) waits for one before it applies. Each rule shows which cards it matches: the cards drawn
/// with this template, or the open set's cards when no set uses it yet.
/// </summary>
internal sealed partial class RulesEditorViewModel : ObservableObject, IDisposable, IConditionEditor
{
    private readonly DesignViewModel _design;
    private readonly TemplateId _template;
    private bool _refreshing;

    public RulesEditorViewModel(DesignViewModel design, TemplateId template)
    {
        _design = design;
        _template = template;
        Document.Changed += OnChanged;
        Refresh();
        Selected = Rules.FirstOrDefault();
    }

    private Model.Editing.Document Document => _design.Owner.Document;

    private Project Current => Document.Current;

    private Template? Template => Current.FindTemplate(_template);

    private ValueList<VariantRule> Saved => Template?.Rules ?? [];

    public string Title => Wording.Format(Strings.Rules_WindowTitle, Template?.Name ?? "");

    public ObservableCollection<RuleItem> Rules { get; } = [];

    public ObservableCollection<ClauseRow> Clauses { get; } = [];

    public ObservableCollection<ChangeRow> Changes { get; } = [];

    public ObservableCollection<MatchedCard> Matches { get; } = [];

    /// <summary>The fields a condition can look at.</summary>
    public IReadOnlyList<FieldChoice> Fields { get; private set; } = [];

    /// <summary>The layers a change can be made to, top of the drawing first.</summary>
    public IReadOnlyList<LayerChoice> Layers { get; private set; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection))]
    private RuleItem? _selected;

    [ObservableProperty]
    private string _matchSummary = "";

    /// <summary>Why the last thing typed wasn't used, or null.</summary>
    [ObservableProperty]
    private string? _problem;

    public bool HasSelection => Selected is not null;

    public bool HasRules => Rules.Count > 0;

    public bool HasNoConditions => HasSelection && Clauses.Count == 0;

    public bool HasNoChanges => HasSelection && Changes.Count == 0;

    public Project Project => Current;

    partial void OnSelectedChanged(RuleItem? value)
    {
        if (!_refreshing)
        {
            Problem = null;
            RefreshRule();
        }
    }

    public void Dispose() => Document.Changed -= OnChanged;

    // --- Rules ---

    [RelayCommand]
    private void AddRule()
    {
        if (Commit(EditLabels.AddRule, Saved.Add(new VariantRule(Condition.Always, []))))
        {
            Selected = Rules.LastOrDefault();
        }
    }

    [RelayCommand]
    private void DeleteRule()
    {
        if (Selected is { } rule && rule.Index < Saved.Count)
        {
            var index = rule.Index;
            if (Commit(EditLabels.DeleteRule, Saved.RemoveAt(index)))
            {
                Selected = Rules.Count == 0 ? null : Rules[Math.Min(index, Rules.Count - 1)];
            }
        }
    }

    [RelayCommand]
    private void MoveRuleUp() => MoveRule(-1);

    [RelayCommand]
    private void MoveRuleDown() => MoveRule(+1);

    private void MoveRule(int by)
    {
        if (Selected is not { } rule || rule.Index + by is var to && (to < 0 || to >= Saved.Count))
        {
            return;
        }

        var moved = Saved[rule.Index];
        if (Commit(EditLabels.MoveRule, Saved.RemoveAt(rule.Index).Insert(to, moved)))
        {
            Selected = Rules[to];
        }
    }

    // --- Conditions ---

    [RelayCommand]
    private void AddCondition()
    {
        if (Current.Schema.Fields.FirstOrDefault() is { } field && SelectedRule is { } rule)
        {
            ReplaceRule(rule with { When = new Condition(rule.When.AllOf.Add(new Clause(field.Id, Test.IsNotEmpty, []))) });
        }
    }

    /// <summary>Takes away the condition at <paramref name="index"/>.</summary>
    public void RemoveClause(int index)
    {
        if (SelectedRule is { } rule && index < rule.When.AllOf.Count)
        {
            ReplaceRule(rule with { When = new Condition(rule.When.AllOf.RemoveAt(index)) });
        }
    }

    /// <summary>Puts a finished condition in place of the one at <paramref name="index"/>; false when it's refused.</summary>
    public bool SetClause(int index, Clause clause)
    {
        if (SelectedRule is not { } rule || index >= rule.When.AllOf.Count)
        {
            return false;
        }

        return ReplaceRule(rule with { When = new Condition(rule.When.AllOf.SetItem(index, clause)) });
    }

    // --- Changes ---

    [RelayCommand]
    private void AddChange()
    {
        if (Layers.Count > 0 && Layers[0] is var layer && SelectedRule is { } rule)
        {
            ReplaceRule(rule with { Changes = rule.Changes.Add(new ShowLayer(layer.Id, false)) });
        }
    }

    [RelayCommand]
    private void RemoveChange(ChangeRow? row)
    {
        if (row is not null && SelectedRule is { } rule && row.Index < rule.Changes.Count)
        {
            ReplaceRule(rule with { Changes = rule.Changes.RemoveAt(row.Index) });
        }
    }

    internal bool SetChange(int index, LayerChange change)
    {
        if (SelectedRule is not { } rule || index >= rule.Changes.Count)
        {
            return false;
        }

        return ReplaceRule(rule with { Changes = rule.Changes.SetItem(index, change) });
    }

    internal Layer? FindLayer(LayerId id) => Template?.FindLayer(id);

    // --- Matching cards ---

    [RelayCommand]
    private void ShowCard(MatchedCard? card)
    {
        if (card is not null)
        {
            _design.TryOnTemplate(card.Id);
        }
    }

    public void ShowProblem(string? problem) => Problem = problem;

    private VariantRule? SelectedRule => Selected is { } s && s.Index < Saved.Count ? Saved[s.Index] : null;

    private bool ReplaceRule(VariantRule rule) =>
        Selected is { } s && Commit(EditLabels.EditRule, Saved.SetItem(s.Index, rule));

    private bool Commit(string label, ValueList<VariantRule> rules)
    {
        Problem = null;
        return _design.Owner.Try(() => _design.Owner.Session.Templates.SetRules(label, _template, rules));
    }

    private void OnChanged(object? sender, Model.Editing.ChangeSet changes) => Refresh();

    /// <summary>The cards the rules are tried on: those drawn with this template, or the open set's when no set uses it.</summary>
    private List<Card> Cards()
    {
        var drawn = Current.Cards.Values
            .Where(c => Current.FindSet(c.Set) is { } set && set.TemplateFor(c) == _template)
            .ToList();
        if (drawn.Count > 0)
        {
            return drawn;
        }

        return [.. _design.TemplateCards]; // a back's are its front's
    }

    private void Refresh()
    {
        if (Template is not { } template)
        {
            Rules.Clear();
            Clauses.Clear();
            Changes.Clear();
            return;
        }

        _refreshing = true;
        try
        {
            Fields = [.. Current.Schema.Fields.Select(f => new FieldChoice(f.Id, f.Name))];
            Layers = LayerChoices(template);
            OnPropertyChanged(nameof(Fields));
            OnPropertyChanged(nameof(Layers));
            OnPropertyChanged(nameof(Title));

            var cards = Cards();
            var items = template.Rules.Select((rule, i) => new RuleItem(
                i,
                Wording.Format(Strings.Rules_Number, i + 1),
                RuleText.When(rule.When, Current.Schema),
                rule.Changes.Count == 0 ? Strings.Rules_NoChanges : Wording.Format(rule.Changes.Count == 1 ? Strings.Rules_OneChange : Strings.Rules_Changes, rule.Changes.Count),
                Wording.Format(Strings.Rules_MatchCount, cards.Count(rule.When.Matches), cards.Count))).ToList();
            var index = Selected?.Index;
            if (!items.SequenceEqual(Rules))
            {
                Rules.Clear();
                foreach (var item in items)
                {
                    Rules.Add(item);
                }
            }

            Selected = index is { } i && i < Rules.Count ? Rules[i] : null;
            OnPropertyChanged(nameof(HasRules));
        }
        finally
        {
            _refreshing = false;
        }

        RefreshRule();
    }

    private void RefreshRule()
    {
        var rule = SelectedRule;
        var clauses = rule?.When.AllOf ?? [];
        if (Clauses.Count != clauses.Count)
        {
            Clauses.Clear();
            for (var i = 0; i < clauses.Count; i++)
            {
                Clauses.Add(new ClauseRow(this, i));
            }
        }

        for (var i = 0; i < clauses.Count; i++)
        {
            Clauses[i].Load(clauses[i]);
        }

        var changes = rule?.Changes ?? [];
        if (Changes.Count != changes.Count)
        {
            Changes.Clear();
            for (var i = 0; i < changes.Count; i++)
            {
                Changes.Add(new ChangeRow(this, i));
            }
        }

        for (var i = 0; i < changes.Count; i++)
        {
            Changes[i].Load(changes[i]);
        }

        Matches.Clear();
        if (rule is not null)
        {
            var cards = Cards();
            var labels = _design.PreviewCards.ToDictionary(p => p.Id, p => p.Label);
            var matched = cards.Where(rule.When.Matches).ToList();
            foreach (var card in matched)
            {
                Matches.Add(new MatchedCard(card.Id, labels.TryGetValue(card.Id, out var label) ? label : RuleText.CardLabel(card, Current.Schema)));
            }

            MatchSummary = Wording.Format(Strings.Rules_MatchSummary, matched.Count, cards.Count);
        }
        else
        {
            MatchSummary = "";
        }

        OnPropertyChanged(nameof(HasNoConditions));
        OnPropertyChanged(nameof(HasNoChanges));
    }

    private static List<LayerChoice> LayerChoices(Template template)
    {
        var choices = new List<LayerChoice>();
        void Add(ValueList<Layer> layers, int depth)
        {
            for (var i = layers.Count - 1; i >= 0; i--)
            {
                choices.Add(new LayerChoice(layers[i].Id, new string(' ', depth * 3) + layers[i].Name));
                Add(layers[i].Children, depth + 1);
            }
        }

        Add(template.Layers, 0);
        return choices;
    }
}

/// <summary>
/// One condition of the selected rule: a field, a test, and the value(s) it compares with. Choices and yes/no are
/// picked from a list; words and numbers are typed, and apply when the box is left or on Enter. Several values for
/// "is one of" are separated with commas (semicolons for numbers where a comma is the decimal mark).
/// </summary>
internal sealed partial class ClauseRow(IConditionEditor owner, int index) : ObservableObject
{
    private bool _loading;
    private FieldDef? _field;

    public int Index { get; } = index;

    public IReadOnlyList<FieldChoice> Fields => owner.Fields;

    [ObservableProperty]
    private FieldChoice? _chosenField;

    [ObservableProperty]
    private IReadOnlyList<TestChoice> _tests = [];

    [ObservableProperty]
    private TestChoice? _test;

    /// <summary>The values to pick from: a choice field's choices, or yes and no.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _values = [];

    [ObservableProperty]
    private string? _value;

    /// <summary>What is typed for words and numbers.</summary>
    [ObservableProperty]
    private string _text = "";

    [ObservableProperty]
    private bool _picksValue;

    [ObservableProperty]
    private bool _typesValue;

    /// <summary>The test needs a value that hasn't been typed yet, so the condition doesn't apply yet.</summary>
    [ObservableProperty]
    private bool _waiting;

    public string Hint => Test?.Test is Model.Templates.Test.IsOneOf ? Wording.Format(Strings.Rules_ValuesHint, Separator) : Strings.Rules_ValueHint;

    [RelayCommand]
    private void Remove() => owner.RemoveClause(Index);

    private char Separator => _field?.Type == FieldType.Number && Wording.Culture.NumberFormat.NumberDecimalSeparator == "," ? ';' : ',';

    public void Load(Clause clause)
    {
        _loading = true;
        try
        {
            _field = owner.Project.Schema.Find(clause.Field);
            ChosenField = Fields.FirstOrDefault(f => f.Id == clause.Field);
            Tests = _field is null ? [] : [.. Clause.TestsFor(_field.Type).Select(t => new TestChoice(t, RuleText.Of(t)))];
            Test = Tests.FirstOrDefault(t => t.Test == clause.Test);
            Show(clause.Values);
            Waiting = false;
        }
        finally
        {
            _loading = false;
        }
    }

    partial void OnChosenFieldChanged(FieldChoice? value)
    {
        if (_loading || value?.Id is not { } id)
        {
            return;
        }

        // A field starts at "is not empty", which needs nothing more and fits every type.
        owner.SetClause(Index, new Clause(id, Model.Templates.Test.IsNotEmpty, []));
    }

    partial void OnTestChanged(TestChoice? value)
    {
        if (_loading || value is null || _field is null)
        {
            return;
        }

        OnPropertyChanged(nameof(Hint));
        var test = value.Test;
        if (test is Model.Templates.Test.IsEmpty or Model.Templates.Test.IsNotEmpty)
        {
            owner.SetClause(Index, new Clause(_field.Id, test, []));
            return;
        }

        // Keep what is there if it still fits; otherwise pick the first choice, or wait for a typed value.
        var picks = Picks(_field);
        if (picks.Count > 0 && test != Model.Templates.Test.IsOneOf)
        {
            owner.SetClause(Index, new Clause(_field.Id, test, [ValueOf(_field, picks[0])!]));
            return;
        }

        if (Parse(_field, test, Text) is { } values && new Clause(_field.Id, test, values) is var clause && clause.ProblemWith(_field) is null)
        {
            owner.SetClause(Index, clause);
            return;
        }

        if (test == Model.Templates.Test.IsOneOf && picks.Count > 0 && _field.HasChoices)
        {
            owner.SetClause(Index, new Clause(_field.Id, test, [new ChoiceValue(_field.Choices[0])]));
            return;
        }

        _loading = true;
        PicksValue = false;
        TypesValue = true;
        Text = "";
        Waiting = true;
        _loading = false;
    }

    partial void OnValueChanged(string? value)
    {
        if (!_loading && value is not null && _field is not null && Test is { } test && ValueOf(_field, value) is { } v)
        {
            owner.SetClause(Index, new Clause(_field.Id, test.Test, [v]));
        }
    }

    /// <summary>Applies what is typed, when it fits the field; otherwise says why not and keeps the rule as it was.</summary>
    public void CommitText()
    {
        if (_field is null || Test is not { } test || !TypesValue)
        {
            return;
        }

        var clause = Parse(_field, test.Test, Text) is { } values ? new Clause(_field.Id, test.Test, values) : null;
        if (clause is null || clause.ProblemWith(_field) is not null)
        {
            owner.ShowProblem(Wording.Format(Strings.Rules_BadValue, Text.Trim(), _field.Name));
            return;
        }

        owner.ShowProblem(null);
        owner.SetClause(Index, clause);
    }

    private void Show(ValueList<FieldValue> values)
    {
        var test = Test?.Test;
        var none = test is Model.Templates.Test.IsEmpty or Model.Templates.Test.IsNotEmpty or null;
        var picks = _field is null ? [] : Picks(_field);
        PicksValue = !none && picks.Count > 0 && test != Model.Templates.Test.IsOneOf;
        TypesValue = !none && !PicksValue;
        Values = picks;
        Value = PicksValue && values.Count > 0 ? Words(values[0]) : null;
        Text = TypesValue ? string.Join(Separator + " ", values.Select(Words)) : "";
        OnPropertyChanged(nameof(Hint));
    }

    private static ImmutableList<string> Picks(FieldDef field) => field.Type switch
    {
        FieldType.Choice or FieldType.MultiChoice => field.Choices,
        FieldType.YesNo => [Strings.Yes, Strings.No],
        _ => [],
    };

    private static FieldValue? ValueOf(FieldDef field, string picked) => field.Type switch
    {
        FieldType.YesNo => new YesNoValue(picked == Strings.Yes),
        FieldType.Choice or FieldType.MultiChoice => new ChoiceValue(picked),
        _ => null,
    };

    private static string Words(FieldValue value) => value switch
    {
        ChoiceValue c => c.Choice,
        _ => Wording.Of(value),
    };

    // What is typed, as the values the test compares with; null when something doesn't read as the field's kind.
    private ValueList<FieldValue>? Parse(FieldDef field, Test test, string text)
    {
        var parts = test == Model.Templates.Test.IsOneOf
            ? text.Split(Separator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            : [text.Trim()];
        if (parts.Length == 0 || parts.Any(p => p.Length == 0))
        {
            return null;
        }

        var values = new List<FieldValue>();
        foreach (var part in parts)
        {
            FieldValue? value = field.Type switch
            {
                FieldType.Text or FieldType.MultilineText => new TextValue(part),
                FieldType.Number when decimal.TryParse(part, System.Globalization.NumberStyles.Number, Wording.Culture, out var n) => new NumberValue(n),
                FieldType.Number when test is Model.Templates.Test.Is or Model.Templates.Test.IsNot or Model.Templates.Test.IsOneOf => new PlaceholderValue(part),
                FieldType.Choice or FieldType.MultiChoice => field.Choices.FirstOrDefault(c => string.Equals(c, part, StringComparison.OrdinalIgnoreCase)) is { } c ? new ChoiceValue(c) : null,
                _ => null,
            };
            if (value is null)
            {
                return null;
            }

            values.Add(value);
        }

        return [.. values];
    }
}

/// <summary>
/// One change of the selected rule: a layer and what happens to it. Colours are typed as in the Fill panel (a
/// swatch's name, #RRGGBB or four CMYK inks); opacity in %. Typed values apply when the box is left or on Enter.
/// </summary>
internal sealed partial class ChangeRow(RulesEditorViewModel owner, int index) : ObservableObject
{
    private static readonly CmykColour Black = new(0, 0, 0, 100);
    private bool _loading;

    public int Index { get; } = index;

    public IReadOnlyList<LayerChoice> Layers => owner.Layers;

    [ObservableProperty]
    private LayerChoice? _layer;

    [ObservableProperty]
    private IReadOnlyList<ChangeKindChoice> _kinds = [];

    [ObservableProperty]
    private ChangeKindChoice? _kind;

    [ObservableProperty]
    private string _text = "";

    [ObservableProperty]
    private bool _typesValue;

    /// <summary>The rule changes the layer's finish, chosen from a list.</summary>
    [ObservableProperty]
    private bool _setsFinish;

    /// <summary>What a rule can finish a layer with: nothing, foil, gloss, raised, and them together.</summary>
    public IReadOnlyList<string> Finishes { get; } = [.. RuleText.Finishes.Select(RuleText.Of)];

    [ObservableProperty]
    private int _finish;

    partial void OnFinishChanged(int value)
    {
        if (!_loading && value >= 0 && SetsFinish && Layer is { } layer)
        {
            owner.SetChange(Index, new SetFinish(layer.Id, RuleText.Finishes[value]));
        }
    }

    /// <summary>The rule sets a gradient, which is shown but not typed; typing a colour replaces it.</summary>
    [ObservableProperty]
    private bool _isGradient;

    public void Load(LayerChange change)
    {
        _loading = true;
        try
        {
            var layer = owner.FindLayer(change.Layer);
            Layer = Layers.FirstOrDefault(l => l.Id == change.Layer);
            Kinds = layer is null ? [] : KindsFor(layer);
            var kind = KindOf(change);
            Kind = Kinds.FirstOrDefault(k => k.Kind == kind);
            TypesValue = kind is ChangeKind.Opacity or ChangeKind.Fill or ChangeKind.Outline or ChangeKind.TextColour;
            IsGradient = change is SetFill { Fill: not (SolidPaint or null) } or SetStrokePaint { Paint: not SolidPaint };
            Finish = Math.Max(0, Array.IndexOf(RuleText.Finishes, (change as SetFinish)?.Finish ?? LayerFinish.None));
            SetsFinish = kind == ChangeKind.Finish;
            Text = change switch
            {
                SetOpacity o => (o.Opacity * 100).ToString("0.#", Wording.Culture),
                SetFill { Fill: SolidPaint s } => ColourText.Format(s.Colour, owner.Project, Wording.Culture),
                SetStrokePaint { Paint: SolidPaint s } => ColourText.Format(s.Colour, owner.Project, Wording.Culture),
                SetTextColour t => ColourText.Format(t.Colour, owner.Project, Wording.Culture),
                _ when IsGradient => Strings.Rules_Gradient,
                _ => "",
            };
        }
        finally
        {
            _loading = false;
        }
    }

    partial void OnLayerChanged(LayerChoice? value)
    {
        if (_loading || value is null || owner.FindLayer(value.Id) is not { } layer)
        {
            return;
        }

        // Keep what the change does when the new layer can take it; otherwise hide it, which any layer can.
        var kind = Kind?.Kind is { } k && KindsFor(layer).Any(c => c.Kind == k) ? k : ChangeKind.Hide;
        owner.SetChange(Index, Default(kind, layer));
    }

    partial void OnKindChanged(ChangeKindChoice? value)
    {
        if (!_loading && value is not null && Layer is { } l && owner.FindLayer(l.Id) is { } layer)
        {
            owner.SetChange(Index, Default(value.Kind, layer));
        }
    }

    public void CommitText()
    {
        if (!TypesValue || Kind is not { } kind || Layer is not { } layer)
        {
            return;
        }

        if (IsGradient && Text == Strings.Rules_Gradient)
        {
            return;
        }

        LayerChange? change = null;
        if (kind.Kind == ChangeKind.Opacity)
        {
            if (decimal.TryParse(Text.Trim().TrimEnd('%'), System.Globalization.NumberStyles.Number, Wording.Culture, out var percent) && percent is >= 0 and <= 100)
            {
                change = new SetOpacity(layer.Id, (double)percent / 100);
            }
        }
        else if (ColourText.TryParse(Text, owner.Project, Wording.Culture, RgbSpace.Srgb, out var colour))
        {
            change = kind.Kind switch
            {
                ChangeKind.Fill => new SetFill(layer.Id, new SolidPaint(colour)),
                ChangeKind.Outline => new SetStrokePaint(layer.Id, new SolidPaint(colour)),
                _ => new SetTextColour(layer.Id, colour),
            };
        }

        if (change is null)
        {
            owner.ShowProblem(Wording.Format(kind.Kind == ChangeKind.Opacity ? Strings.Rules_BadOpacity : Strings.Rules_BadColour, Text.Trim()));
            return;
        }

        owner.ShowProblem(null);
        owner.SetChange(Index, change);
    }

    private static IReadOnlyList<ChangeKindChoice> KindsFor(Layer layer)
    {
        var kinds = new List<ChangeKind> { ChangeKind.Hide, ChangeKind.Show, ChangeKind.Opacity, ChangeKind.Finish };
        if (layer is ShapeLayer)
        {
            kinds.AddRange([ChangeKind.Fill, ChangeKind.NoFill, ChangeKind.Outline]);
        }

        if (layer is TextLayer)
        {
            kinds.AddRange([ChangeKind.TextColour, ChangeKind.Outline]);
        }

        return [.. kinds.Select(k => new ChangeKindChoice(k, RuleText.Of(k)))];
    }

    private static ChangeKind KindOf(LayerChange change) => change switch
    {
        ShowLayer { Visible: true } => ChangeKind.Show,
        ShowLayer => ChangeKind.Hide,
        SetOpacity => ChangeKind.Opacity,
        SetFill { Fill: null } => ChangeKind.NoFill,
        SetFill => ChangeKind.Fill,
        SetStrokePaint => ChangeKind.Outline,
        SetFinish => ChangeKind.Finish,
        _ => ChangeKind.TextColour,
    };

    // A new change starts from what the layer has now, so choosing it changes nothing until a value is typed.
    private static LayerChange Default(ChangeKind kind, Layer layer) => kind switch
    {
        ChangeKind.Show => new ShowLayer(layer.Id, true),
        ChangeKind.Opacity => new SetOpacity(layer.Id, layer.Opacity),
        ChangeKind.Fill => new SetFill(layer.Id, (layer as ShapeLayer)?.Fill ?? new SolidPaint(Black)),
        ChangeKind.NoFill => new SetFill(layer.Id, null),
        ChangeKind.Outline => new SetStrokePaint(layer.Id, LayerOutline.Of(layer)?.Paint ?? new SolidPaint(Black)),
        ChangeKind.TextColour => new SetTextColour(layer.Id, (layer as TextLayer)?.Paragraphs[0].Style.Colour ?? Black),
        ChangeKind.Finish => new SetFinish(layer.Id, layer.Finish),
        _ => new ShowLayer(layer.Id, false),
    };
}

/// <summary>How rules read in the editor: "Type is Attack and Cost is at least 3".</summary>
internal static class RuleText
{
    public static string When(Condition condition, Schema schema) =>
        condition.AllOf.IsEmpty
            ? Strings.Rules_EveryCard
            : string.Join(Strings.Rules_And, condition.AllOf.Select(c => Clause(c, schema)));

    public static string Clause(Clause clause, Schema schema)
    {
        var field = schema.Find(clause.Field)?.Name ?? "?";
        var values = string.Join(", ", clause.Values.Select(v => v is ChoiceValue c ? c.Choice : Wording.Of(v)));
        return values.Length == 0 ? $"{field} {Of(clause.Test)}" : $"{field} {Of(clause.Test)} {values}";
    }

    public static string CardLabel(Card card, Schema schema) =>
        schema.Fields.FirstOrDefault(f => f.Type == FieldType.Text) is { } name && card.Get(name.Id) is { } v ? Wording.Of(v) : card.Id.ToString();

    public static string Of(Test test) => test switch
    {
        Test.Is => Strings.Rules_TestIs,
        Test.IsNot => Strings.Rules_TestIsNot,
        Test.IsOneOf => Strings.Rules_TestIsOneOf,
        Test.Contains => Strings.Rules_TestContains,
        Test.IsEmpty => Strings.Rules_TestIsEmpty,
        Test.IsNotEmpty => Strings.Rules_TestIsNotEmpty,
        Test.LessThan => Strings.Rules_TestLessThan,
        Test.LessOrEqual => Strings.Rules_TestLessOrEqual,
        Test.GreaterThan => Strings.Rules_TestGreaterThan,
        Test.GreaterOrEqual => Strings.Rules_TestGreaterOrEqual,
        _ => test.ToString(),
    };

    /// <summary>The finishes a rule can choose, in the order of the list.</summary>
    public static LayerFinish[] Finishes { get; } =
    [
        LayerFinish.None, LayerFinish.Foil, LayerFinish.Gloss, LayerFinish.Raised, LayerFinish.Foil | LayerFinish.Raised, LayerFinish.Gloss | LayerFinish.Raised,
        LayerFinish.Foil | LayerFinish.Gloss, LayerFinish.Foil | LayerFinish.Gloss | LayerFinish.Raised,
    ];

    public static string Of(LayerFinish finish)
    {
        var parts = new List<string>();
        foreach (var (one, name) in new[] { (LayerFinish.Foil, Strings.Finish_Foil), (LayerFinish.Gloss, Strings.Finish_Gloss), (LayerFinish.Raised, Strings.Finish_Raised) })
        {
            if (finish.HasFlag(one))
            {
                parts.Add(name);
            }
        }

        return parts.Count == 0 ? Strings.Finish_None : string.Join(" + ", parts);
    }

    public static string Of(ChangeKind kind) => kind switch
    {
        ChangeKind.Hide => Strings.Rules_Hide,
        ChangeKind.Show => Strings.Rules_Show,
        ChangeKind.Opacity => Strings.Rules_SetOpacity,
        ChangeKind.Fill => Strings.Rules_SetFill,
        ChangeKind.NoFill => Strings.Rules_NoFill,
        ChangeKind.Outline => Strings.Rules_SetOutline,
        ChangeKind.TextColour => Strings.Rules_SetTextColour,
        ChangeKind.Finish => Strings.Rules_SetFinish,
        _ => kind.ToString(),
    };
}
