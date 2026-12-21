using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>
/// A text rule in the panel: its name, whether it is on, and how many cards it styles something on. It carries its own
/// commands, so its right-click menu, which opens outside the panel's visual tree, doesn't have to find the panel.
/// </summary>
internal sealed partial class TextRuleRow(TextRulesViewModel owner, TextRule rule) : ObservableObject
{
    public TextRuleId Id => Rule.Id;

    public TextRule Rule { get; } = rule;

    public string Name => Rule.Name;

    /// <summary>Whether the rule applies; ticking the row's box switches it.</summary>
    public bool Enabled
    {
        get => Rule.Enabled;
        set => owner.SetEnabled(this, value);
    }

    /// <summary>Whether its pattern can't be used, so it styles nothing.</summary>
    public bool IsBroken => TextRule.Check(Rule.Pattern, Rule.IgnoreCase) is not null;

    /// <summary>"12 cards", once counted; empty while counting.</summary>
    [ObservableProperty]
    private string _cards = string.Empty;

    public IAsyncRelayCommand RenameCommand => field ??= owner.RenameCommand.Bind(this);

    public IRelayCommand DeleteCommand => field ??= owner.DeleteCommand.Bind(this);

    public IRelayCommand MoveUpCommand => field ??= owner.MoveUpCommand.Bind(this);

    public IRelayCommand MoveDownCommand => field ??= owner.MoveDownCommand.Bind(this);
}

/// <summary>A template a rule may be kept to, ticked when it is.</summary>
internal sealed class TemplateChoice(TextRulesViewModel owner, TemplateId id, string name, bool chosen)
{
    public TemplateId Id { get; } = id;

    public string Name { get; } = name;

    public bool Chosen
    {
        get => chosen;
        set
        {
            chosen = value;
            owner.CommitTemplates();
        }
    }
}

/// <summary>
/// The Text rules panel (ADR 0032): patterns, like InDesign's GREP styles, that style the words they find in rules text,
/// in order, a later rule's look laid over an earlier one's; each with its look, whether it ignores capitals, and the
/// templates it applies on. Paragraphs become rules text in the Text panel.
/// </summary>
internal sealed partial class TextRulesViewModel(DesignViewModel design, IDialogs dialogs) : ObservableObject
{
    private bool _loading;
    private CancellationTokenSource? _counting;

    private Project Current => design.Owner.Document.Current;

    private TextRuleCommands Commands => design.Owner.Session.TextRules;

    public ObservableCollection<TextRuleRow> Rules { get; } = [];

    /// <summary>The ready-made rules the add button offers, in <see cref="TextRulePreset"/> order.</summary>
    public IReadOnlyList<string> Presets { get; } =
    [
        Strings.TextRules_PresetBlank, Strings.TextRules_PresetBrackets, Strings.TextRules_PresetPlusMinus,
        Strings.TextRules_PresetNumbers, Strings.TextRules_PresetCapitals,
    ];

    public IReadOnlyList<string> Looks { get; } = KeywordsViewModel.LookNames;

    /// <summary>The fonts a rule can set; the first keeps the paragraph's.</summary>
    public ObservableCollection<string> Fonts { get; } = [];

    /// <summary>The project's templates, to keep the chosen rule to some of them.</summary>
    public ObservableCollection<TemplateChoice> Templates { get; } = [];

    /// <summary>The count running now, for tests to wait on.</summary>
    public Task Counting { get; private set; } = Task.CompletedTask;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    private TextRuleRow? _selected;

    public bool HasSelected => Selected is not null;

    public bool IsEmpty => Rules.Count == 0;

    /// <summary>The chosen rule's pattern, as typed.</summary>
    [ObservableProperty]
    private string _pattern = string.Empty;

    /// <summary>What is wrong with the pattern, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string _problem = string.Empty;

    public bool HasProblem => Problem.Length > 0;

    [ObservableProperty]
    private bool _ignoreCase;

    [ObservableProperty]
    private int _lookIndex = -1;

    [ObservableProperty]
    private int _fontIndex;

