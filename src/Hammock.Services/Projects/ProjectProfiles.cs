using Hammock.ColourManagement;
using Hammock.Persistence;

namespace Hammock.Services.Projects;

/// <summary>What became of a profile file the lead asked to add to the project.</summary>
public enum AddProfileResult
{
    /// <summary>Copied into the project's profiles folder.</summary>
    Added,

    /// <summary>The same file was already there; nothing changed.</summary>
    AlreadyThere,

    /// <summary>Not an ICC profile, or a damaged one.</summary>
    NotAProfile,

    /// <summary>A profile, but not for CMYK.</summary>
    NotCmyk,

    /// <summary>A CMYK profile, but not one describing a press or printer.</summary>
    NotForPrinting,
}

/// <summary>
/// The project's <c>profiles/</c> folder (decision W, ADR 0040): the CMYK print profiles the lead chooses, copied in so
/// the project prints the same on every computer it's opened on. Print setups name a profile by its file name.
/// </summary>
public sealed class ProjectProfiles
{
    public ProjectProfiles(string projectFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(projectFolder);
        Folder = Path.Combine(projectFolder, ProjectFormat.ProfilesFolder);
    }

    /// <summary>The profiles folder (which may not exist yet).</summary>
    public string Folder { get; }

    /// <summary>The profile files' names in the folder, in name order; none when there is no folder.</summary>
    public IReadOnlyList<string> Names() =>
        Directory.Exists(Folder)
            ? [.. Directory.EnumerateFiles(Folder).Where(IsProfileFile).Select(Path.GetFileName).OfType<string>().Order(StringComparer.OrdinalIgnoreCase)]
            : [];

    /// <summary>Whether <paramref name="path"/> names a kind of file the profiles folder holds.</summary>
    public static bool IsProfileFile(string path) =>
        ProjectFormat.ProfileFileExtensions.Contains(Path.GetExtension(path).ToLowerInvariant());

    /// <summary>The profile named <paramref name="name"/>, loaded to print with; null when the file is gone or no longer usable.</summary>
    public OutputProfile? Load(string name)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        var path = Path.Combine(Folder, Path.GetFileName(name));
        try
        {
            return File.Exists(path) ? OutputProfile.Load(File.ReadAllBytes(path)) : null;
        }
        catch (ProfileException)
        {
            return null;
        }
    }

    /// <summary>
    /// Copies <paramref name="source"/> into the profiles folder under its own name, once it is known to be a CMYK print
    /// profile; <paramref name="name"/> is the file name it has there. A different file of the same name is kept, and
    /// the new one gets a numbered name beside it. Throws <see cref="IOException"/> when it can't be read or written.
    /// </summary>
    public AddProfileResult Add(string source, out string? name)
    {
        ArgumentException.ThrowIfNullOrEmpty(source);
        name = null;
        var bytes = File.ReadAllBytes(source);
        try
        {
            OutputProfile.Load(bytes).Dispose();
        }
        catch (ProfileException e)
        {
            return e.Problem switch
            {
                ProfileProblem.NotCmyk => AddProfileResult.NotCmyk,
                ProfileProblem.NotForPrinting => AddProfileResult.NotForPrinting,
                _ => AddProfileResult.NotAProfile,
            };
        }

        Directory.CreateDirectory(Folder);
        var stem = Path.GetFileNameWithoutExtension(source).Trim().TrimStart('.');
        stem = stem.Length == 0 ? "Profile" : stem;
        var extension = Path.GetExtension(source).ToLowerInvariant() is ".icm" ? ".icm" : ".icc";
        for (var n = 1; ; n++)
        {
            var file = n == 1 ? stem + extension : $"{stem} ({n}){extension}";
            var target = Path.Combine(Folder, file);
            if (!File.Exists(target))
            {
                // Written beside it first, so a half-copied file never looks like a profile.
                var partial = target + ".partial";
                File.WriteAllBytes(partial, bytes);
                File.Move(partial, target);
                name = file;
                return AddProfileResult.Added;
            }

            if (File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes))
            {
                name = file;
                return AddProfileResult.AlreadyThere;
            }
        }
    }
}
