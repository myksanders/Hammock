using Avalonia.Media;
using Avalonia.Media.Fonts;

namespace Hammock.Text;

/// <summary>
/// The fonts text can use: the project's own font files (its <c>fonts/</c> folder) first, then the fonts
/// installed on the computer. Project fonts travel with the project, so cards set in them look the same on every
/// computer; installed fonts are a convenience. A font that can't be found is reported, never silently replaced.
/// </summary>
public sealed class FontLibrary : IDisposable
{
    /// <summary>The kinds of font file a project's <c>fonts/</c> folder may hold.</summary>
    public static IReadOnlyList<string> FileExtensions { get; } = [".ttf", ".otf", ".ttc"];

    private static int _loaded;
    private readonly ProjectFonts? _project;
    private bool _disposed;

    /// <summary>Loads <paramref name="projectFontFiles"/> for text to use, beside the installed fonts.</summary>
    public FontLibrary(IEnumerable<string> projectFontFiles)
    {
        ArgumentNullException.ThrowIfNull(projectFontFiles);
        var unreadable = new List<string>();
        var project = new ProjectFonts(new Uri($"fonts:hammock-project-{Interlocked.Increment(ref _loaded)}"));
        foreach (var file in projectFontFiles)
        {
            if (!Load(project, file))
            {
                unreadable.Add(file);
            }
        }

        UnreadableFiles = unreadable;
        if (project.Count > 0)
        {
            FontManager.Current.AddFontCollection(project);
            _project = project;
        }
    }

    /// <summary>A library of installed fonts only.</summary>
    public static FontLibrary Installed { get; } = new([]);

    /// <summary>The font files in <paramref name="folder"/> (a project's <c>fonts/</c>), none when it doesn't exist.</summary>
    public static FontLibrary FromFolder(string folder) =>
        new(Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).Where(f => FileExtensions.Contains(Path.GetExtension(f).ToLowerInvariant())).Order(StringComparer.Ordinal)
            : []);

    /// <summary>Project font files that aren't fonts Hammock can read.</summary>
    public IReadOnlyList<string> UnreadableFiles { get; }

    /// <summary>Every family text can use, the project's first, then the installed ones, each by name.</summary>
    public IReadOnlyList<FontFamilyInfo> Families()
    {
        var project = (_project?.Select(f => Info(f, inProject: true)) ?? []).ToList();
        var taken = project.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var installed = FontManager.Current.SystemFonts
            .Where(f => !taken.Contains(f.Name))
            .Select(f => Info(f, inProject: false))
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
        return [.. project.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase), .. installed];
    }

    /// <summary>Whether text in <paramref name="family"/> can be set in that family (as opposed to a stand-in).</summary>
    public bool Has(string family) => Resolve(family, Model.Templates.TextStyle.Regular, italic: false).Missing is false;

    /// <summary>
    /// The typeface for a style's family and face: the nearest face of the family, from the project before the
    /// computer; the default font, marked missing, when neither has the family.
    /// </summary>
    internal (Typeface Typeface, bool Missing) Resolve(string family, int weight, bool italic)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var style = italic ? FontStyle.Italic : FontStyle.Normal;
        var fontWeight = (FontWeight)weight;
        if (_project is not null && _project.TryGetNearestMatch(family, style, fontWeight, FontStretch.Normal, out var own) && IsFamily(own, family))
        {
            // "collection key#family" is how Avalonia names a family in a font collection of one's own.
            return (new Typeface(new FontFamily($"{_project.Key}#{family}"), style, fontWeight), false);
        }

        var installed = new Typeface(family, style, fontWeight);
        if (FontManager.Current.TryGetGlyphTypeface(installed, out var found) && IsFamily(found, family))
        {
            return (installed, false);
        }

        return (new Typeface(FontManager.Current.DefaultFontFamily, style, fontWeight), true);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_project is not null)
        {
            FontManager.Current.RemoveFontCollection(_project.Key);
        }
    }

    private static bool IsFamily(GlyphTypeface typeface, string family) =>
        string.Equals(typeface.FamilyName, family, StringComparison.OrdinalIgnoreCase)
        || string.Equals(typeface.TypographicFamilyName, family, StringComparison.OrdinalIgnoreCase);

    private static FontFamilyInfo Info(FontFamily family, bool inProject) =>
        new(family.Name, inProject, [.. family.FamilyTypefaces
            .Select(t => new FontFace((int)t.Weight, t.Style != FontStyle.Normal))
            .Distinct()
            .OrderBy(f => f.Italic)
            .ThenBy(f => f.Weight)]);

    private static bool Load(ProjectFonts project, string file)
    {
        try
        {
            // Avalonia keeps reading the stream, so it gets its own copy rather than an open file.
            return project.TryAddGlyphTypeface(new MemoryStream(File.ReadAllBytes(file), writable: false), out _);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>A project's font files, registered with Avalonia under a key of their own.</summary>
    private sealed class ProjectFonts(Uri key) : FontCollectionBase
    {
        public override Uri Key => key;
    }
}