    /// <summary>The chosen rule's colour, as typed: empty for the paragraph's.</summary>
    [ObservableProperty]
    private string _colour = string.Empty;

    /// <summary>Whether the chosen rule applies on every template, new ones too.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChoosesTemplates))]
    private bool _allTemplates = true;

    public bool ChoosesTemplates => !AllTemplates;

    public void Refresh()
    {
        var rules = Current.TextRules;
        if (!rules.SequenceEqual(Rules.Select(r => r.Rule)))
        {
            var selected = Selected?.Id;
            var counts = Rules.ToDictionary(r => r.Id, r => r.Cards);
            Rules.Clear();
            foreach (var rule in rules)
            {
                Rules.Add(new TextRuleRow(this, rule) { Cards = counts.GetValueOrDefault(rule.Id) ?? string.Empty });
            }

            Selected = Rules.FirstOrDefault(r => r.Id == selected);
            OnPropertyChanged(nameof(IsEmpty));
        }

        Show();
        Count();
    }

    partial void OnSelectedChanged(TextRuleRow? value) => Show();

    partial void OnIgnoreCaseChanged(bool value)
    {
        if (!_loading && Selected is { } row)
        {
            design.Owner.Try(() => Commands.SetIgnoreCase(row.Id, value));
        }
    }

    partial void OnLookIndexChanged(int value)
    {
        if (!_loading && Selected is { } row && value >= 0 && value < KeywordsViewModel.LookValues.Length)
        {
            var (weight, italic) = KeywordsViewModel.LookValues[value];
            design.Owner.Try(() => Commands.SetStyle(row.Id, row.Rule.Style with { Weight = weight, Italic = italic }));
        }
    }

    partial void OnFontIndexChanged(int value)
    {
        if (!_loading && Selected is { } row && value >= 0 && value < Fonts.Count)
        {
            design.Owner.Try(() => Commands.SetStyle(row.Id, row.Rule.Style with { FontFamily = value == 0 ? null : Fonts[value] }));
        }
    }

    partial void OnAllTemplatesChanged(bool value)
    {
        if (_loading || Selected is not { } row)
        {
            return;
        }

        // Unticked, it starts on the template being designed, or on all of them when none is open.
        IEnumerable<TemplateId>? chosen = value ? null : design.Session is { } session ? [session.TemplateId] : Current.Templates.Keys;
        design.Owner.Try(() => Commands.SetTemplates(row.Id, chosen));
    }

    /// <summary>A template's box was ticked or unticked.</summary>
    public void CommitTemplates()
    {
        if (!_loading && Selected is { } row && !AllTemplates)
        {
            design.Owner.Try(() => Commands.SetTemplates(row.Id, Templates.Where(t => t.Chosen).Select(t => t.Id)));
        }
    }

    /// <summary>The pattern box was left, or Enter pressed.</summary>
    public void CommitPattern()
    {
        if (Selected is { } row)
        {
            design.Owner.Try(() => Commands.SetPattern(row.Id, Pattern));
        }

        Show();
    }

    /// <summary>The colour box was left: a colour or swatch name sets it, nothing typed keeps the paragraph's.</summary>
    public void CommitColour()
    {
        if (Selected is { } row)
        {
            if (string.IsNullOrWhiteSpace(Colour))
            {
                design.Owner.Try(() => Commands.SetStyle(row.Id, row.Rule.Style with { Colour = null }));
            }
            else if (ColourText.TryParse(Colour, Current, Wording.Culture, RgbSpace.Srgb, out var colour))
            {
                design.Owner.Try(() => Commands.SetStyle(row.Id, row.Rule.Style with { Colour = colour }));
            }
        }

        Show();
    }

    internal void SetEnabled(TextRuleRow row, bool enabled) => design.Owner.Try(() => Commands.SetEnabled(row.Id, enabled));

