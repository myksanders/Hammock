using System.Collections.Frozen;
using Hammock.Model.Templates;

namespace Hammock.Evaluation.Looks;

/// <summary>A node worth adding next, and which of its ports the wire goes into (or, looking back, comes out of).</summary>
/// <param name="Kind">The node's kind.</param>
/// <param name="Port">The port of the new node that takes the wire.</param>
/// <param name="IsLikely">Whether it is what people most often want there, rather than only fitting.</param>
public sealed record NodeSuggestion(string Kind, string Port, bool IsLikely);

/// <summary>
/// Which nodes can go on a wire, best first (ADR 0050). What fits is decided by the types alone, so nothing offered can
/// fail to connect; the order comes from what usually follows what in the classic effects.
/// </summary>
public static class NodeSuggestions
{
    // What usually follows an output of each type, best first: a kind, and the input that takes the wire if not its first.
    private static readonly FrozenDictionary<PortType, string[]> After = new Dictionary<PortType, string[]>
    {
        [PortType.Picture] = ["picture.blur", "picture.fill", "picture.blend:Above", "picture.offset", "colour.levels", "picture.mask", "picture.transform", "picture.warp"],
        [PortType.Shape] = ["shape.fill", "shape.offset", "shape.outline", "shape.round-corners", "points.edge", "shape.copies", "points.scatter", "shape.dashes", "shape.roughen"],
        [PortType.Points] = ["shape.copies", "shape.fill-copies", "points.vary", "picture.copies"],
        [PortType.Colours] = ["shape.fill-copies"],
        [PortType.Number] = ["value.math", "value.map-range", "value.number-to-length", "logic.compare", "picture.opacity"],
        [PortType.Length] = ["value.scale-length", "picture.blur", "shape.offset", "shape.outline", "picture.grow"],
        [PortType.Colour] = ["shape.fill", "picture.fill", "value.mix-colours", "picture.gradient", "logic.switch-colour:Then"],
        [PortType.YesNo] = ["logic.switch-picture", "logic.switch-colour", "logic.switch-number"],
        [PortType.Text] = ["logic.choose-colour", "logic.compare-text", "logic.choose-picture"],
    }.ToFrozenDictionary();

    // Better known: what usually follows a kind of node, before what follows its type.
    private static readonly FrozenDictionary<string, string[]> AfterKind = new Dictionary<string, string[]>
    {
        [NodeCatalogue.LayerIn] = ["picture.alpha", "picture.distance", "picture.blend:Above", "colour.hue-saturation", "picture.warp", "picture.pattern:Tone"],
        ["picture.alpha"] = ["picture.blur", "picture.grow", "picture.offset", "picture.fill"],
        ["picture.distance"] = ["picture.blur", "picture.height-to-normal", "colour.gradient-map", "colour.curves", "picture.warp:By"],
        ["picture.blur"] = ["picture.offset", "picture.height-to-normal", "picture.fill", "picture.blend:Below"],
        ["picture.offset"] = ["picture.fill", "picture.blend:Below"],
        ["picture.fill"] = ["picture.blend:Below", "picture.mask", "picture.opacity"],
        ["picture.height-to-normal"] = [NodeCatalogue.Light],
        [NodeCatalogue.Light] = ["picture.blend:Above", "picture.mask", "colour.levels"],
        ["picture.noise"] = ["colour.levels", "colour.threshold", "colour.gradient-map", "picture.mask", "picture.height-to-normal", "picture.warp:By", "picture.streak-blur"],
        ["picture.pattern"] = ["picture.fill", "picture.mask:Mask", "picture.height-to-normal", "colour.gradient-map", "picture.transform"],
        ["picture.file"] = ["picture.mask", "picture.blend:Above", "colour.levels", "picture.height-to-normal", "picture.warp:By"],
        ["picture.art"] = ["picture.mask", "picture.blend:Above", "picture.warp", "colour.gradient-map", "picture.pattern:Tone"],
        ["picture.warp"] = ["picture.blend:Above", "picture.fill", "picture.mask"],
        ["picture.transform"] = ["picture.fill", "picture.blend:Below", "picture.opacity"],
        ["picture.streak-blur"] = ["picture.blend:Above", "colour.levels", "picture.height-to-normal", "picture.fill"],
        ["picture.gradient"] = ["picture.mask", "picture.blend:Above"],
        ["picture.solid"] = ["picture.mask", "picture.blend:Below"],
        ["shape.fill"] = ["picture.blend:Below", "picture.blur", "picture.mask"],
        ["shape.offset"] = ["shape.combine", "shape.fill"],
        ["shape.make"] = ["shape.copies", "shape.fill-copies", "shape.transform", "shape.fill"],
        ["shape.copies"] = ["shape.fill", "shape.combine"],
        ["shape.fill-copies"] = ["picture.blend:Above", "picture.mask"],
        ["picture.copies"] = ["picture.blend:Below", "picture.mask"],
        ["shape.roughen"] = ["shape.fill", "shape.outline"],
        ["shape.dashes"] = ["shape.fill"],
        ["points.circle"] = ["shape.copies", "shape.fill-copies", "points.vary", "picture.copies"],
        ["points.scatter"] = ["points.vary", "shape.fill-copies", "shape.copies", "picture.copies"],
        ["points.vary"] = ["shape.fill-copies", "shape.copies", "picture.copies"],
    }.ToFrozenDictionary();

