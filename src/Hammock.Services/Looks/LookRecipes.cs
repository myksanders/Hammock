using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;

namespace Hammock.Services.Looks;

/// <summary>
/// Moving look recipes in and out of projects (ADR 0045). A recipe leaves a project carrying the swatches and card
/// fields its nodes point at, and fits into another by name: a swatch of the same name there is used, or else the
/// swatch's colour as a plain colour; a field of the same name is read, or else the setting is cleared, so the node
/// asks for a field. A picture doesn't travel (ADR 0059): its name does, so the node finds one of that name or says which is missing.
/// </summary>
public static class LookRecipes
{
    /// <summary>
    /// A recipe of <paramref name="nodes"/> in <paramref name="graph"/>: a single group as it is, or several nodes as if
    /// grouped, wired to each other as before. Null <paramref name="name"/> keeps a single group's name.
    /// </summary>
    /// <exception cref="InvalidEditException">The nodes can't make a recipe (none chosen, or unknown kinds in the way).</exception>
    public static LookRecipe Make(Project project, LookGraph graph, IReadOnlyCollection<NodeId> nodes, string? name)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(nodes);
        var chosen = graph.Nodes.Where(n => nodes.Contains(n.Id)).ToList();
        if (chosen.Count == 0)
        {
            throw new InvalidEditException(["Choose the nodes to keep as a recipe."]);
        }

        LookGraph inside;
        string named;
        ValueList<NodeSetting> own = [];
        if (chosen is [{ Inner: { } inner } group])
        {
            inside = inner;
            named = name ?? group.Label ?? "";
            own = [.. group.Settings.Where(s => inner.Ports.Any(p => p.Direction == PortDirection.Input && p.Name == s.Name))];
        }
        else
        {
            named = name ?? "";
            var (grouped, id) = graph.Group(nodes, named, l => NodeCatalogue.OutputType(graph, l.From, l.Output)
                ?? NodeCatalogue.InputType(graph, l.To, l.Input)
                ?? throw new InvalidEditException(["Nodes of a kind Hammock doesn't know can't be kept with what they're wired to."]));
            inside = grouped.Find(id)!.Inner!;
        }

        if (string.IsNullOrWhiteSpace(named))
        {
            throw new InvalidEditException(["A recipe needs a name."]);
        }

        // What the nodes point at travels with them; anything already gone is left behind.
        var kept = new LookRecipe(named.Trim(), inside) { Settings = own }
            .KeepSettings(s => s.Value is not FieldSetting f || project.Schema.Find(f.Field) is not null)
            .MapSettings(v => v.MapColours(c => c is SwatchColour s && project.FindSwatch(s.Swatch) is null ? RgbColour.Black : c));
        var values = kept.Values().ToList();
        var swatches = values.SelectMany(v => v.Colours()).OfType<SwatchColour>()
            .Select(s => s.Swatch).Distinct().Select(id => project.FindSwatch(id)!);
        var fields = values.OfType<FieldSetting>().Select(f => f.Field).Distinct()
            .Select(id => project.Schema.Find(id)!).Select(f => new RecipeField(f.Id, f.Name, f.Type));
        var recipe = kept with { Swatches = [.. swatches], Fields = [.. fields] };
        var problems = recipe.Problems();
        return problems.Count > 0 ? throw new InvalidEditException(problems) : recipe;
    }

    /// <summary>
    /// <paramref name="recipe"/> as a group node at <paramref name="at"/>, made to fit <paramref name="project"/>: its
    /// swatches and fields matched by name, as the class describes.
    /// </summary>
    public static LookNode Fit(Project project, LookRecipe recipe, PanelPoint at)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(recipe);
        var swatches = recipe.Swatches.ToDictionary(
            s => s.Id,
            s => project.Swatches.Find(p => string.Equals(p.Name.Trim(), s.Name.Trim(), StringComparison.OrdinalIgnoreCase)) is { } match
                ? (Colour)new SwatchColour(match.Id)
                : s.Colour);
        var fields = recipe.Fields.ToDictionary(f => f.Id, f => project.Schema.FindByName(f.Name)?.Id);
        return recipe
            .KeepSettings(s => s.Value is not FieldSetting f || fields.GetValueOrDefault(f.Field) is not null)
            .MapSettings(v => v switch
            {
                FieldSetting f => new FieldSetting(fields[f.Field]!.Value),
                _ => v.MapColours(c => c is SwatchColour s ? swatches.GetValueOrDefault(s.Swatch, RgbColour.Black) : c),
            })
            .AsGroup(at);
    }
}
