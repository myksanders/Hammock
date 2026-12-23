namespace Hammock.Model.Templates;

/// <summary>A card field a recipe reads, as the project it came from had it: matched by name where it's used (ADR 0045).</summary>
public sealed record RecipeField(FieldId Id, string Name, FieldType Type);

/// <summary>
/// A look recipe (ADR 0045): a group of nodes kept apart from any project, to use again or to share. <see cref="Graph"/>
/// is the group's inside, with its ports. A recipe can't point into a project, so it carries what its nodes point at:
/// the <see cref="Swatches"/> its colours use (with their colours) and the <see cref="Fields"/> it reads (by name).
/// </summary>
public sealed record LookRecipe(string Name, LookGraph Graph)
{
    /// <summary>A line on what the recipe does, for whoever it's shared with; null for none.</summary>
    public string? Note { get; init; }

    public ValueList<Swatch> Swatches { get; init; } = [];

    public ValueList<RecipeField> Fields { get; init; } = [];

    /// <summary>
    /// The values the group gives its own inputs when nothing is wired to them: a drop shadow's size, colour and
    /// angle, shown on the group as one panel. Named after the graph's input ports.
    /// </summary>
    public ValueList<NodeSetting> Settings { get; init; } = [];

    /// <summary>What's wrong with the recipe as a stand-alone piece; empty when nothing is.</summary>
    public IReadOnlyList<string> Problems()
    {
        var problems = new List<string>();
        Editing.TemplateValidator.CheckRecipe(this, problems);
        return problems;
    }

    /// <summary>The recipe as a group node, named after it, with a new ID.</summary>
    public LookNode AsGroup(PanelPoint at) => new(NodeId.New(), LookGraph.GroupKind, at, Settings) { Label = Name, Inner = Graph };

    /// <summary>The recipe with each value, its group's own and its nodes', put through <paramref name="map"/>.</summary>
    public LookRecipe MapSettings(Func<LookValue, LookValue> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return this with { Graph = Graph.MapSettings(map), Settings = [.. Settings.Select(s => s with { Value = map(s.Value) })] };
    }

    /// <summary>The recipe with only the settings <paramref name="keep"/> accepts, its group's own and its nodes'.</summary>
    public LookRecipe KeepSettings(Func<NodeSetting, bool> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        return this with { Graph = Graph.KeepSettings(keep), Settings = [.. Settings.Where(keep)] };
    }

    /// <summary>Every value the recipe holds: its group's own and its nodes'.</summary>
    public IEnumerable<LookValue> Values() => Settings.Select(s => s.Value).Concat(Graph.AllNodes().SelectMany(n => n.Settings).Select(s => s.Value));
}