    // What usually gives an input of each type.
    private static readonly FrozenDictionary<PortType, string[]> Before = new Dictionary<PortType, string[]>
    {
        [PortType.Picture] = ["picture.solid", "picture.gradient", "picture.noise", "picture.pattern", "picture.file", "picture.blur", "shape.fill"],
        [PortType.Shape] = ["shape.make", "shape.offset", "shape.round-corners", "shape.outline"],
        [PortType.Points] = ["points.edge", "points.circle", "points.grid", "points.scatter", "points.vary"],
        [PortType.Colours] = ["value.colours", "logic.choose-colours"],
        [PortType.Number] = ["card.field:Number", "value.number", "value.math", "value.map-range", "value.random"],
        [PortType.Length] = ["value.length", "value.number-to-length", "value.scale-length"],
        [PortType.Colour] = ["value.colour", "logic.choose-colour", "value.mix-colours"],
        [PortType.YesNo] = ["logic.compare-text", "logic.compare", "card.field:Yes/No"],
        [PortType.Text] = ["card.field:Text", "value.text"],
    }.ToFrozenDictionary();

    /// <summary>
    /// The nodes that can take an output of <paramref name="type"/>, best first; <paramref name="from"/> is the kind of
    /// node it comes from, when known.
    /// </summary>
    public static IReadOnlyList<NodeSuggestion> Following(PortType type, string? from = null)
    {
        // What follows a kind is about the picture it makes: a layer's width or colour is a value like any other.
        string[] own = from is not null && type is PortType.Picture or PortType.Shape or PortType.Points && NodeCatalogue.Find(from) is { Outputs: [var main, ..] } && main.Type == type
            ? AfterKind.GetValueOrDefault(from, [])
            : [];
        return Ranked(own.Length > 0 ? own : After[type], type, k => k.Inputs);
    }

    /// <summary>The nodes that can give an input of <paramref name="type"/>, best first.</summary>
    public static IReadOnlyList<NodeSuggestion> Giving(PortType type) => Ranked(Before[type], type, k => k.Outputs);

    /// <summary>
    /// The port of <paramref name="recipe"/>, added as a group, that takes a wire of <paramref name="type"/>: its first
    /// input of the type, or its first output when <paramref name="giving"/>. Null when none fits.
    /// </summary>
    public static string? PortOf(LookRecipe recipe, PortType type, bool giving)
    {
        ArgumentNullException.ThrowIfNull(recipe);
        var direction = giving ? PortDirection.Output : PortDirection.Input;
        return recipe.Graph.Ports.FirstOrDefault(p => p.Direction == direction && p.Type == type)?.Name;
    }

    private static List<NodeSuggestion> Ranked(string[] likely, PortType type, Func<NodeKind, IEnumerable<PortInfo>> ports)
    {
        var suggestions = new List<NodeSuggestion>();
        foreach (var named in likely)
        {
            var (kind, port) = named.Split(':') is [var k, var p] ? (k, p) : (named, null);
            if (NodeCatalogue.Find(kind) is { } known && ports(known).FirstOrDefault(i => i.Type == type && (port is null || i.Name == port)) is { } fits)
            {
                suggestions.Add(new NodeSuggestion(kind, fits.Name, true));
            }
        }

        // Then everything else that fits. There is one layer and one look, so a second is never offered.
        foreach (var kind in NodeCatalogue.All.Where(k => k.Kind is not (NodeCatalogue.LayerIn or NodeCatalogue.LookOut) && suggestions.All(s => s.Kind != k.Kind)))
        {
            if (ports(kind).FirstOrDefault(p => p.Type == type) is { } fits)
            {
                suggestions.Add(new NodeSuggestion(kind.Kind, fits.Name, false));
            }
        }

        return suggestions;
    }
}
