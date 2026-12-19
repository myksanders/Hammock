using System.Collections.Immutable;
using Hammock.Persistence;

namespace Hammock.Services.Projects;

/// <summary>Why a project could not be opened. The app turns each into a localized message.</summary>
public enum OpenProblem
{
    /// <summary>The folder doesn't exist.</summary>
    NotFound,

    /// <summary>The folder isn't a Hammock project.</summary>
    NotAProject,

    /// <summary>The project was saved by a newer version of Hammock.</summary>
    NewerFormat,

    /// <summary>A file couldn't be read: permissions, a locked file, a disk error.</summary>
    Unreadable,

    /// <summary>A file is damaged.</summary>
    Corrupt,

    /// <summary>The files read fine but together break the project's rules.</summary>
    BreaksRules,
}

/// <summary>A project could not be opened. Nothing was changed on disk.</summary>
public sealed class ProjectOpenException : Exception
{
    public ProjectOpenException(OpenProblem problem, string? file, IReadOnlyList<string> details, Exception? innerException = null)
        : base(string.Join(" ", details), innerException)
    {
        Problem = problem;
        File = file;
        Details = [.. details];
    }

    public ProjectOpenException()
        : this(OpenProblem.Corrupt, null, [])
    {
    }

    public ProjectOpenException(string message)
        : this(OpenProblem.Corrupt, null, [message])
    {
    }

    public ProjectOpenException(string message, Exception innerException)
        : this(OpenProblem.Corrupt, null, [message], innerException)
    {
    }

    public OpenProblem Problem { get; }

    /// <summary>The file at fault, relative to the project folder; null if not one file.</summary>
    public string? File { get; }

    public ImmutableArray<string> Details { get; }

    internal static ProjectOpenException From(ProjectLoadException e) => new(Map(e.Problem), e.File, e.Details, e);

    internal static OpenProblem Map(LoadProblem problem) => problem switch
    {
        LoadProblem.NotFound => OpenProblem.NotFound,
        LoadProblem.NotAProject => OpenProblem.NotAProject,
        LoadProblem.NewerFormat => OpenProblem.NewerFormat,
        LoadProblem.Unreadable => OpenProblem.Unreadable,
        LoadProblem.Corrupt => OpenProblem.Corrupt,
        LoadProblem.BreaksRules => OpenProblem.BreaksRules,
        _ => throw new ArgumentOutOfRangeException(nameof(problem), problem, null),
    };
}
