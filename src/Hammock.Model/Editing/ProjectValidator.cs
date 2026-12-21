using System.Globalization;
using Hammock.Model.Templates;

namespace Hammock.Model.Editing;

/// <summary>
/// The rules a project must follow after every edit. The document checks each edit against them before
/// accepting it, so every version a user can reach (and every version that gets saved) follows them.
/// </summary>
public static class ProjectValidator
{
    /// <summary>Every rule the project breaks; empty when it follows them all.</summary>
    public static List<string> Validate(Project project)
    {
        var problems = new List<string>();
        CheckStructure(project, problems);
        CheckArtSource(project, problems);
        TemplateValidator.Check(project, problems);
        foreach (var card in project.Cards.Values)
        {
            CheckCard(project, card, problems);
        }

        return problems;
    }

    /// <summary>
    /// Checks only what a change could have broken: everything when the project's name, fields or sets
    /// changed; otherwise the templates when one changed (cheap: there are few), and the cards that were added
    /// or changed. The version before the change is assumed to follow the rules already.
    /// </summary>
    public static List<string> Validate(Project project, ChangeSet changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        if (changes.ProjectChanged || changes.SwatchesChanged || changes.ParagraphStylesChanged || changes.SymbolsChanged || changes.KeywordsChanged || changes.TextRulesChanged || changes.ArtSourceChanged || !changes.Fields.IsEmpty || !changes.Sets.IsEmpty || changes.FieldOrderChanged || changes.SetOrderChanged)
        {
            return Validate(project);
        }

        var problems = new List<string>();
        if (!changes.Templates.IsEmpty)
        {
            TemplateValidator.Check(project, problems);
        }

        foreach (var id in changes.Cards.Added.Concat(changes.Cards.Changed))
        {
            CheckCard(project, project.Cards[id], problems);
        }

        return problems;
    }

    private static void CheckStructure(Project project, List<string> problems)
    {
        CheckName("The project", project.Name, problems);

        var fieldIds = new HashSet<FieldId>();
        var fieldNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in project.Schema.Fields)
        {
            if (!fieldIds.Add(field.Id))
            {
                problems.Add($"Field ID {field.Id} is used twice.");
            }

            CheckName($"Field {field.Id}", field.Name, problems);
            if (!fieldNames.Add(field.Name.Trim()))
            {
                problems.Add($"Two fields are called \"{field.Name}\".");
            }

            if (!Enum.IsDefined(field.Type))
            {
                problems.Add($"Field \"{field.Name}\" has an unknown type {(int)field.Type}.");
            }

            if (!field.HasChoices && !field.Choices.IsEmpty)
            {
                problems.Add($"Field \"{field.Name}\" is not a choice field but has choices.");
            }

            var choices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var choice in field.Choices)
            {
                CheckName($"A choice of field \"{field.Name}\"", choice, problems);
                if (!choices.Add(choice))
                {
                    problems.Add($"Field \"{field.Name}\" has the choice \"{choice}\" twice.");
                }
            }
        }

        if (project.Sets.IsEmpty)
        {
            problems.Add("The project has no sets; it needs at least one.");
        }

        var setIds = new HashSet<SetId>();
        var setNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var set in project.Sets)
        {
            if (!setIds.Add(set.Id))
            {
                problems.Add($"Set ID {set.Id} is used twice.");
            }

            CheckName($"Set {set.Id}", set.Name, problems);
            if (!setNames.Add(set.Name.Trim()))
            {
                problems.Add($"Two sets are called \"{set.Name}\".");
            }
        }
    }

    private static void CheckArtSource(Project project, List<string> problems)
    {
        var art = project.Art;
        if (art.Folder is { } folder && (string.IsNullOrWhiteSpace(folder) || folder.Contains('\0', StringComparison.Ordinal)))
        {
            problems.Add("The art folder has no usable path.");
        }

        foreach (var part in art.Pattern)
        {
            switch (part)
            {
                case FieldText f when project.Schema.Find(f.Field) is null:
                    problems.Add($"The art file pattern uses field {f.Field}, which doesn't exist.");
                    break;
                case LiteralText l when l.Text.Length == 0 || l.Text.Contains('\0', StringComparison.Ordinal):
                    problems.Add("The art file pattern has empty or unusable text.");
                    break;
            }
        }
    }

    private static void CheckCard(Project project, Card card, List<string> problems)
    {
        if (project.FindSet(card.Set) is null)
        {
            problems.Add($"Card {card.Id} is in set {card.Set}, which doesn't exist.");
        }

        if (card.Art is { } art)
        {
            if (art.IsEmpty)
            {
                problems.Add($"Card {card.Id} has empty art settings, which should be none.");
            }

            if (art.File is { } file && (file.InArtFolder ? !ArtFile.IsRelativeName(file.Path) : string.IsNullOrWhiteSpace(file.Path) || file.Path.Contains('\0', StringComparison.Ordinal)))
            {
                problems.Add($"Card {card.Id} is linked to art at \"{file.Path}\", which isn't a usable path.");
            }

            if (art.Crop is { } crop && !(double.IsFinite(crop.Scale) && crop.Scale > 0))
            {
                problems.Add($"Card {card.Id}'s art scale must be above zero.");
            }
        }

        foreach (var (fieldId, value) in card.Values)
        {
            var field = project.Schema.Find(fieldId);
            if (field is null)
            {
                problems.Add($"Card {card.Id} has a value for field {fieldId}, which doesn't exist.");
                continue;
            }

            if (CheckValue(field, value) is { } problem)
            {
                problems.Add($"Card {card.Id}, field \"{field.Name}\": {problem}");
            }
        }
    }

    private static string? CheckValue(FieldDef field, FieldValue value) => (field.Type, value) switch
    {
        (FieldType.Text, TextValue t) when t.Text.Length == 0 => "empty text should be no value.",
        (FieldType.Text, TextValue t) when t.Text.AsSpan().IndexOfAny('\r', '\n') >= 0 => "a single-line field contains a line break.",
        (FieldType.Text, TextValue) => null,
        (FieldType.MultilineText, TextValue t) => t.Text.Length == 0 ? "empty text should be no value." : null,
        (FieldType.Number, NumberValue) => null,
        (FieldType.Number, PlaceholderValue p) => string.IsNullOrWhiteSpace(p.Text) ? "a placeholder needs some text." : null,
        (FieldType.Choice, ChoiceValue c) => field.Choices.Contains(c.Choice, StringComparer.Ordinal) ? null : $"\"{c.Choice}\" is not one of the field's choices.",
        (FieldType.MultiChoice, MultiChoiceValue m) => CheckMultiChoice(field, m),
        (FieldType.YesNo, YesNoValue) => null,
        _ => string.Create(CultureInfo.InvariantCulture, $"a {value.GetType().Name} doesn't belong in a {field.Type} field."),
    };

    private static string? CheckMultiChoice(FieldDef field, MultiChoiceValue value)
    {
        if (value.Choices.IsEmpty)
        {
            return "no choices should be no value.";
        }

        if (value.Choices.Distinct(StringComparer.Ordinal).Count() != value.Choices.Count)
        {
            return "a choice is listed twice.";
        }

        var unknown = value.Choices.FirstOrDefault(c => !field.Choices.Contains(c, StringComparer.Ordinal));
        return unknown is null ? null : $"\"{unknown}\" is not one of the field's choices.";
    }

    internal static void CheckName(string what, string name, List<string> problems)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            problems.Add($"{what} has no name.");
        }
        else if (name.Trim().Length != name.Length)
        {
            problems.Add($"{what}'s name \"{name}\" starts or ends with spaces.");
        }
    }
}
