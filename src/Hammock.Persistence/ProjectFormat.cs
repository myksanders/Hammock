using System.Text.Encodings.Web;
using System.Text.Json;

namespace Hammock.Persistence;

/// <summary>
/// The project format on disk (ADR 0012). A project is a folder:
/// <code>
/// project.json        format version, name, sets in order, swatches in order (format 3), art folder and pattern (format 5),
///                     paragraph styles (format 8), symbols (format 9), keywords, the reminder style and text rules
///                     (format 10), print setups (format 13; their ink limit, format 18), the project's light (format 15),
///                     its foil (format 20)
/// schema.json         fields in order
/// cards/&lt;id&gt;.json     one file per card, with its own art link and placement (format 5)
/// templates/&lt;id&gt;.json one file per template (format 2; text faces with weight and italic, format 4; bindings, format 6;
///                     show conditions and folders, format 7; paragraphs, format 8;
///                     reminders off and paragraphs of rules text, format 10; space between paragraphs and
///                     bullets, format 11; paragraph styles hold them too; guides, format 12; a back, format 13;
///                     layers' looks, format 14; blend modes, text outlines and pixel-art
///                     pictures, format 16; symmetrical paths, format 17; rows of colours and pictures in
///                     looks, format 19; layers' finishes, format 20)
/// profiles/           CMYK print profiles the lead adds, which print setups name (format 13)
/// .hammock/           working files (save journal, backups, card art shrunk for the screen); never part of a snapshot
/// </code>
/// Files are UTF-8 JSON, two-space indented, "\n" line endings, keys in a fixed order: saving the same project
/// always writes the same bytes, so snapshots show only real changes.
/// </summary>
public static class ProjectFormat
{
    /// <summary>The format this version of Hammock writes.</summary>
    public const int CurrentVersion = 20;

    public const string ProjectFile = "project.json";
    public const string SchemaFile = "schema.json";
    public const string CardsFolder = "cards";
    public const string TemplatesFolder = "templates";
    public const string WorkFolder = ".hammock";
    public const string GitIgnoreFile = ".gitignore";

    /// <summary>Card art shrunk to the sizes the screen needs, inside <see cref="WorkFolder"/>: decoded once, never in snapshots.</summary>
    public const string ArtCacheFolder = "art-cache";

    /// <summary>
    /// The project's own font files, which text frames use ahead of installed fonts. They are files the lead adds,
    /// not model files: nothing in the format refers to them by path, only by family name.
    /// </summary>
    public const string FontsFolder = "fonts";

    /// <summary>The kinds of font file <see cref="FontsFolder"/> may hold, lower case.</summary>
    public static IReadOnlyList<string> FontFileExtensions { get; } = [".ttf", ".otf", ".ttc"];

    /// <summary>
    /// The project's own graphics (frame pieces, icons, textures), copied in when placed. Templates name them by
    /// their path in this folder (decision H: kept in snapshots; card art is linked from outside instead).
    /// </summary>
    public const string AssetsFolder = "assets";

    /// <summary>
    /// The kinds of picture <see cref="AssetsFolder"/> holds, lower case. SVG drawings aren't among them: placing
    /// one turns it into editable layers instead.
    /// </summary>
    public static IReadOnlyList<string> AssetFileExtensions { get; } = [".png", ".jpg", ".jpeg", ".webp", ".tif", ".tiff", ".psd"];

    /// <summary>
    /// The CMYK print profiles the lead adds (decision W, ADR 0040), which print setups name by file name: kept in
    /// snapshots, so a project prints the same on another computer.
    /// </summary>
    public const string ProfilesFolder = "profiles";

    /// <summary>The kinds of file <see cref="ProfilesFolder"/> may hold, lower case.</summary>
    public static IReadOnlyList<string> ProfileFileExtensions { get; } = [".icc", ".icm"];

    /// <summary>
    /// The folders of files the lead brings into the project, kept in snapshots byte for byte beside the model's
    /// files and written back when one is restored.
    /// </summary>
    public static IReadOnlyList<string> OwnFileFolders { get; } = [AssetsFolder, FontsFolder, ProfilesFolder];

    /// <summary>
    /// Whether a path (forward slashes, relative to the project folder) is one of the lead's own files: anywhere in
    /// <see cref="OwnFileFolders"/>, except a file still being written (".partial") or hidden by the system.
    /// </summary>
    public static bool IsOwnFile(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var name = path[(path.LastIndexOf('/') + 1)..];
        return OwnFileFolders.Any(folder => path.StartsWith(folder + "/", StringComparison.Ordinal))
            && name.Length > 0
            && !name.StartsWith('.')
            && !name.EndsWith(".partial", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(name, "Thumbs.db", StringComparison.OrdinalIgnoreCase)
            && !string.Equals(name, "desktop.ini", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>The .gitignore every project folder gets: Hammock's working files are never part of a snapshot.</summary>
    public static byte[] GitIgnoreContent() => "# Hammock's working files: never part of a snapshot.\n.hammock/\n"u8.ToArray();

    /// <summary>The migrations that bring older projects up to <see cref="CurrentVersion"/>.</summary>
    public static IReadOnlyList<Migration> Migrations { get; } = [new AddTemplates(), new AddSwatches(), new AddFontFaces(), new AddCardArt(), new AddBindings(), new AddShowConditions(), new AddParagraphs(), new AddSymbols(), new AddKeywords(), new AddParagraphSpacing(), new AddGuidesAndMidpoints(), new AddPrintSetupsAndBacks(), new AddLooks(), new AddProjectLight(), new AddBlending(), new AddPathSymmetry(), new AddInkLimits(), new AddMaterials(), new AddFinishes()];

    /// <summary>The folders that hold one file per item. Everything that walks the project's files uses this list.</summary>
    public static IReadOnlyList<string> ItemFolders { get; } = [CardsFolder, TemplatesFolder];

    public static string CardFile(Model.CardId id) => $"{CardsFolder}/{id}.json";

    public static string TemplateFile(Model.TemplateId id) => $"{TemplatesFolder}/{id}.json";

    /// <summary>Whether a path (forward slashes, relative to the project folder) is one of the format's files.</summary>
    public static bool IsProjectFile(string path) =>
        path == ProjectFile || path == SchemaFile || ItemFolders.Any(folder => IsFileIn(folder, path));

    // "folder/name.json", directly in the folder.
    internal static bool IsFileIn(string folder, string path) =>
        path.StartsWith(folder + "/", StringComparison.Ordinal)
        && path.EndsWith(".json", StringComparison.Ordinal)
        && path.IndexOf('/', folder.Length + 1) < 0;

    internal static JsonWriterOptions WriterOptions { get; } = new()
    {
        Indented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keeps "é", "—" and emoji readable in the files
    };

    internal static JsonDocumentOptions ReaderOptions { get; } = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow,
        MaxDepth = 64,
    };
}
