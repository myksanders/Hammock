using System.Collections.Immutable;

namespace Hammock.Persistence;

/// <summary>Why a project folder could not be opened. The app turns each into a localized message.</summary>
public enum LoadProblem
{
    /// <summary>The folder doesn't exist.</summary>
    NotFound,

    /// <summary>The folder has no project.json, so it isn't a Hammock project.</summary>
    NotAProject,

    /// <summary>The project was saved by a newer version of Hammock, which this version can't read safely.</summary>
    NewerFormat,

    /// <summary>A file couldn't be read: permissions, a locked file, a disk error.</summary>
    Unreadable,

    /// <summary>A file isn't valid JSON, or isn't laid out the way the format says.</summary>
    Corrupt,

    /// <summary>The files read fine, but together they break the project's rules (e.g. a card in a missing set).</summary>
    BreaksRules,
}

/// <summary>A project folder could not be opened. Nothing was changed on disk.</summary>
public sealed class ProjectLoadException : Exception
{
    public ProjectLoadException(LoadProblem problem, string? file, string detail, Exception? inner = null)
        : base(file is null ? detail : $"{file}: {detail}", inner)
    {
        Problem = problem;
        File = file;
        Details = [detail];
    }

    public ProjectLoadException(LoadProblem problem, IReadOnlyList<string> details)
        : base(string.Join(" ", details))
    {
        Problem = problem;
        Details = [.. details];
    }

    public ProjectLoadException()
        : this(LoadProblem.Corrupt, null, "The project could not be opened.")
    {
    }

    public ProjectLoadException(string message)
        : this(LoadProblem.Corrupt, null, message)
    {
    }

    public ProjectLoadException(string message, Exception innerException)
        : this(LoadProblem.Corrupt, null, message, innerException)
    {
    }

    public LoadProblem Problem { get; }

    /// <summary>The file at fault, relative to the project folder, with forward slashes; null if not one file.</summary>
    public string? File { get; }

    public ImmutableArray<string> Details { get; }
}
