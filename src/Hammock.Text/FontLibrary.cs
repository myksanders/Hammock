using Avalonia.Media;
using Avalonia.Media.Fonts;
using Hammock.Model.Templates;

namespace Hammock.Text;

/// <summary>
/// The fonts text can use: the project's own font files (its <c>fonts/</c> folder) first, then the fonts
/// installed on the computer. Project fonts travel with the project, so cards set in them look the same on every
/// computer; installed fonts are a convenience. A font that can't be found is reported, never silently replaced.
/// </summary>
public sealed class FontLibrary : IDisposable
{
    private static int _loaded;
    private readonly ProjectFonts? _project;
    private readonly List<ProjectFace> _projectFaces = [];
    private bool _disposed;

    /// <summary>Loads <paramref name="projectFontFiles"/> for text to use, beside the installed fonts.</summary>
    /// <param name="projectFontFiles">The font files, full paths.</param>
    /// <param name="more">Fonts that aren't in files of their own, such as a starting layout's: a name to report and the content.</param>
    public FontLibrary(IEnumerable<string> projectFontFiles, IEnumerable<KeyValuePair<string, byte[]>>? more = null)
    {
        ArgumentNullException.ThrowIfNull(projectFontFiles);
        var unreadable = new List<string>();
        var project = new ProjectFonts(new Uri($"fonts:hammock-project-{Interlocked.Increment(ref _loaded)}"));
        foreach (var (file, content) in projectFontFiles.Select(f => (f, (byte[]?)null)).Concat((more ?? []).Select(f => (f.Key, (byte[]?)f.Value))))
        {
            if (Load(project, file, content) is { } glyphs)
            {
                _projectFaces.Add(ProjectFace.Of(glyphs, file));
            }
            else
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

    /// <summary>Project font files that aren't fonts Hammock can read.</summary>
    public IReadOnlyList<string> UnreadableFiles { get; }

    /// <summary>
    /// Every family text can use, the project's first, then the installed ones, each by name. Looks at every installed
    /// family, so ask once and keep the answer until the fonts change.
    /// </summary>
    public IReadOnlyList<FontFamilyInfo> Families()
    {
        var project = _projectFaces
            .GroupBy(f => f.Family, StringComparer.OrdinalIgnoreCase)
            .Select(g => new FontFamilyInfo(g.First().Family, true, [.. g.Select(f => f.Face).Distinct().OrderBy(f => f.Italic).ThenBy(f => f.Weight)]))
            .ToList();
        var taken = project.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Only names that are really there: some systems list stand-in names ("Arial" set in another font).
        var installed = FontManager.Current.SystemFonts
            .Where(f => !taken.Contains(f.Name)
                && FontManager.Current.TryGetGlyphTypeface(new Typeface(f), out var found) && IsFamily(found, f.Name))
            .Select(f => Info(f, inProject: false))
            .OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase);
        return [.. project.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase), .. installed];
    }

    /// <summary>Whether text in <paramref name="family"/> can be set in that family (as opposed to a stand-in).</summary>
    public bool Has(string family) => Resolve(family, TextStyle.Regular, italic: false).Missing is false;

    /// <summary>The project's font files that hold <paramref name="family"/>'s faces: none when it is only installed, or missing.</summary>
    public IReadOnlyList<string> FilesOf(string family) => [.. Faces(family).Select(f => f.File).Distinct(StringComparer.Ordinal)];

    /// <summary>
    /// The typeface for a style's family and face: the nearest face of the family, from the project before the
    /// computer; the default font, marked missing, when neither has the family.
    /// </summary>
    internal (Typeface Typeface, bool Missing) Resolve(string family, int weight, bool italic)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var style = italic ? FontStyle.Italic : FontStyle.Normal;
        var fontWeight = (FontWeight)weight;
        if (_project is not null && NearestProjectFace(family, weight, italic) is { } own)
        {
            // "collection key#family" is how Avalonia names a family in a font collection of one's own. Avalonia
            // groups a collection's files by their own family names ("Chakra Petch Medium"), so the face is
            // asked for by that name.
            return (new Typeface(new FontFamily($"{_project.Key}#{own.FileFamily}"), style, fontWeight), false);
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

    // The project's face of the family (by its typographic name, or the name its file gives) nearest to the weight
    // and slant asked for: the same slant first, then the closest weight, heavier on a tie as CSS does past 500.
    private ProjectFace? NearestProjectFace(string family, int weight, bool italic) =>
        Faces(family)
            .OrderBy(f => f.Face.Italic != italic)
            .ThenBy(f => Math.Abs(f.Face.Weight - weight))
            .ThenBy(f => weight > TextStyle.Regular ? -f.Face.Weight : f.Face.Weight)
            .FirstOrDefault();

    private IEnumerable<ProjectFace> Faces(string family) =>
        _projectFaces.Where(f => string.Equals(f.Family, family, StringComparison.OrdinalIgnoreCase) || string.Equals(f.FileFamily, family, StringComparison.OrdinalIgnoreCase));

    private static bool IsFamily(GlyphTypeface typeface, string family) =>
        string.Equals(typeface.FamilyName, family, StringComparison.OrdinalIgnoreCase)
        || string.Equals(typeface.TypographicFamilyName, family, StringComparison.OrdinalIgnoreCase);

    private static FontFamilyInfo Info(FontFamily family, bool inProject) =>
        new(family.Name, inProject, [.. family.FamilyTypefaces
            .Select(t => new FontFace((int)t.Weight, t.Style != FontStyle.Normal))
            .Distinct()
            .OrderBy(f => f.Italic)
            .ThenBy(f => f.Weight)]);

    private static GlyphTypeface? Load(ProjectFonts project, string file, byte[]? content)
    {
        try
        {
            // Avalonia keeps reading the stream, so it gets its own copy rather than an open file.
            return project.TryAddGlyphTypeface(new MemoryStream(content ?? File.ReadAllBytes(file), writable: false), out var glyphs) ? glyphs : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// One of the project's font files: the family a designer knows it by (its typographic family, e.g. "Chakra
    /// Petch"), the family its file names (e.g. "Chakra Petch Medium", how Avalonia files it), its face, and the file.
    /// </summary>
    private sealed record ProjectFace(string Family, string FileFamily, FontFace Face, string File)
    {
        public static ProjectFace Of(GlyphTypeface glyphs, string file) => new(
            string.IsNullOrWhiteSpace(glyphs.TypographicFamilyName) ? glyphs.FamilyName : glyphs.TypographicFamilyName,
            glyphs.FamilyName,
            new FontFace((int)glyphs.Weight, glyphs.Style != FontStyle.Normal),
            file);
    }

    /// <summary>A project's font files, registered with Avalonia under a key of their own.</summary>
    private sealed class ProjectFonts(Uri key) : FontCollectionBase
    {
        public override Uri Key => key;
    }
}
