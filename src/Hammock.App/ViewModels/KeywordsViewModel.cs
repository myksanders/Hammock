using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Design;
using Hammock.Services.Editing;

namespace Hammock.App.ViewModels;

/// <summary>
/// A keyword in the panel: its name and its other spellings. It carries its own commands, so its right-click menu, which
/// opens outside the panel's visual tree, doesn't have to find the panel.
/// </summary>
internal sealed class KeywordRow(KeywordsViewModel owner, Keyword keyword)
{
    public KeywordId Id => Keyword.Id;

    public Keyword Keyword { get; } = keyword;

    public string Name => Keyword.Name;

    /// <summary>The other spellings, for the list: "flies, flew".</summary>
    public string Also => string.Join(Strings.List_Separator, Keyword.Spellings);

    public IAsyncRelayCommand RenameCommand => field ??= owner.RenameCommand.Bind(this);

    public IRelayCommand DeleteCommand => field ??= owner.DeleteCommand.Bind(this);
}

/// <summary>A word the cards use as a keyword, offered in the panel: added with one click, or not offered again.</summary>
internal sealed class KeywordSuggestionRow(KeywordsViewModel owner, KeywordSuggestion suggestion)
{
    public KeywordSuggestion Suggestion { get; } = suggestion;

    public string Word => Suggestion.Word;

    /// <summary>How many cards use it, e.g. "12 cards".</summary>
    public string Cards => Wording.Format(Suggestion.Cards == 1 ? Strings.Keywords_OnOneCard : Strings.Keywords_OnCards, Suggestion.Cards);

    /// <summary>Why it is offered, and the reminder text it brings along.</summary>
    public string Why => Suggestion.Clue switch
    {
        KeywordClue.Explained => Wording.Format(Strings.Keywords_WhyExplained, Suggestion.Reminder),
        KeywordClue.Listed => Strings.Keywords_WhyListed,
        KeywordClue.Bold => Strings.Keywords_WhyBold,
        KeywordClue.OnItsOwn => Strings.Keywords_WhyOnItsOwn,
        _ => Strings.Keywords_WhyCapital,
    };

    public IRelayCommand AddCommand => field ??= owner.AddSuggestionCommand.Bind(this);

    public IRelayCommand DismissCommand => field ??= owner.DismissSuggestionCommand.Bind(this);
}

/// <summary>
/// The Keywords panel (decision O, ADR 0031): the project's glossary of words that card text styles by itself, each
/// with other spellings, a look, reminder text and when to show it; how all reminder text looks; and whether the
/// template being designed shows reminders. Paragraphs choose to look for keywords in the Text panel.
/// </summary>
internal sealed partial class KeywordsViewModel(DesignViewModel design, IDialogs dialogs) : ObservableObject
{
    /// <summary>The looks offered, as (weight, italic) changes: null keeps the paragraph's.</summary>
    internal static readonly (int? Weight, bool? Italic)[] LookValues =
    [
        (null, null), (TextStyle.Bold, null), (900, null), (null, true), (TextStyle.Bold, true), (TextStyle.Regular, false),
    ];

    private bool _loading;

    private Project Current => design.Owner.Document.Current;

    private KeywordCommands Commands => design.Owner.Session.Keywords;

    private static CultureInfo Culture => Wording.Culture;

    public ObservableCollection<KeywordRow> Keywords { get; } = [];

    /// <summary>The looks offered for keywords and reminders, in <see cref="LookValues"/> order.</summary>
    public IReadOnlyList<string> Looks { get; } = LookNames;

    /// <summary>When a reminder shows, in <see cref="ReminderUse"/> order.</summary>
    public IReadOnlyList<string> Uses { get; } = [Strings.Keywords_RemindNever, Strings.Keywords_RemindFirst, Strings.Keywords_RemindEvery];

    /// <summary>The fonts a keyword can be set in; the first keeps the paragraph's.</summary>
    public ObservableCollection<string> Fonts { get; } = [];

