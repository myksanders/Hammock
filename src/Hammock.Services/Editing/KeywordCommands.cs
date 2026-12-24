using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;

namespace Hammock.Services.Editing;

/// <summary>
/// The project's keyword glossary (decision O, ADR 0031): words card text styles by itself, with their other spellings,
/// look and reminder text, and how reminders look. Each change is one undoable edit.
/// </summary>
public sealed class KeywordCommands(Document document)
{
    public Document Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    private Project Current => Document.Current;

    /// <summary>
    /// Whether <paramref name="word"/> can be a name or spelling of keyword <paramref name="keyword"/> (or of a new one,
    /// when null): words on one line, without braces, that no other keyword is written as, whatever the capitals.
    /// </summary>
    public bool CanUse(string word, KeywordId? keyword = null) =>
        word is not null
        && Keyword.IsValidWord(word)
        && !Current.Keywords.Any(k => k.Id != keyword && k.Words.Contains(word, StringComparer.OrdinalIgnoreCase));

    /// <summary>A free keyword name made from <paramref name="wanted"/>: cleaned, with a number after it when it is taken.</summary>
    public string FreeName(string wanted)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        var cleaned = string.Join(' ', wanted.Split(['{', '}', '\n', '\r', '\t', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        if (cleaned.Length == 0)
        {
            cleaned = "Keyword";
        }

        if (CanUse(cleaned))
        {
            return cleaned;
        }

        for (var n = 2; ; n++)
        {
            var name = $"{cleaned} {n}";
            if (CanUse(name))
            {
                return name;
            }
        }
    }

    /// <summary>Adds a keyword, bold, shown with its reminder after its first use on a card once it has one.</summary>
    public KeywordId Add(string name)
    {
        var keyword = Keyword.Create(FreeName(name));
        Document.Edit(EditLabels.AddKeyword, t => t.AddKeyword(keyword));
        return keyword.Id;
    }

    /// <summary>
    /// Adds keywords found in the cards (<see cref="KeywordSuggestions"/>), with the reminder text the cards give them, as
    /// one undoable edit. Ones the glossary has by now are left out.
    /// </summary>
    public IReadOnlyList<KeywordId> Add(IEnumerable<KeywordSuggestion> suggestions)
    {
        ArgumentNullException.ThrowIfNull(suggestions);
        var keywords = suggestions
            .DistinctBy(s => s.Word, StringComparer.OrdinalIgnoreCase)
            .Where(s => CanUse(s.Word))
            .Select(s => Keyword.Create(s.Word) with { Reminder = s.Reminder })
            .ToList();
        if (keywords.Count > 0)
        {
            Document.Edit(EditLabels.AddKeyword, t => keywords.ForEach(k => t.AddKeyword(k)));
        }

        return [.. keywords.Select(k => k.Id)];
    }

    /// <summary>Renames the keyword; false, changing nothing, when the name can't be used (see <see cref="CanUse"/>).</summary>
    public bool Rename(KeywordId id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        name = name.Trim();
        if (!CanUse(name, id))
        {
            return false;
        }

        Change(EditLabels.RenameKeyword, id, k => k with { Name = name, Spellings = [.. k.Spellings.Where(s => !string.Equals(s, name, StringComparison.OrdinalIgnoreCase))] });
        return true;
    }

    /// <summary>
    /// Sets the keyword's other spellings. Blank ones, repeats and ones another keyword uses (or the name itself) are left
    /// out; what is left out is returned, so the panel can say so.
    /// </summary>
    public IReadOnlyList<string> SetSpellings(KeywordId id, IEnumerable<string> spellings)
    {
        ArgumentNullException.ThrowIfNull(spellings);
        var keyword = Find(id);
        var kept = new List<string>();
        var dropped = new List<string>();
        foreach (var spelling in spellings.Select(s => s.Trim()).Where(s => s.Length > 0))
        {
            if (CanUse(spelling, id)
                && !string.Equals(spelling, keyword.Name, StringComparison.OrdinalIgnoreCase)
                && !kept.Contains(spelling, StringComparer.OrdinalIgnoreCase))
            {
                kept.Add(spelling);
            }
            else
            {
                dropped.Add(spelling);
            }
        }

        Change(EditLabels.KeywordSpellings, id, k => k with { Spellings = [.. kept] });
        return dropped;
    }

    /// <summary>How the keyword looks in card text.</summary>
    public void SetStyle(KeywordId id, CharacterStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        Change(EditLabels.KeywordStyle, id, k => k with { Style = style });
    }

    /// <summary>The keyword's reminder text, without brackets: card data's Markdown and symbols work in it.</summary>
    public void SetReminder(KeywordId id, string reminder)
    {
        ArgumentNullException.ThrowIfNull(reminder);
        Change(EditLabels.KeywordReminder, id, k => k with { Reminder = reminder.Trim() });
    }

    /// <summary>When the keyword's reminder follows it: never, after its first use on a card, or after every use.</summary>
    public void SetShowReminder(KeywordId id, ReminderUse use) => Change(EditLabels.KeywordShowReminder, id, k => k with { ShowReminder = use });

    /// <summary>Deletes the keyword: its words show plainly again.</summary>
    public void Delete(KeywordId id) => Document.Edit(EditLabels.DeleteKeyword, t => t.RemoveKeyword(id));

    /// <summary>Moves the keyword to <paramref name="index"/> in the glossary's list.</summary>
    public void Move(KeywordId id, int index) => Document.Edit(EditLabels.MoveKeyword, t => t.MoveKeyword(id, index));

    /// <summary>How every keyword's reminder text looks.</summary>
    public void SetReminderStyle(CharacterStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        if (!Equals(style, Current.ReminderStyle))
        {
            Document.Edit(EditLabels.ReminderStyle, t => t.SetReminderStyle(style));
        }
    }

    /// <summary>Whether cards drawn with <paramref name="template"/> show reminder text after their keywords.</summary>
    public void SetReminders(TemplateId template, bool show)
    {
        var found = Current.FindTemplate(template) ?? throw new KeyNotFoundException($"Template {template} doesn't exist.");
        if (found.Reminders != show)
        {
            Document.Edit(EditLabels.TemplateReminders, t => t.UpdateTemplate(template, x => x with { Reminders = show }));
        }
    }

    private Keyword Find(KeywordId id) => Current.FindKeyword(id) ?? throw new KeyNotFoundException($"Keyword {id} doesn't exist.");

    private void Change(string label, KeywordId id, Func<Keyword, Keyword> change)
    {
        var keyword = Find(id);
        var changed = change(keyword);
        if (!Equals(changed, keyword))
        {
            Document.Edit(label, t => t.UpdateKeyword(changed));
        }
    }
}
