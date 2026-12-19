namespace Hammock.Services.Editing;

/// <summary>
/// The labels of the edits <see cref="ProjectCommands"/> makes, as keys. The app shows them translated
/// ("Undo Rename field") from <c>Strings.resx</c> entries named <c>Edit_&lt;key&gt;</c>; a test checks that every
/// key has one. Layers below the app never hold user-visible text.
/// </summary>
public static class EditLabels
{
    public const string RenameProject = nameof(RenameProject);
    public const string AddField = nameof(AddField);
    public const string RenameField = nameof(RenameField);
    public const string ChangeFieldType = nameof(ChangeFieldType);
    public const string DeleteField = nameof(DeleteField);
    public const string MoveField = nameof(MoveField);
    public const string AddChoice = nameof(AddChoice);
    public const string RenameChoice = nameof(RenameChoice);
    public const string RemoveChoice = nameof(RemoveChoice);
    public const string MergeChoices = nameof(MergeChoices);
    public const string MoveChoice = nameof(MoveChoice);
    public const string AddSet = nameof(AddSet);
    public const string RenameSet = nameof(RenameSet);
    public const string ChangeCardSize = nameof(ChangeCardSize);
    public const string DeleteSet = nameof(DeleteSet);
    public const string MoveSet = nameof(MoveSet);
    public const string MoveCards = nameof(MoveCards);
    public const string AddCard = nameof(AddCard);
    public const string DuplicateCards = nameof(DuplicateCards);
    public const string DeleteCards = nameof(DeleteCards);
    public const string EditValue = nameof(EditValue);
    public const string EditValues = nameof(EditValues);
    public const string ImportCsv = nameof(ImportCsv);

    public const string RestoreSnapshot = nameof(RestoreSnapshot);

    /// <summary>Every label key, for the test that checks they are all translated.</summary>
    public static IReadOnlyList<string> All { get; } =
        [.. typeof(EditLabels).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)];
}
