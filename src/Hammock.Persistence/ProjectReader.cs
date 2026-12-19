using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Units;

namespace Hammock.Persistence;

/// <summary>
/// Reads a project from its files, upgrading older formats first. Every problem becomes a
/// <see cref="ProjectLoadException"/> naming the file; nothing else escapes.
/// </summary>
public static class ProjectReader
{
    /// <summary>Parses the files in a folder. Doesn't decode them yet, so migrations can rewrite them first.</summary>
    public static ProjectFiles ReadFiles(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (!Directory.Exists(folder))
        {
            throw new ProjectLoadException(LoadProblem.NotFound, null, $"The folder {folder} doesn't exist.");
        }

        if (!File.Exists(Path.Combine(folder, ProjectFormat.ProjectFile)))
        {
            throw new ProjectLoadException(LoadProblem.NotAProject, null, $"The folder {folder} has no {ProjectFormat.ProjectFile}.");
        }

        var files = new ProjectFiles();
        var paths = new List<string> { ProjectFormat.ProjectFile };
        if (File.Exists(Path.Combine(folder, ProjectFormat.SchemaFile)))
        {
            paths.Add(ProjectFormat.SchemaFile);
        }

        var cards = Path.Combine(folder, ProjectFormat.CardsFolder);
        if (Directory.Exists(cards))
        {
            paths.AddRange(Directory.EnumerateFiles(cards, "*.json").Select(p => $"{ProjectFormat.CardsFolder}/{Path.GetFileName(p)}"));
        }

        foreach (var path in paths)
        {
            files.Files[path] = Parse(path, () => File.ReadAllBytes(Path.Combine(folder, path)));
        }

        return files;
    }

    /// <summary>
    /// Parses project files held in memory (e.g. from a snapshot), keyed by their path in the folder with
    /// forward slashes. Files that aren't part of the format are ignored, as they are in a folder.
    /// </summary>
    public static ProjectFiles ReadFiles(IReadOnlyDictionary<string, byte[]> contents)
    {
        ArgumentNullException.ThrowIfNull(contents);
        if (!contents.ContainsKey(ProjectFormat.ProjectFile))
        {
            throw new ProjectLoadException(LoadProblem.NotAProject, null, $"There is no {ProjectFormat.ProjectFile}.");
        }

        var files = new ProjectFiles();
        foreach (var (path, bytes) in contents)
        {
            if (path == ProjectFormat.ProjectFile || path == ProjectFormat.SchemaFile || IsCardFile(path))
            {
                files.Files[path] = Parse(path, () => bytes);
            }
        }

        return files;
    }

    private static bool IsCardFile(string path) =>
        path.StartsWith(ProjectFormat.CardsFolder + "/", StringComparison.Ordinal)
        && path.EndsWith(".json", StringComparison.Ordinal)
        && path.IndexOf('/', ProjectFormat.CardsFolder.Length + 1) < 0;

    /// <summary>Upgrades the files to the current format and decodes them into a valid project.</summary>
    /// <returns>The project, and the format version the files were in.</returns>
    public static (Project Project, int FromVersion) Decode(ProjectFiles files, IReadOnlyList<Migration> migrations, int currentVersion = ProjectFormat.CurrentVersion)
    {
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(migrations);
        var version = Version(files);
        Migrate(files, version, migrations, currentVersion);
        var project = DecodeCurrent(files);
        var problems = ProjectValidator.Validate(project);
        return problems.Count > 0 ? throw new ProjectLoadException(LoadProblem.BreaksRules, problems) : (project, version);
    }

    private static JsonObject Parse(string path, Func<byte[]> read)
    {
        try
        {
            var bytes = read();
            return JsonNode.Parse(bytes, documentOptions: ProjectFormat.ReaderOptions) as JsonObject
                ?? throw new ProjectLoadException(LoadProblem.Corrupt, path, "The file isn't a JSON object.");
        }
        catch (JsonException e)
        {
            throw new ProjectLoadException(LoadProblem.Corrupt, path, $"The file isn't valid JSON: {e.Message}", e);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new ProjectLoadException(LoadProblem.Unreadable, path, e.Message, e);
        }
    }