    /// <summary>Adds a rule from a preset (its <see cref="TextRulePreset"/> name), named after it, and chooses it.</summary>
    [RelayCommand]
    private void Add(string preset)
    {
        if (!Enum.TryParse<TextRulePreset>(preset, out var kind) || !Enum.IsDefined(kind))
        {
            return;
        }

        TextRuleId? id = null;
        if (design.Owner.Try(() => id = Commands.Add(Presets[(int)kind], kind)) && id is { } added)
        {
            Refresh();
            Selected = Rules.FirstOrDefault(r => r.Id == added);
        }
    }

    [RelayCommand]
    private async Task RenameAsync(TextRuleRow row)
    {
        var name = await dialogs.PromptAsync(Strings.TextRules_RenameTitle, Strings.TextRules_Name, row.Name, n => string.IsNullOrWhiteSpace(n) ? Strings.Name_Empty : null);
        if (name is not null)
        {
            design.Owner.Try(() => Commands.Rename(row.Id, name));
        }
    }

    [RelayCommand]
    private void Delete(TextRuleRow row) => design.Owner.Try(() => Commands.Delete(row.Id));

    [RelayCommand]
    private void MoveUp(TextRuleRow row) => Move(row, -1);

    [RelayCommand]
    private void MoveDown(TextRuleRow row) => Move(row, 1);

    private void Move(TextRuleRow row, int by)
    {
        var index = Rules.IndexOf(row) + by;
        if (index >= 0 && index < Rules.Count)
        {
            design.Owner.Try(() => Commands.Move(row.Id, index));
        }
    }

    // Counts the cards each rule touches away from the screen's thread, on the project as it is now; a newer count
    // replaces one still running.
    private void Count()
    {
        _counting?.Cancel();
        _counting = null;
        if (Rules.Count == 0)
        {
            return;
        }

        var cancel = new CancellationTokenSource();
        _counting = cancel;
        var project = Current;
        Counting = CountAsync(project, cancel.Token);
    }

    private async Task CountAsync(Project project, CancellationToken cancel)
    {
        IReadOnlyDictionary<TextRuleId, int> counts;
        try
        {
            counts = await Task.Run(() => TextRuleCommands.CountCards(project, cancel), cancel);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (cancel.IsCancellationRequested)
        {
            return;
        }

        foreach (var row in Rules)
        {
            row.Cards = counts.TryGetValue(row.Id, out var n) ? Wording.Cards(n) : string.Empty;
        }
    }

    private static string Explain(PatternProblem? problem) => problem?.Kind switch
    {
        null => string.Empty,
        PatternProblemKind.Empty => Strings.TextRules_ProblemEmpty,
        PatternProblemKind.MatchesNothing => Strings.TextRules_ProblemMatchesNothing,
        PatternProblemKind.TooSlow => Strings.TextRules_ProblemTooSlow,
        _ when problem.Offset is { } at => Wording.Format(Strings.TextRules_ProblemUnreadableAt, at + 1),
        _ => Strings.TextRules_ProblemUnreadable,
    };

    private void Show()
    {
        _loading = true;
        try
        {
            if (Selected is not { } row)
            {
                return;
            }

            var rule = row.Rule;
            Pattern = rule.Pattern;
            Problem = Explain(TextRule.Check(rule.Pattern, rule.IgnoreCase));
            IgnoreCase = rule.IgnoreCase;
            LookIndex = KeywordsViewModel.LookOf(rule.Style);
            var (fonts, index) = KeywordsViewModel.FontChoices(design, rule.Style.FontFamily);
            if (!fonts.SequenceEqual(Fonts))
            {
                Fonts.Clear();
                foreach (var font in fonts)
                {
                    Fonts.Add(font);
                }

                // Refilling the list clears the box's choice; the same index set again wouldn't tell it to choose again.
                FontIndex = -1;
            }

            FontIndex = index;
            Colour = rule.Style.Colour is { } colour ? ColourText.Format(colour, Current, Wording.Culture) : string.Empty;
            AllTemplates = rule.Templates is null;
            Templates.Clear();
            foreach (var template in Current.Templates.Values.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                Templates.Add(new TemplateChoice(this, template.Id, template.Name, rule.Templates?.Contains(template.Id) == true));
            }
        }
        finally
        {
            _loading = false;
        }
    }
}
