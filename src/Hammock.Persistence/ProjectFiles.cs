using System.Globalization;
using System.Text.Json.Nodes;
using Hammock.Model.Units;

namespace Hammock.Persistence;

/// <summary>
/// A project's files as parsed JSON, keyed by path relative to the project folder ("project.json",
/// "cards/0193….json"). Migrations rewrite these before the project is read.
/// </summary>
public sealed class ProjectFiles
{
    public SortedDictionary<string, JsonObject> Files { get; } = new(StringComparer.Ordinal);

    public JsonObject Project => Files[ProjectFormat.ProjectFile];

    public IEnumerable<KeyValuePair<string, JsonObject>> Cards =>
        Files.Where(f => ProjectFormat.IsFileIn(ProjectFormat.CardsFolder, f.Key));

    public IEnumerable<KeyValuePair<string, JsonObject>> Templates =>
        Files.Where(f => ProjectFormat.IsFileIn(ProjectFormat.TemplatesFolder, f.Key));
}

/// <summary>
/// Upgrades a project from one format version to the next. Every format change ships with one, so a project
/// saved by any earlier Hammock still opens. Migrations run in memory; the files on disk are rewritten in the
/// new format (after a backup) only when the project is next saved.
/// </summary>
public abstract class Migration
{
    /// <summary>The version this migration reads; it produces <c>FromVersion + 1</c>.</summary>
    public abstract int FromVersion { get; }

    /// <summary>Rewrites the files in place. Don't touch the "format" numbers: the loader updates them.</summary>
    public abstract void Apply(ProjectFiles files);
}

/// <summary>
/// Format 1 → 2: templates arrive. Format 1 has none, and a set without "template" or "templateRules" has
/// none, so the files need nothing but their new format number.
/// </summary>
internal sealed class AddTemplates : Migration
{
    public override int FromVersion => 1;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 2 → 3: swatches arrive. A project without "swatches" has none, and no colour refers to one, so the
/// files need nothing but their new format number.
/// </summary>
internal sealed class AddSwatches : Migration
{
    public override int FromVersion => 2;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 4 lets a text style name its face: <c>"weight"</c> and <c>"italic"</c>, left out for regular upright
/// text. Every format 3 style already means exactly that, so nothing changes.
/// </summary>
internal sealed class AddFontFaces : Migration
{
    public override int FromVersion => 3;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 5 links card art (decision E): <c>"art"</c> in <c>project.json</c> (the art folder and file name pattern)
/// and in card files (a card's own link and placement). A format 4 project has no art links, which is what their
/// absence means, so nothing changes.
/// </summary>
internal sealed class AddCardArt : Migration
{
    public override int FromVersion => 4;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 6 lets a template bind layer properties to fields (ADR 0025): <c>"bindings"</c> in template files, left out
/// when there are none. A format 5 template has none, which is what its absence means, so nothing changes.
/// </summary>
internal sealed class AddBindings : Migration
{
    public override int FromVersion => 5;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 7 (ADR 0027) adds folders (<c>"folder": true</c> on a group, left out otherwise) and show conditions
/// (<c>"showWhen"</c> in template files). The "visible" binding of format 6 becomes a show condition that means the
/// same: shown when the field has a value, or for a yes/no field when it says yes. A layer the binding showed in spite
/// of its own eye being off is switched on, so every card looks exactly as before.
/// </summary>
internal sealed class AddShowConditions : Migration
{
    public override int FromVersion => 6;

