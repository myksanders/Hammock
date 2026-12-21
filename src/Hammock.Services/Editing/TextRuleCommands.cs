using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;

namespace Hammock.Services.Editing;

/// <summary>Ready-made text rules the panel offers to start from (ADR 0032).</summary>
public enum TextRulePreset
{
    /// <summary>Your own pattern, starting empty.</summary>
    Blank,

    /// <summary>Text in round brackets, italic.</summary>
    Brackets,

    /// <summary>A plus or minus sign before a number (+2, −1), bold.</summary>
    PlusMinus,

    /// <summary>Every number, bold.</summary>
    Numbers,

    /// <summary>Words in capitals (two letters or more), bold.</summary>
    Capitals,
}

/// <summary>
/// The project's text rules (ADR 0032): patterns that style the words they find in rules text, like InDesign's GREP
/// styles. Each change is one undoable edit.
/// </summary>
public sealed class TextRuleCommands(Document document)
{
    public Document Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    private Project Current => Document.Current;

    /// <summary>The pattern and look a preset starts with.</summary>
    public static (string Pattern, CharacterStyle Style) Preset(TextRulePreset preset) => preset switch
    {
        TextRulePreset.Blank => (string.Empty, CharacterStyle.Bold),
        TextRulePreset.Brackets => (@"\([^()]*\)", CharacterStyle.ItalicText),
        TextRulePreset.PlusMinus => (@"(?<![\p{L}\p{N}])[+−-]\d+(?![\p{L}\p{N}])", CharacterStyle.Bold),
        TextRulePreset.Numbers => (@"(?<![\p{L}\p{N}])\d+(?:[.,]\d+)?(?![\p{L}\p{N}])", CharacterStyle.Bold),
        TextRulePreset.Capitals => (@"\b\p{Lu}{2,}\b", CharacterStyle.Bold),
        _ => throw new ArgumentOutOfRangeException(nameof(preset), preset, null),
    };

    /// <summary>Adds a rule from <paramref name="preset"/>, named <paramref name="name"/>, at the end of the list.</summary>
    public TextRuleId Add(string name, TextRulePreset preset = TextRulePreset.Blank)
    {
        var (pattern, style) = Preset(preset);
        var rule = TextRule.Create(Named(name), pattern, style);
        Document.Edit(EditLabels.AddTextRule, t => t.AddTextRule(rule));
        return rule.Id;
    }

    /// <summary>Renames the rule; false, changing nothing, when the name is blank.</summary>
    public bool Rename(TextRuleId id, string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        Change(EditLabels.RenameTextRule, id, r => r with { Name = name.Trim() });
        return true;
    }

    /// <summary>
    /// Sets the rule's pattern. One that can't be used is kept, so typing it can go on, but styles nothing until it is fixed;
    /// what is wrong with it is returned (see <see cref="TextRule.Check"/>).
    /// </summary>
    public PatternProblem? SetPattern(TextRuleId id, string pattern)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        Change(EditLabels.TextRulePattern, id, r => r with { Pattern = pattern });
        return TextRule.Check(pattern, Find(id).IgnoreCase);
    }

    public void SetIgnoreCase(TextRuleId id, bool ignore) => Change(EditLabels.TextRuleIgnoreCase, id, r => r with { IgnoreCase = ignore });

    public void SetEnabled(TextRuleId id, bool enabled) => Change(EditLabels.TextRuleEnabled, id, r => r with { Enabled = enabled });

    /// <summary>How the words it finds look.</summary>
    public void SetStyle(TextRuleId id, CharacterStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        Change(EditLabels.TextRuleStyle, id, r => r with { Style = style });
    }

    /// <summary>The templates the rule applies on, in the project's order; null for every template, new ones too.</summary>
    public void SetTemplates(TextRuleId id, IEnumerable<TemplateId>? templates)
    {
        ValueList<TemplateId>? chosen = templates is null
            ? null
            : [.. Current.Templates.Keys.Where(new HashSet<TemplateId>(templates).Contains)];
        Change(EditLabels.TextRuleTemplates, id, r => r with { Templates = chosen });
    }

    /// <summary>Deletes the rule: the words it styled show in their paragraph's look again.</summary>
    public void Delete(TextRuleId id) => Document.Edit(EditLabels.DeleteTextRule, t => t.RemoveTextRule(id));

    /// <summary>Moves the rule to <paramref name="index"/>: later rules are laid over earlier ones.</summary>
    public void Move(TextRuleId id, int index) => Document.Edit(EditLabels.MoveTextRule, t => t.MoveTextRule(id, index));

    /// <summary>
    /// How many of <paramref name="project"/>'s cards each rule styles something on. It draws every card, so the panel
    /// counts away from the screen's thread, on the project as it was.
    /// </summary>
    public static IReadOnlyDictionary<TextRuleId, int> CountCards(Project project, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        var counts = project.TextRules.ToDictionary(r => r.Id, _ => 0);
        if (counts.Count == 0)
        {
            return counts;
        }

        foreach (var card in project.Cards.Values)
        {
            cancel.ThrowIfCancellationRequested();
            foreach (var id in CardEvaluator.MatchedRules(project, card))
            {
                counts[id]++;
            }
        }

        return counts;
    }

    private static string Named(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return string.IsNullOrWhiteSpace(name) ? throw new ArgumentException("A text rule needs a name.", nameof(name)) : name.Trim();
    }

    private TextRule Find(TextRuleId id) => Current.FindTextRule(id) ?? throw new KeyNotFoundException($"Text rule {id} doesn't exist.");

    private void Change(string label, TextRuleId id, Func<TextRule, TextRule> change)
    {
        var rule = Find(id);
        var changed = change(rule);
        if (!Equals(changed, rule))
        {
            Document.Edit(label, t => t.UpdateTextRule(changed));
        }
    }
}