    // The folder's version is project.json's. Every file must agree: a mix means files from different
    // Hammock versions were combined, and guessing could lose data.
    private static int Version(ProjectFiles files)
    {
        var version = FormatOf(ProjectFormat.ProjectFile, files.Project);
        foreach (var (path, json) in files.Files)
        {
            if (FormatOf(path, json) != version)
            {
                throw new ProjectLoadException(LoadProblem.Corrupt, path, $"The file is in format {FormatOf(path, json)} but the project is in format {version}.");
            }
        }

        return version;
    }

    private static int FormatOf(string path, JsonObject json) =>
        json["format"] is JsonValue v && v.TryGetValue<int>(out var n) && n >= 0
            ? n
            : throw new ProjectLoadException(LoadProblem.Corrupt, path, "The file has no format version.");

    private static void Migrate(ProjectFiles files, int version, IReadOnlyList<Migration> migrations, int currentVersion)
    {
        if (version > currentVersion)
        {
            throw new ProjectLoadException(LoadProblem.NewerFormat, ProjectFormat.ProjectFile, $"The project is in format {version}; this Hammock reads up to format {currentVersion}.");
        }

        for (var v = version; v < currentVersion; v++)
        {
            var migration = migrations.SingleOrDefault(m => m.FromVersion == v)
                ?? throw new ProjectLoadException(LoadProblem.Corrupt, ProjectFormat.ProjectFile, $"There is no way to upgrade format {v}.");
            try
            {
                migration.Apply(files);
            }
            catch (ProjectLoadException)
            {
                throw;
            }
            catch (Exception e)
            {
                throw new ProjectLoadException(LoadProblem.Corrupt, null, $"Upgrading from format {v} failed: {e.Message}", e);
            }

            foreach (var json in files.Files.Values)
            {
                json["format"] = v + 1;
            }
        }
    }

    private static Project DecodeCurrent(ProjectFiles files)
    {
        var project = new Reader(ProjectFormat.ProjectFile, files.Project);
        var sets = project.Array("sets").Select((node, i) =>
        {
            var set = project.Object(node, $"sets[{i}]");
            return new CardSet(set.SetId("id"), set.String("name"), new PhysicalSize(set.Length("cardWidth"), set.Length("cardHeight")));
        }).ToImmutableList();

        var schema = Schema.Empty;
        if (files.Files.TryGetValue(ProjectFormat.SchemaFile, out var schemaJson))
        {
            var reader = new Reader(ProjectFormat.SchemaFile, schemaJson);
            schema = new Schema(reader.Array("fields").Select((node, i) =>
            {
                var field = reader.Object(node, $"fields[{i}]");
                var type = field.FieldType("type");
                ImmutableList<string> choices = type is Model.FieldType.Choice or Model.FieldType.MultiChoice
                    ? [.. field.Array("choices").Select((c, j) => field.StringValue(c, $"choices[{j}]"))]
                    : [];
                return new FieldDef(field.FieldId("id"), field.String("name"), type, choices);
            }).ToImmutableList());
        }

        var cards = ImmutableSortedDictionary.CreateBuilder<CardId, Card>();
        foreach (var (path, json) in files.Cards)
        {
            var card = DecodeCard(path, json, schema);
            if (path != ProjectFormat.CardFile(card.Id))
            {
                throw new ProjectLoadException(LoadProblem.Corrupt, path, $"The file holds card {card.Id}, but its name says otherwise.");
            }

            cards.Add(card.Id, card);
        }

        return new Project(project.String("name"), schema, sets, cards.ToImmutable());
    }

