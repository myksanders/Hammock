using System.Buffers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Persistence;

/// <summary>
/// A look recipe as a file of its own, to keep or to share (ADR 0045). The file is JSON:
/// <code>
/// { "hammockRecipe": 3, "name", "note"?,
///   "swatches"?: [{ "id", "name", "colour" }],
///   "fields"?: [{ "id", "name", "type" }],
///   "group": { "settings"?, "ports"?, "nodes", "links" } }
/// </code>
/// "group" is written as in a template's looks (ADR 0044); its "settings" are the values the group itself gives its
/// inputs (format 2, ADR 0048), and any of its values may be a row of colours or name a picture (format 3, ADR 0059; the
/// picture itself doesn't travel); points and rows of colours may be among its "ports" (format 3, ADR 0061). Each recipe is
/// written in the oldest format that holds it, so older Hammocks read what they can. A recipe may come from anyone, so reading
/// it checks it as strictly as a project: its size, its layout and the rules a group must keep. Node kinds it doesn't know are
/// kept; they pass their picture through, as in a project.
/// </summary>
public static class RecipeFile
{
    /// <summary>The extension recipe files have, dot included.</summary>
    public const string Extension = ".hammock-recipe";

    /// <summary>The recipe format this Hammock writes and the newest it reads.</summary>
    public const int CurrentVersion = 3;

    /// <summary>The largest file read: far more than any recipe needs, and far less than would trouble the app.</summary>
    public const int MaxBytes = 4 * 1024 * 1024;

    private const string VersionKey = "hammockRecipe";

    public static byte[] Write(LookRecipe recipe)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        var problems = recipe.Problems();
        if (problems.Count > 0)
        {
            throw new InvalidOperationException(string.Join(" ", problems));
        }

        var buffer = new ArrayBufferWriter<byte>();
        using (var w = new Utf8JsonWriter(buffer, ProjectFormat.WriterOptions))
        {
            w.WriteStartObject();
            w.WriteNumber(VersionKey, VersionFor(recipe));
            w.WriteString("name", recipe.Name);
            if (recipe.Note is { } note)
            {
                w.WriteString("note", note);
            }

            if (!recipe.Swatches.IsEmpty)
            {
                w.WriteStartArray("swatches");
                foreach (var swatch in recipe.Swatches)
                {
                    w.WriteStartObject();
                    w.WriteString("id", swatch.Id.ToString());
                    w.WriteString("name", swatch.Name);
                    w.WritePropertyName("colour");
                    TemplateJson.WriteColour(w, swatch.Colour);
                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }

            if (!recipe.Fields.IsEmpty)
            {
                w.WriteStartArray("fields");
                foreach (var field in recipe.Fields)
                {
                    w.WriteStartObject();
                    w.WriteString("id", field.Id.ToString());
                    w.WriteString("name", field.Name);
                    w.WriteString("type", ProjectWriter.TypeName(field.Type));
                    w.WriteEndObject();
                }

                w.WriteEndArray();
            }

            w.WriteStartObject("group");
            LookJson.WriteSettings(w, recipe.Settings);
            LookJson.WriteGraphBody(w, recipe.Graph);
            w.WriteEndObject();
            w.WriteEndObject();
        }

        buffer.Write("\n"u8);
        return buffer.WrittenSpan.ToArray();
    }

    // The oldest format that can hold it, so older Hammocks can still read what they have the nodes for.
    private static int VersionFor(LookRecipe recipe) =>
        recipe.Values().Any(v => v is ColoursSetting or AssetSetting) || HasNewPorts(recipe.Graph) ? 3 : recipe.Settings.IsEmpty ? 1 : 2;

    private static bool HasNewPorts(LookGraph graph) =>
        graph.Ports.Any(p => p.Type is PortType.Points or PortType.Colours) || graph.Nodes.Any(n => n.Inner is { } inner && HasNewPorts(inner));

    /// <summary>Reads a recipe file's bytes; <paramref name="name"/> is the file's name, for messages.</summary>
    /// <exception cref="ProjectLoadException">The file isn't a recipe this Hammock can read.</exception>
    public static LookRecipe Read(ReadOnlySpan<byte> bytes, string name)
    {
        if (bytes.Length > MaxBytes)
        {
            throw new ProjectLoadException(LoadProblem.Corrupt, name, "The file is too large to be a recipe.");
        }

        JsonObject json;
        try
        {
            json = JsonNode.Parse(bytes, documentOptions: ProjectFormat.ReaderOptions) as JsonObject
                ?? throw new ProjectLoadException(LoadProblem.Corrupt, name, "The file isn't a JSON object.");
        }
        catch (JsonException e)
        {
            throw new ProjectLoadException(LoadProblem.Corrupt, name, $"The file isn't valid JSON: {e.Message}", e);
        }

        var r = new Reader(name, json);
        if (!r.Has(VersionKey))
        {
            throw new ProjectLoadException(LoadProblem.NotAProject, name, "The file isn't a Hammock recipe.");
        }

        var version = r.Int(VersionKey);
        if (version > CurrentVersion)
        {
            throw new ProjectLoadException(LoadProblem.NewerFormat, name, $"The recipe was made by a newer Hammock (recipe format {version}).");
        }

        if (version < 1)
        {
            throw r.Fail($"\"{VersionKey}\" should be 1 or more.");
        }

        var swatches = r.Has("swatches")
            ? r.Array("swatches").Select((node, i) =>
            {
                var s = r.Object(node, $"swatches[{i}]");
                return new Swatch(s.SwatchId("id"), s.String("name"), TemplateJson.ReadColour(s, s.Json["colour"], "colour"));
            }).ToList()
            : [];
        var fields = r.Has("fields")
            ? r.Array("fields").Select((node, i) =>
            {
                var f = r.Object(node, $"fields[{i}]");
                return new RecipeField(f.FieldId("id"), f.String("name"), f.FieldType("type"));
            }).ToList()
            : [];
        var group = r.Object(json["group"], "group");
        var recipe = new LookRecipe(r.String("name"), LookJson.ReadGraph(group))
        {
            Settings = LookJson.ReadSettings(group),
            Note = r.Has("note") ? r.String("note") : null,
            Swatches = [.. swatches],
            Fields = [.. fields],
        };

        var problems = recipe.Problems();
        return problems.Count > 0 ? throw new ProjectLoadException(LoadProblem.BreaksRules, problems.Select(p => $"{name}: {p}").ToList()) : recipe;
    }
}
