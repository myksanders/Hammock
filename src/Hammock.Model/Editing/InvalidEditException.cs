using System.Collections.Immutable;

namespace Hammock.Model.Editing;

/// <summary>
/// An edit would have left the project in a state that breaks its rules, so it was refused and nothing
/// changed. <see cref="Problems"/> lists every broken rule, for developers and logs. The app shows its own,
/// localized message; these texts are not user-facing.
/// </summary>
public sealed class InvalidEditException : Exception
{
    public InvalidEditException(IReadOnlyList<string> problems)
        : base(Describe(problems)) => Problems = [.. problems];

    public InvalidEditException()
        : this(["The edit was refused."])
    {
    }

    public InvalidEditException(string message)
        : this([message])
    {
    }

    public InvalidEditException(string message, Exception innerException)
        : base(message, innerException) => Problems = [message];

    public ImmutableArray<string> Problems { get; }

    private static string Describe(IReadOnlyList<string> problems) => problems.Count == 1
        ? problems[0]
        : $"The edit breaks {problems.Count} rules: " + string.Join(" ", problems);
}
