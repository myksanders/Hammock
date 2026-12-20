using System.Globalization;
using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Model.Conversion;
using Hammock.Services.Editing;

using Hammock.Services.Projects;

namespace Hammock.App.ViewModels;

/// <summary>Localized wording for model values and problems, in one place.</summary>
internal static class Wording
{
    public static CultureInfo Culture => CultureInfo.CurrentCulture;

    public static YesNoWords YesNo => new(Strings.Yes, Strings.No);

    public static string Format(string format, params object?[] args) => string.Format(CultureInfo.CurrentCulture, format, args);

    public static string Of(FieldValue? value) => value is null ? "" : ValueText.ToText(value, Culture, YesNo);

    public static string Of(FieldType type) => type switch
    {
        FieldType.Text => Strings.FieldType_Text,
        FieldType.MultilineText => Strings.FieldType_MultilineText,
        FieldType.Number => Strings.FieldType_Number,
        FieldType.Choice => Strings.FieldType_Choice,
        FieldType.MultiChoice => Strings.FieldType_MultiChoice,
        FieldType.YesNo => Strings.FieldType_YesNo,
        _ => type.ToString(),
    };

    public static string Of(OpenProblem problem) => problem switch
    {
        OpenProblem.NotFound => Strings.LoadProblem_NotFound,
        OpenProblem.NotAProject => Strings.LoadProblem_NotAProject,
        OpenProblem.NewerFormat => Strings.LoadProblem_NewerFormat,
        OpenProblem.Unreadable => Strings.LoadProblem_Unreadable,
        OpenProblem.Corrupt => Strings.LoadProblem_Corrupt,
        OpenProblem.BreaksRules => Strings.LoadProblem_BreaksRules,
        _ => problem.ToString(),
    };

    public static string? Of(NameCheck check) => check switch
    {
        NameCheck.Empty => Strings.Name_Empty,
        NameCheck.Taken => Strings.Name_Taken,
        _ => null,
    };

    /// <summary>"1 card", "3 cards".</summary>
    public static string Cards(int count) => count == 1 ? Strings.Count_OneCard : Format(Strings.Grid_Count, count);

    /// <summary>Names joined into a list: "Cost, Rules".</summary>
    public static string List(IEnumerable<string> names) => string.Join(Strings.List_Separator, names);

    public static IReadOnlyList<FieldType> AllTypes { get; } = Enum.GetValues<FieldType>();
}
