using System.Globalization;
using Hammock.Model.Printing;
using Hammock.Model.Templates;
using Hammock.Model.Units;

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
        CheckPrintSetups(project, problems);
        if (project.Light is not { Angle: >= -360 and <= 360, Altitude: >= 0 and <= 90 })
        {
            problems.Add("The project's light must be at an angle of −360° to 360° and an altitude of 0° to 90°.");
        }

        if (!project.Finishes.IsValid)
        {
            problems.Add("The project's foil must be one Hammock knows, and its height above 0 mm and at most 3 mm.");
        }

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
        if (changes.ProjectChanged || changes.SwatchesChanged || changes.ParagraphStylesChanged || changes.SymbolsChanged || changes.KeywordsChanged || changes.TextRulesChanged || changes.PrintSetupsChanged || changes.LightChanged || changes.FinishesChanged || changes.ArtSourceChanged || !changes.Fields.IsEmpty || !changes.Sets.IsEmpty || changes.FieldOrderChanged || changes.SetOrderChanged)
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

    private static void CheckPrintSetups(Project project, List<string> problems)
    {
        var ids = new HashSet<PrintSetupId>(PrintSetup.Starting.Select(s => s.Id));
        var names = new HashSet<string>(PrintSetup.Starting.Select(s => s.Name), StringComparer.OrdinalIgnoreCase);
        foreach (var setup in project.PrintSetups)
        {
            var where = $"Print setup \"{setup.Name}\"";
            if (!ids.Add(setup.Id))
            {
                problems.Add($"Print setup ID {setup.Id} is used twice, or is one of Hammock's own.");
            }

            CheckName($"Print setup {setup.Id}", setup.Name, problems);
            if (!string.IsNullOrWhiteSpace(setup.Name) && !names.Add(setup.Name.Trim()))
            {
                problems.Add($"Two print setups are called \"{setup.Name}\".");
            }

            foreach (var problem in PrintSetupProblems(project, setup))
            {
                problems.Add($"{where}: {problem}");
            }
        }
    }

    /// <summary>What's wrong with a print setup in this project; nothing for a good one.</summary>
    public static IEnumerable<string> PrintSetupProblems(Project project, PrintSetup setup)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(setup);
        var m = setup.Margins;
        if (m.Top < Length.Zero || m.Right < Length.Zero || m.Bottom < Length.Zero || m.Left < Length.Zero)
        {
            yield return "its margins can't be negative.";
        }

        if (setup.Sheet is { } sheet && (m.Left + m.Right >= sheet.Width || m.Top + m.Bottom >= sheet.Height))
        {
            yield return "its margins leave no room on the paper.";
        }

        if (setup.Columns is < 1 || setup.Rows is < 1)
        {
            yield return "it needs at least one card across and down.";
        }

        if (setup.Gutter < Length.Zero || setup.Bleed < Length.Zero || setup.BackOffsetX.Abs() > Length.Millimetre(50) || setup.BackOffsetY.Abs() > Length.Millimetre(50))
        {
            yield return "its gutter and bleed can't be negative, and backs move by 50 mm at most.";
        }

        if (setup.Marks.Size < Length.Zero || setup.Marks.Offset < Length.Zero || setup.Marks.Weight <= Length.Zero)
        {
            yield return "its crop marks need a length and offset of zero or more, and a thickness.";
        }

        if (!Enum.IsDefined(setup.Orientation) || !Enum.IsDefined(setup.Spacing) || !Enum.IsDefined(setup.Backs))
        {
            yield return "it has an unknown choice.";
        }

        if (setup.PictureResolution is < PrintSetup.MinPictureResolution or > PrintSetup.MaxPictureResolution)
        {
            yield return $"its picture resolution must be {PrintSetup.MinPictureResolution}–{PrintSetup.MaxPictureResolution} ppi.";
        }

        if (setup.InkLimit is < PrintSetup.MinInkLimit or > PrintSetup.MaxInkLimit)
        {
            yield return $"its ink limit must be {PrintSetup.MinInkLimit}–{PrintSetup.MaxInkLimit} %.";
        }

        if (setup.Profile is { } profile && (profile.Length == 0 || profile.IndexOfAny(['/', '\\', '\0']) >= 0 || profile != profile.Trim() || profile.StartsWith('.')))
        {
            yield return $"its profile \"{profile}\" should be a file name in the project's profiles folder.";
        }

        foreach (var set in setup.Sets.Where(s => project.FindSet(s) is null).Distinct())
        {
            yield return $"it prints set {set}, which doesn't exist.";
        }

        if (setup.Copies is { } copies && project.Schema.Find(copies) is not { Type: FieldType.Number })
        {
            yield return $"its copies come from field {copies}, which isn't a number field.";
        }

        if (setup.Only is { } only)
        {
            var found = new List<string>();
            TemplateValidator.CheckCondition(project.Schema, only, "its card filter", found);
            foreach (var problem in found)
            {
                yield return problem;
            }
        }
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
