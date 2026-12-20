using System.Text.Json.Nodes;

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