    public override void Apply(ProjectFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        var yesNo = (files.Files.TryGetValue(ProjectFormat.SchemaFile, out var schema) ? schema["fields"] as JsonArray : null)?
            .OfType<JsonObject>()
            .Where(f => (string?)f["type"] == "yesNo")
            .Select(f => (string?)f["id"])
            .ToHashSet(StringComparer.Ordinal) ?? [];

        foreach (var (_, template) in files.Templates)
        {
            if (template["bindings"] is not JsonArray bindings)
            {
                continue;
            }

            var shown = bindings.OfType<JsonObject>().Where(b => (string?)b["property"] == "visible").ToList();
            if (shown.Count == 0)
            {
                continue;
            }

            var conditions = new JsonArray();
            foreach (var binding in shown)
            {
                var field = (string?)binding["field"];
                var layer = (string?)binding["layer"];
                var clause = yesNo.Contains(field ?? "")
                    ? new JsonObject { ["field"] = field, ["test"] = "is", ["values"] = new JsonArray(true) }
                    : new JsonObject { ["field"] = field, ["test"] = "isNotEmpty" };
                conditions.Add(new JsonObject { ["layer"] = layer, ["when"] = new JsonArray(clause) });
                bindings.Remove(binding);
                if (template["layers"] is JsonArray layers && Find(layers, layer) is { } found)
                {
                    found["visible"] = true;
                }
            }

            // Keys in the order format 7 writes them: "showWhen" after "bindings", before "rules".
            var ordered = template.ToList();
            template.Clear();
            foreach (var (key, value) in ordered)
            {
                if (key == "bindings" && bindings.Count == 0)
                {
                    continue;
                }

                if (key == "rules")
                {
                    template["showWhen"] = conditions;
                }

                template[key] = value;
            }

            if (!template.ContainsKey("showWhen"))
            {
                template["showWhen"] = conditions;
            }
        }
    }

    private static JsonObject? Find(JsonArray layers, string? id)
    {
        foreach (var layer in layers.OfType<JsonObject>())
        {
            if ((string?)layer["id"] == id)
            {
                return layer;
            }

            if (layer["layers"] is JsonArray children && Find(children, id) is { } found)
            {
                return found;
            }
        }

        return null;
    }
}

/// <summary>
/// Format 7 → 8: text frames hold paragraphs (ADR 0029). A frame's words and style become its one paragraph; the
/// style's vertical alignment and smallest size move to the frame's fit, the smallest size as a fraction of the size.
/// Paragraph styles arrive too: a project without "paragraphStyles" has none.
/// </summary>
internal sealed class AddParagraphs : Migration
{
    public override int FromVersion => 7;

    public override void Apply(ProjectFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        foreach (var (_, template) in files.Templates)
        {
            if (template["layers"] is JsonArray layers)
            {
                Upgrade(layers);
            }
        }
    }

    private static void Upgrade(JsonArray layers)
    {
        foreach (var layer in layers.OfType<JsonObject>())
        {
            if (layer["layers"] is JsonArray children)
            {
                Upgrade(children);
            }

            if ((string?)layer["type"] == "text" && layer["style"] is JsonObject style)
            {
                UpgradeText(layer, style);
            }
        }
    }

