using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.App.ViewModels;

/// <summary>
/// What edits a condition made of <see cref="ClauseRow"/>s: the variant rules editor, and the Show only when window
/// (ADR 0027). Each row reports a finished clause, or a problem with what was typed.
/// </summary>
internal interface IConditionEditor
{
    /// <summary>The fields a clause can look at.</summary>
    IReadOnlyList<FieldChoice> Fields { get; }

    Project Project { get; }

    /// <summary>Puts a finished clause in place of the one at <paramref name="index"/>; false when it's refused.</summary>
    bool SetClause(int index, Clause clause);

    void RemoveClause(int index);

    /// <summary>Says why the last thing typed wasn't used, or clears that with null.</summary>
    void ShowProblem(string? problem);
}