    private static Card DecodeCard(string path, JsonObject json, Schema schema)
    {
        var reader = new Reader(path, json);
        var values = ImmutableDictionary.CreateBuilder<FieldId, FieldValue>();
        foreach (var (key, node) in reader.Object(json["values"], "values").Json)
        {
            var id = reader.ParseFieldId(key, "values");
            var field = schema.Find(id) ?? throw reader.Fail($"There's a value for field {key}, which isn't in the schema.");
            values[id] = reader.Value(node, field);
        }

        return new Card(reader.CardId("id"), reader.SetId("set"), values.ToImmutable());
    }

    // Typed access to one JSON object, with errors that say which file and which key.
    private sealed record Reader(string Path, JsonObject Json)
    {
        public ProjectLoadException Fail(string detail) => new(LoadProblem.Corrupt, Path, detail);

        public string String(string key) => StringValue(Json[key], key);

        public string StringValue(JsonNode? node, string where) =>
            node is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : throw Fail($"\"{where}\" should be text.");

        public JsonArray Array(string key) => Json[key] as JsonArray ?? throw Fail($"\"{key}\" should be a list.");

        public Reader Object(JsonNode? node, string where) =>
            node is JsonObject o ? new Reader(Path, o) : throw Fail($"\"{where}\" should be an object.");

        public CardId CardId(string key) => new(Guid(key));

        public SetId SetId(string key) => new(Guid(key));

        public FieldId FieldId(string key) => ParseFieldId(String(key), key);

        public FieldId ParseFieldId(string text, string where) =>
            System.Guid.TryParseExact(text, "N", out var g) ? new(g) : throw Fail($"\"{where}\" has a malformed ID \"{text}\".");

        public Length Length(string key) =>
            LengthText.TryParse(String(key), CultureInfo.InvariantCulture, LengthUnit.Millimetre, out var length) && length > Model.Units.Length.Zero
                ? length
                : throw Fail($"\"{key}\" should be a positive length like \"63mm\".");

        public FieldType FieldType(string key) => String(key) switch
        {
            "text" => Model.FieldType.Text,
            "multilineText" => Model.FieldType.MultilineText,
            "number" => Model.FieldType.Number,
            "choice" => Model.FieldType.Choice,
            "multiChoice" => Model.FieldType.MultiChoice,
            "yesNo" => Model.FieldType.YesNo,
            var other => throw Fail($"\"{key}\" is an unknown field type \"{other}\"."),
        };

        public FieldValue Value(JsonNode? node, FieldDef field)
        {
            var kind = node?.GetValueKind();
            return (field.Type, kind) switch
            {
                (Model.FieldType.Text or Model.FieldType.MultilineText, JsonValueKind.String) => new TextValue(node!.GetValue<string>()),
                (Model.FieldType.Number, JsonValueKind.Number) => new NumberValue(Number(node!, field)),
                (Model.FieldType.Number, JsonValueKind.String) => new PlaceholderValue(node!.GetValue<string>()),
                (Model.FieldType.Choice, JsonValueKind.String) => new ChoiceValue(node!.GetValue<string>()),
                (Model.FieldType.MultiChoice, JsonValueKind.Array) =>
                    new MultiChoiceValue([.. node!.AsArray().Select((c, i) => StringValue(c, $"{field.Name}[{i}]"))]),
                (Model.FieldType.YesNo, JsonValueKind.True or JsonValueKind.False) => new YesNoValue(node!.GetValue<bool>()),
                _ => throw Fail($"The value of \"{field.Name}\" doesn't fit a {ProjectWriter.TypeName(field.Type)} field."),
            };
        }

        private decimal Number(JsonNode node, FieldDef field)
        {
            try
            {
                return node.GetValue<decimal>();
            }
            catch (Exception e) when (e is FormatException or OverflowException or InvalidOperationException)
            {
                throw new ProjectLoadException(LoadProblem.Corrupt, Path, $"The number in \"{field.Name}\" is out of range.", e);
            }
        }

        private Guid Guid(string key) =>
            System.Guid.TryParseExact(String(key), "N", out var g) ? g : throw Fail($"\"{key}\" has a malformed ID.");
    }
}
