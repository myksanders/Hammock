using System.Text.Encodings.Web;
using System.Text.Json;

namespace Hammock.Persistence;

/// <summary>
/// The project format on disk (ADR 0012). A project is a folder:
/// <code>
/// project.json        format version, name, sets in order
/// schema.json         fields in order
/// cards/&lt;id&gt;.json     one file per card
/// .hammock/           working files (save journal, backups); never part of a snapshot
/// </code>
/// Files are UTF-8 JSON, two-space indented, "\n" line endings, keys in a fixed order: saving the same project
/// always writes the same bytes, so snapshots show only real changes.
/// </summary>
public static class ProjectFormat
{
    /// <summary>The format this version of Hammock writes.</summary>
    public const int CurrentVersion = 1;

    public const string ProjectFile = "project.json";
    public const string SchemaFile = "schema.json";
    public const string CardsFolder = "cards";
    public const string WorkFolder = ".hammock";
    public const string GitIgnoreFile = ".gitignore";

    /// <summary>The .gitignore every project folder gets: Hammock's working files are never part of a snapshot.</summary>
    public static byte[] GitIgnoreContent() => "# Hammock's working files: never part of a snapshot.\n.hammock/\n"u8.ToArray();

    /// <summary>The migrations that bring older projects up to <see cref="CurrentVersion"/>. None yet: v1 is the first format.</summary>
    public static IReadOnlyList<Migration> Migrations { get; } = [];

    public static string CardFile(Model.CardId id) => $"{CardsFolder}/{id}.json";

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