    /// <summary>Words the cards already use as keywords, which the glossary doesn't have (ADR 0050).</summary>
    public ObservableCollection<KeywordSuggestionRow> Suggestions { get; } = [];

    public bool HasSuggestions => Suggestions.Count > 0;

    /// <summary>With nothing to suggest either, the panel says how to begin.</summary>
    public bool ShowsEmptyHint => IsEmpty && !HasSuggestions;

    // What the suggestions were last worked out from: they need every card's text, so only when one of these changes.
    private (object Cards, object Schema, object Keywords, ValueList<string> Dismissed)? _suggestedFrom;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelected))]
    private KeywordRow? _selected;

    public bool HasSelected => Selected is not null;

    public bool IsEmpty => Keywords.Count == 0;

    /// <summary>Whether a template is open, whose reminders can be switched off.</summary>
    [ObservableProperty]
    private bool _hasTemplate;

    /// <summary>Whether the open template's cards show reminder text after their keywords.</summary>
    [ObservableProperty]
    private bool _reminders;

    /// <summary>The chosen keyword's other spellings, comma separated.</summary>
    [ObservableProperty]
    private string _spellings = string.Empty;

    [ObservableProperty]
    private int _lookIndex = -1;

    [ObservableProperty]
    private int _fontIndex;

    /// <summary>The chosen keyword's colour, as typed: empty for the paragraph's.</summary>
    [ObservableProperty]
    private string _colour = string.Empty;

    /// <summary>The chosen keyword's reminder text, without brackets.</summary>
    [ObservableProperty]
    private string _reminder = string.Empty;

    [ObservableProperty]
    private int _useIndex;

    [ObservableProperty]
    private int _reminderLookIndex = -1;

    /// <summary>The reminder text's colour, as typed: empty for the paragraph's.</summary>
    [ObservableProperty]
    private string _reminderColour = string.Empty;

    public void Refresh()
    {
        var keywords = Current.Keywords;
        if (!keywords.SequenceEqual(Keywords.Select(r => r.Keyword)))
        {
            var selected = Selected?.Id;
            Keywords.Clear();
            foreach (var keyword in keywords)
            {
                Keywords.Add(new KeywordRow(this, keyword));
            }

            Selected = Keywords.FirstOrDefault(r => r.Id == selected);
            OnPropertyChanged(nameof(IsEmpty));
        }

        RefreshSuggestions();
        Show();
    }

    private void RefreshSuggestions()
    {
        var project = Current;
        var dismissed = design.Owner.Preferences.Current.NotKeywords;
        var from = ((object)project.Cards, (object)project.Schema, (object)project.Keywords, dismissed);
        if (_suggestedFrom is { } before && ReferenceEquals(before.Cards, from.Item1) && ReferenceEquals(before.Schema, from.Item2)
            && ReferenceEquals(before.Keywords, from.Item3) && before.Dismissed.Equals(dismissed))
        {
            return;
        }

        _suggestedFrom = from;
        var suggestions = KeywordSuggestions.For(project, dismissed);
        if (!suggestions.SequenceEqual(Suggestions.Select(s => s.Suggestion)))
        {
            Suggestions.Clear();
            foreach (var suggestion in suggestions)
            {
                Suggestions.Add(new KeywordSuggestionRow(this, suggestion));
            }
        }

        OnPropertyChanged(nameof(HasSuggestions));
        OnPropertyChanged(nameof(ShowsEmptyHint));
    }

    [RelayCommand]
    private void AddSuggestion(KeywordSuggestionRow row)
    {
        IReadOnlyList<KeywordId> added = [];
        if (design.Owner.Try(() => added = Commands.Add([row.Suggestion])) && added.Count > 0)
        {
            Refresh();
            Selected = Keywords.FirstOrDefault(r => r.Id == added[0]);
        }
    }

    /// <summary>Adds every suggestion, as one undo step.</summary>
    [RelayCommand]
    private void AddAllSuggestions() => design.Owner.Try(() => Commands.Add(Suggestions.Select(s => s.Suggestion)));

    /// <summary>Says a word isn't a keyword: it isn't offered again, in any project.</summary>
    [RelayCommand]
    private void DismissSuggestion(KeywordSuggestionRow row)
    {
        var preferences = design.Owner.Preferences;
        preferences.Set(preferences.Current with { NotKeywords = preferences.Current.NotKeywords.Add(row.Word) });
        Refresh();
    }

    partial void OnSelectedChanged(KeywordRow? value) => Show();

    partial void OnRemindersChanged(bool value)
    {
        if (!_loading && design.Session is { } session)
        {
            design.Owner.Try(() => Commands.SetReminders(session.TemplateId, value));
        }
    }

    partial void OnLookIndexChanged(int value)
    {
        if (!_loading && Selected is { } row && value >= 0 && value < LookValues.Length)
        {
            var (weight, italic) = LookValues[value];
            design.Owner.Try(() => Commands.SetStyle(row.Id, row.Keyword.Style with { Weight = weight, Italic = italic }));
        }
    }

    partial void OnFontIndexChanged(int value)
    {
        if (!_loading && Selected is { } row && value >= 0 && value < Fonts.Count)
        {
            design.Owner.Try(() => Commands.SetStyle(row.Id, row.Keyword.Style with { FontFamily = value == 0 ? null : Fonts[value] }));
        }
    }

    partial void OnUseIndexChanged(int value)
    {
        if (!_loading && Selected is { } row && value >= 0 && value < Uses.Count)
        {
            design.Owner.Try(() => Commands.SetShowReminder(row.Id, (ReminderUse)value));
        }
    }

    partial void OnReminderLookIndexChanged(int value)
    {
        if (!_loading && value >= 0 && value < LookValues.Length)
        {
            var (weight, italic) = LookValues[value];
            design.Owner.Try(() => Commands.SetReminderStyle(Current.ReminderStyle with { Weight = weight, Italic = italic }));
        }
    }

    /// <summary>The spellings box was left: sets them, and says which couldn't be used.</summary>
    public void CommitSpellings()
    {
        if (Selected is not { } row)
        {
            return;
        }

        IReadOnlyList<string> dropped = [];
        design.Owner.Try(() => dropped = Commands.SetSpellings(row.Id, Spellings.Split(',')));
        if (dropped.Count > 0)
        {
            design.Owner.ShowError(Wording.Format(Strings.Keywords_SpellingsLeftOut, string.Join(Strings.List_Separator, dropped)));
        }

        Show();
    }

    /// <summary>The reminder box was left.</summary>
    public void CommitReminder()
    {
        if (Selected is { } row)
        {
            design.Owner.Try(() => Commands.SetReminder(row.Id, Reminder));
        }

        Show();
    }

    /// <summary>The keyword's colour box was left: a colour or swatch name sets it, nothing typed keeps the paragraph's.</summary>
    public void CommitColour()
    {
        if (Selected is { } row && ParseColour(Colour, out var colour))
        {
            design.Owner.Try(() => Commands.SetStyle(row.Id, row.Keyword.Style with { Colour = colour }));
        }

        Show();
    }

    /// <summary>The reminder colour box was left.</summary>
    public void CommitReminderColour()
    {
        if (ParseColour(ReminderColour, out var colour))
        {
            design.Owner.Try(() => Commands.SetReminderStyle(Current.ReminderStyle with { Colour = colour }));
        }

        Show();
    }

    /// <summary>Asks for a name and adds a keyword, bold, reminded after its first use.</summary>
    [RelayCommand]
    private async Task AddAsync()
    {
        var name = await dialogs.PromptAsync(Strings.Keywords_NewTitle, Strings.Keywords_Name, string.Empty, CheckName(null));
        KeywordId? id = null;
        if (name is not null && design.Owner.Try(() => id = Commands.Add(name.Trim())) && id is { } added)
        {
            Refresh();
            Selected = Keywords.FirstOrDefault(r => r.Id == added);
        }
    }

    [RelayCommand]
    private async Task RenameAsync(KeywordRow row)
    {
        var name = await dialogs.PromptAsync(Strings.Keywords_RenameTitle, Strings.Keywords_Name, row.Name, CheckName(row.Id));
        if (name is not null)
        {
            design.Owner.Try(() => Commands.Rename(row.Id, name));
        }
    }

    [RelayCommand]
    private void Delete(KeywordRow row) => design.Owner.Try(() => Commands.Delete(row.Id));

    // Nothing typed is the paragraph's colour (null); otherwise a colour or a swatch's name.
    private bool ParseColour(string text, out Colour? colour)
    {
        colour = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        if (ColourText.TryParse(text, Current, Culture, RgbSpace.Srgb, out var parsed))
        {
            colour = parsed;
            return true;
        }

        return false;
    }

    private string Format(Colour? colour) => colour is null ? string.Empty : ColourText.Format(colour, Current, Culture);

    internal static int LookOf(CharacterStyle style) => Array.IndexOf(LookValues, (style.Weight, style.Italic));

    /// <summary>The looks offered, in <see cref="LookValues"/> order.</summary>
    internal static IReadOnlyList<string> LookNames { get; } =
    [
        Strings.Keywords_LookParagraph, Strings.Keywords_LookBold, Strings.Keywords_LookBlack, Strings.Keywords_LookItalic,
        Strings.Keywords_LookBoldItalic, Strings.Keywords_LookUpright,
    ];

    /// <summary>
    /// The fonts to choose from: the paragraph's, then every family, with a missing one <paramref name="family"/> names kept
    /// in the list; and the index of <paramref name="family"/> in it.
    /// </summary>
    internal static (List<string> Items, int Index) FontChoices(DesignViewModel design, string? family)
    {
        List<string> items = [Strings.Keywords_FontParagraph, .. design.Owner.Typesetter.Fonts.Families().Select(f => f.Name)];
        if (family is not null && !items.Skip(1).Contains(family, StringComparer.OrdinalIgnoreCase))
        {
            items.Add(family);
        }

        return (items, family is null ? 0 : items.FindIndex(1, f => string.Equals(f, family, StringComparison.OrdinalIgnoreCase)));
    }

    private void Show()
    {
        _loading = true;
        try
        {
            HasTemplate = design.Session is not null && !design.IsEditingSymbol; // a symbol has no reminder text of its own
            Reminders = design.Session?.Template.Reminders ?? true;
            ReminderLookIndex = LookOf(Current.ReminderStyle);
            ReminderColour = Format(Current.ReminderStyle.Colour);
            if (Selected is { } row)
            {
                var keyword = row.Keyword;
                Spellings = string.Join(", ", keyword.Spellings);
                LookIndex = LookOf(keyword.Style);
                ShowFonts(keyword.Style.FontFamily);
                Colour = Format(keyword.Style.Colour);
                Reminder = keyword.Reminder;
                UseIndex = (int)keyword.ShowReminder;
            }
        }
        finally
        {
            _loading = false;
        }
    }

    // The fonts to choose from: the paragraph's, then every family, with a missing one the keyword names kept in the list.
    private void ShowFonts(string? family)
    {
        var (items, index) = FontChoices(design, family);
        if (!items.SequenceEqual(Fonts))
        {
            Fonts.Clear();
            foreach (var item in items)
            {
                Fonts.Add(item);
            }

            // Refilling the list clears the box's choice; the same index set again wouldn't tell it to choose again.
            FontIndex = -1;
        }

        FontIndex = index;
    }

    private Func<string, string?> CheckName(KeywordId? renaming) => name =>
        string.IsNullOrWhiteSpace(name) ? Strings.Name_Empty
        : !Keyword.IsValidWord(name.Trim()) ? Strings.Keywords_BadName
        : !Commands.CanUse(name.Trim(), renaming) ? Strings.Keywords_Taken
        : null;
}
