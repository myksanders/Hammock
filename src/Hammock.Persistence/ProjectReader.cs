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

        foreach (var sub in ProjectFormat.ItemFolders)
        {
            var dir = Path.Combine(folder, sub);
            if (Directory.Exists(dir))
            {
                paths.AddRange(Directory.EnumerateFiles(dir, "*.json").Select(p => $"{sub}/{Path.GetFileName(p)}"));
            }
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
            if (ProjectFormat.IsProjectFile(path))
            {
                files.Files[path] = Parse(path, () => bytes);
            }
        }

        return files;
    }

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

        var sets = project.Array("sets").Select((node, i) =>
        {
            var set = project.Object(node, $"sets[{i}]");
            var (template, rules) = TemplateJson.ReadSetTemplates(set, schema);
            return new CardSet(set.SetId("id"), set.String("name"), new PhysicalSize(set.Length("cardWidth"), set.Length("cardHeight")), template, rules);
        }).ToImmutableList();

        var swatches = project.Has("swatches")
            ? project.Array("swatches").Select((node, i) =>
            {
                var swatch = project.Object(node, $"swatches[{i}]");
                return new Model.Templates.Swatch(swatch.SwatchId("id"), swatch.String("name"), TemplateJson.ReadColour(swatch, swatch.Json["colour"], "colour"));
            }).ToImmutableList()
            : [];

        var paragraphStyles = project.Has("paragraphStyles")
            ? project.Array("paragraphStyles").Select((node, i) =>
            {
                var style = project.Object(node, $"paragraphStyles[{i}]");
                return new Model.Templates.ParagraphStyle(
                    style.ParagraphStyleId("id"), style.String("name"), TemplateJson.ReadStyle(style.Object(style.Json["style"], "style")));
            }).ToImmutableList()
            : [];

        var symbols = project.Has("symbols")
            ? project.Array("symbols").Select((node, i) => TemplateJson.ReadSymbol(project.Object(node, $"symbols[{i}]"))).ToImmutableList()
            : [];

        var keywords = project.Has("keywords")
            ? project.Array("keywords").Select((node, i) => TemplateJson.ReadKeyword(project.Object(node, $"keywords[{i}]"))).ToImmutableList()
            : [];
        var reminderStyle = project.Has("reminderStyle")
            ? TemplateJson.ReadCharacterStyle(project.Object(project.Json["reminderStyle"], "reminderStyle"))
            : Model.Templates.CharacterStyle.ItalicText;
        var textRules = project.Has("textRules")
            ? project.Array("textRules").Select((node, i) => TemplateJson.ReadTextRule(project.Object(node, $"textRules[{i}]"))).ToImmutableList()
            : [];

        var printSetups = project.Has("printSetups")
            ? project.Array("printSetups").Select((node, i) => PrintSetupJson.Read(project.Object(node, $"printSetups[{i}]"), schema)).ToImmutableList()
            : [];

        var templates = ImmutableSortedDictionary.CreateBuilder<Model.TemplateId, Model.Templates.Template>();
        foreach (var (path, json) in files.Templates)
        {
            var template = TemplateJson.ReadTemplate(new Reader(path, json), schema);
            if (path != ProjectFormat.TemplateFile(template.Id))
            {
                throw new ProjectLoadException(LoadProblem.Corrupt, path, $"The file holds template {template.Id}, but its name says otherwise.");
            }

            templates.Add(template.Id, template);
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

        return new Project(project.String("name"), schema, sets, cards.ToImmutable())
        {
            Templates = templates.ToImmutable(),
            Swatches = swatches,
            ParagraphStyles = paragraphStyles,
            Symbols = symbols,
            Keywords = keywords,
            ReminderStyle = reminderStyle,
            TextRules = textRules,
            Art = ArtJson.ReadSource(project),
            PrintSetups = printSetups,
            Light = project.Has("light") && project.Object(project.Json["light"], "light") is var light
                ? new Model.Templates.GlobalLight(light.DecimalValue(light.Json["angle"], "light.angle"), light.DecimalValue(light.Json["altitude"], "light.altitude"))
                : Model.Templates.GlobalLight.Default,
            Finishes = project.Has("finishes") ? TemplateJson.ReadFinishes(project) : Model.Templates.ProjectFinishes.Default,
        };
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

        return new Card(reader.CardId("id"), reader.SetId("set"), values.ToImmutable()) { Art = ArtJson.ReadCard(reader) };
    }
}