    private static void UpgradeText(JsonObject layer, JsonObject style)
    {
        var fit = new JsonObject();
        if (style["verticalAlign"] is { } vertical && (string?)vertical != "top")
        {
            fit["verticalAlign"] = (string?)vertical;
        }

        if ((string?)style["minimumSize"] is { } minimum && (string?)style["size"] is { } size
            && LengthText.TryParse(minimum, CultureInfo.InvariantCulture, LengthUnit.Point, out var min)
            && LengthText.TryParse(size, CultureInfo.InvariantCulture, LengthUnit.Point, out var full)
            && min < full && min > Length.Zero)
        {
            fit["shrinkTo"] = min.Points / full.Points;
        }

        style.Remove("verticalAlign");
        style.Remove("minimumSize");

        // Keys in the order format 8 writes them: "paragraphs" where "content" was, then "fit" where "style" was.
        var ordered = layer.ToList();
        layer.Clear();
        foreach (var (key, value) in ordered)
        {
            switch (key)
            {
                case "content":
                    var content = value;
                    layer["paragraphs"] = new JsonArray(new JsonObject { ["content"] = content, ["style"] = style });
                    break;
                case "style":
                    if (fit.Count > 0)
                    {
                        layer["fit"] = fit;
                    }

                    break;
                default:
                    layer[key] = value;
                    break;
            }
        }
    }
}


/// <summary>
/// Format 8 → 9: symbols arrive (ADR 0030). A project without "symbols" has none, and card data is read the same
/// way, so the files need nothing but their new format number.
/// </summary>
internal sealed class AddSymbols : Migration
{
    public override int FromVersion => 8;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 9 → 10: the keyword glossary (ADR 0031) and text rules (ADR 0032) arrive. A project without "keywords" or
/// "textRules" has none, no paragraph is rules text and every template shows reminders, so the files need nothing but
/// their new format number.
/// </summary>
internal sealed class AddKeywords : Migration
{
    public override int FromVersion => 9;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 10 to 11 (decision S, ADR 0035): a paragraph's look may set the space between the paragraphs of a field's value,
/// and the bullet and indent of its bulleted ones. A format 10 file has none of these, which reads as no space, the round
/// bullet and an indent just after it, so the files need nothing but their new format number.
/// </summary>
internal sealed class AddParagraphSpacing : Migration
{
    public override int FromVersion => 10;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 11 to 12: a template may hold ruler guides (ADR 0036), and a gradient's stops a midpoint (ADR 0037). A format 11
/// template has no guides and every midpoint halfway, so the files need nothing but their new format number.
/// </summary>
internal sealed class AddGuidesAndMidpoints : Migration
{
    public override int FromVersion => 11;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 12 to 13 (ADR 0041): a project may hold print setups, and a template may name its back. A format 12 project has
/// neither, so the files need nothing but their new format number.
/// </summary>
internal sealed class AddPrintSetupsAndBacks : Migration
{
    public override int FromVersion => 12;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>Format 13 to 14: templates may hold layers' looks (Phase 5, ADR 0044); a template without them reads as before.</summary>
internal sealed class AddLooks : Migration
{
    public override int FromVersion => 13;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>Format 14 to 15: the project may hold its light (Phase 5, step 4); a project without one has the usual light.</summary>
internal sealed class AddProjectLight : Migration
{
    public override int FromVersion => 14;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 15 → 16 (ADR 0051): layers may have a blend mode, text frames an outline and pictures hard-edged pixels. Older
/// layers blend normally, and their text and pictures stay as they were, so nothing in their files changes.
/// </summary>
internal sealed class AddBlending : Migration
{
    public override int FromVersion => 15;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>Format 16 → 17 (ADR 0055): a path may be symmetrical, holding one side and its axes. Older paths hold all of themselves.</summary>
internal sealed class AddPathSymmetry : Migration
{
    public override int FromVersion => 16;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 17 → 18 (ADR 0058): a print setup says how much ink its shop allows. Older setups get the usual limit, which only
/// adds a warning.
/// </summary>
internal sealed class AddInkLimits : Migration
{
    private const int Usual = 300; // as PrintSetup.StandardInkLimit was then; migrations never change

    public override int FromVersion => 17;

    public override void Apply(ProjectFiles files)
    {
        ArgumentNullException.ThrowIfNull(files);
        if (files.Project["printSetups"] is JsonArray setups)
        {
            foreach (var setup in setups.OfType<JsonObject>())
            {
                setup.TryAdd("inkLimit", Usual);
            }
        }
    }
}

/// <summary>
/// Format 18 → 19 (ADR 0059, 0061): a look's node may hold a row of colours or name one of the project's pictures, a group may take and
/// give points and rows of colours on wires, and there are more kinds of nodes. Older looks have none of these.
/// </summary>
internal sealed class AddMaterials : Migration
{
    public override int FromVersion => 18;

    public override void Apply(ProjectFiles files)
    {
    }
}

/// <summary>
/// Format 19 → 20 (ADR 0062): layers may be finished with foil, gloss or raised, let finishes beneath through, and have finishes wired in
/// their looks; rules may change a layer's finish; and the project may hold its foil. Older projects are plain ink on silver
/// foil nobody uses, so nothing in their files changes.
/// </summary>
internal sealed class AddFinishes : Migration
{
    public override int FromVersion => 19;

    public override void Apply(ProjectFiles files)
    {
    }
}
