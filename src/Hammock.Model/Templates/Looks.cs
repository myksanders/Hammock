using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>
/// What flows along a link of a look graph (ADR 0044). Pictures and shapes are kept apart: a picture is pixels at the
/// output's resolution, a shape stays a vector outline.
/// </summary>
public enum PortType
{
    Picture,

    Shape,

    Number,

    Length,

    Colour,

    YesNo,

    Text,

    /// <summary>Where copies go: places in order, each with a turn and a size (ADR 0061).</summary>
    Points,

    /// <summary>A row of colours, each at its place (ADR 0061).</summary>
    Colours,
}

/// <summary>Which side of a group a port is on: an input brings a value in, an output takes one out.</summary>
public enum PortDirection
{
    Input,

    Output,
}

/// <summary>
/// A node's own value for one of its inputs (used while nothing is linked to it) or for one of its options. Sizes are
/// lengths, never pixels.
/// </summary>
public abstract record LookValue
{
    /// <summary>Every colour the value holds, for whoever looks for swatches.</summary>
    public virtual IEnumerable<Colour> Colours() => [];

    /// <summary>The value with each of its colours replaced by <paramref name="map"/>'s answer; the same object when none changed.</summary>
    public virtual LookValue MapColours(Func<Colour, Colour> map) => this;
}

public sealed record NumberSetting(decimal Number) : LookValue;

public sealed record LengthSetting(Length Length) : LookValue;

public sealed record ColourSetting(Colour Colour) : LookValue
{
    public override IEnumerable<Colour> Colours() => [Colour];

    public override LookValue MapColours(Func<Colour, Colour> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        return map(Colour) is var to && ReferenceEquals(to, Colour) ? this : new ColourSetting(to);
    }
}

public sealed record YesNoSetting(bool Value) : LookValue;

public sealed record TextSetting(string Text) : LookValue;

/// <summary>A card field, for a node that reads card data.</summary>
public sealed record FieldSetting(FieldId Field) : LookValue;

/// <summary>One of a node's named options, such as a blend mode.</summary>
public sealed record ChoiceSetting(string Choice) : LookValue;

/// <summary>A colour at a place along a row of colours: <see cref="Place"/> from 0 (the start) to 1 (the end).</summary>
public sealed record PlacedColour(double Place, Colour Colour);

/// <summary>
/// A row of colours in order of their places (format 19, ADR 0059): the ones between a gradient's two ends, or those that copies take. Empty for none.
/// </summary>
public sealed record ColoursSetting(ValueList<PlacedColour> Row) : LookValue
{
    public override IEnumerable<Colour> Colours() => Row.Select(c => c.Colour);

    public override LookValue MapColours(Func<Colour, Colour> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var mapped = Row.Select(c => map(c.Colour) is var to && ReferenceEquals(to, c.Colour) ? c : c with { Colour = to }).ToList();
        return mapped.SequenceEqual(Row, ReferenceEqualityComparer.Instance) ? this : new ColoursSetting([.. mapped]);
    }
}

/// <summary>One of the project's own pictures, by the name layers give it: its path in the assets folder (format 19, ADR 0059).</summary>
public sealed record AssetSetting(string Asset) : LookValue;

/// <summary>A node's setting by its input's or option's name.</summary>
public sealed record NodeSetting(string Name, LookValue Value);

/// <summary>A node's place on the node panel, in panel units (independent of zoom): where the lead left it.</summary>
public readonly record struct PanelPoint(decimal X, decimal Y);

/// <summary>A wire: <see cref="Output"/> of node <see cref="From"/> feeds <see cref="Input"/> of node <see cref="To"/>.</summary>
public sealed record LookLink(NodeId From, string Output, NodeId To, string Input);

/// <summary>One of a group's ports, which its inner graph's group input and group output nodes show.</summary>
public sealed record GroupPort(string Name, PortType Type, PortDirection Direction);

/// <summary>
/// A node of a look graph: its kind (from the node catalogue, ADR 0044), its settings, and where it sits on the panel.
/// A group holds a graph of its own: a recipe such as a drop shadow is a group that can be opened and changed.
/// </summary>
public sealed record LookNode(NodeId Id, string Kind, PanelPoint Position, ValueList<NodeSetting> Settings = default)
{
    /// <summary>The lead's name for the node, shown in place of its kind's name; a recipe's name.</summary>
    public string? Label { get; init; }

    /// <summary>Muted: the node passes its input through unchanged, to compare with and without it.</summary>
    public bool Muted { get; init; }

    /// <summary>A group's own graph; null for every other kind.</summary>
    public LookGraph? Inner { get; init; }

    public LookValue? SettingOf(string name) => Settings.FirstOrDefault(s => s.Name == name)?.Value;

    /// <summary>The node with <paramref name="name"/> set to <paramref name="value"/>, or back to its default when null.</summary>
    public LookNode Set(string name, LookValue? value)
    {
        ArgumentNullException.ThrowIfNull(name);
        var index = Settings.FindIndex(s => s.Name == name);
        return (index, value) switch
        {
            (< 0, null) => this,
            (< 0, { } v) => this with { Settings = Settings.Add(new NodeSetting(name, v)) },
            (_, null) => this with { Settings = Settings.RemoveAt(index) },
            (_, { } v) => this with { Settings = Settings.SetItem(index, new NodeSetting(name, v)) },
        };
    }
}

/// <summary>
/// A graph of nodes and wires that works out a layer's look for each card (Phase 5, ADR 0044). The graph is data:
/// what each kind of node does lives in the node catalogue, so a graph saved by a newer Hammock with kinds this one
/// doesn't know still opens, and those nodes pass their input through.
/// </summary>
public sealed record LookGraph(ValueList<LookNode> Nodes, ValueList<LookLink> Links)
{
    /// <summary>The kind of a node that holds a graph of its own.</summary>
    public const string GroupKind = "group";

    /// <summary>Inside a group: the node whose outputs are the group's inputs.</summary>
    public const string GroupInputKind = "group.input";

    /// <summary>Inside a group: the node whose inputs are the group's outputs.</summary>
    public const string GroupOutputKind = "group.output";

    public static LookGraph Empty { get; } = new([], []);

    /// <summary>A group's ports, for a group's inner graph; empty for a layer's graph.</summary>
    public ValueList<GroupPort> Ports { get; init; }

    public LookNode? Find(NodeId id) => Nodes.FirstOrDefault(n => n.Id == id);

    /// <summary>The link into an input, if any: an input takes at most one.</summary>
    public LookLink? LinkInto(NodeId node, string input) => Links.FirstOrDefault(l => l.To == node && l.Input == input);

    /// <summary>The graph a path of group nodes leads to, from this one; this graph for an empty path.</summary>
    public LookGraph At(IEnumerable<NodeId> path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var graph = this;
        foreach (var id in path)
        {
            graph = graph.Find(id)?.Inner ?? throw new KeyNotFoundException($"Node {id} isn't a group in this graph.");
        }

        return graph;
    }

    /// <summary>This graph with the graph at <paramref name="path"/> changed.</summary>
    public LookGraph Within(IReadOnlyList<NodeId> path, Func<LookGraph, LookGraph> change)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(change);
        if (path.Count == 0)
        {
            return change(this);
        }

        var group = Find(path[0])?.Inner is not null ? path[0] : throw new KeyNotFoundException($"Node {path[0]} isn't a group in this graph.");
        return UpdateNode(group, n => n with { Inner = n.Inner!.Within([.. path.Skip(1)], change) });
    }

    public LookGraph AddNode(LookNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return Find(node.Id) is null
            ? this with { Nodes = Nodes.Add(node) }
            : throw new ArgumentException($"Node {node.Id} already exists.", nameof(node));
    }

    public LookGraph UpdateNode(NodeId id, Func<LookNode, LookNode> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        var index = Nodes.FindIndex(n => n.Id == id);
        if (index < 0)
        {
            throw new KeyNotFoundException($"Node {id} doesn't exist.");
        }

        var changed = change(Nodes[index]);
        return changed.Id == id ? this with { Nodes = Nodes.SetItem(index, changed) } : throw new InvalidOperationException("A node's ID can't change.");
    }

    /// <summary>The graph without these nodes and every wire to or from them.</summary>
    public LookGraph RemoveNodes(IReadOnlyCollection<NodeId> ids)
    {
        ArgumentNullException.ThrowIfNull(ids);
        return this with
        {
            Nodes = [.. Nodes.Where(n => !ids.Contains(n.Id))],
            Links = [.. Links.Where(l => !ids.Contains(l.From) && !ids.Contains(l.To))],
        };
    }

    /// <summary>
    /// The graph with <paramref name="link"/> added, in place of any wire already into its input. Whether the two ports'
    /// types match is the node catalogue's question; a wire that would make a loop is refused here.
    /// </summary>
    public LookGraph Connect(LookLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        if (Find(link.From) is null || Find(link.To) is null)
        {
            throw new KeyNotFoundException("A wire must join two nodes of the graph.");
        }

        if (MakesLoop(link))
        {
            throw new InvalidOperationException("A wire can't make a loop.");
        }

        return this with { Links = [.. Links.Where(l => !(l.To == link.To && l.Input == link.Input)), link] };
    }

    public LookGraph Disconnect(NodeId node, string input) =>
        this with { Links = [.. Links.Where(l => !(l.To == node && l.Input == input))] };

    /// <summary>Whether adding <paramref name="link"/> would let a node feed itself, through any path.</summary>
    public bool MakesLoop(LookLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        return link.From == link.To || Feeds(link.To, link.From);
    }

    /// <summary>Whether <paramref name="from"/>'s outputs reach <paramref name="to"/>, through any wires.</summary>
    public bool Feeds(NodeId from, NodeId to)
    {
        var seen = new HashSet<NodeId>();
        var waiting = new Stack<NodeId>([from]);
        while (waiting.TryPop(out var id))
        {
            foreach (var next in Links.Where(l => l.From == id).Select(l => l.To))
            {
                if (next == to)
                {
                    return true;
                }

                if (seen.Add(next))
                {
                    waiting.Push(next);
                }
            }
        }

        return false;
    }

    /// <summary>
    /// The graph with <paramref name="ids"/> moved into a new group, wired as before through the group's ports: one input
    /// for each outside output that fed them, one output for each of their outputs used outside. The types of the
    /// ports come from <paramref name="typeOf"/>, which knows the node catalogue.
    /// </summary>
    public (LookGraph Graph, NodeId Group) Group(IReadOnlyCollection<NodeId> ids, string label, Func<LookLink, PortType> typeOf)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(typeOf);
        var chosen = Nodes.Where(n => ids.Contains(n.Id)).ToList();
        if (chosen.Count == 0 || chosen.Count != ids.Count)
        {
            throw new ArgumentException("Every node to group must be in the graph.", nameof(ids));
        }

        var inside = chosen.Select(n => n.Id).ToHashSet();
        var input = new LookNode(NodeId.New(), GroupInputKind, new PanelPoint(chosen.Min(n => n.Position.X) - 200, Middle(chosen)));
        var output = new LookNode(NodeId.New(), GroupOutputKind, new PanelPoint(chosen.Max(n => n.Position.X) + 200, Middle(chosen)));
        var group = NodeId.New();
        var ports = new List<GroupPort>();
        var innerLinks = Links.Where(l => inside.Contains(l.From) && inside.Contains(l.To)).ToList();
        var outerLinks = Links.Where(l => !inside.Contains(l.From) && !inside.Contains(l.To)).ToList();

        string Port(string name, PortType type, PortDirection direction)
        {
            var unique = name;
            for (var n = 2; ports.Any(p => p.Name == unique && p.Direction == direction); n++)
            {
                unique = $"{name} {n}";
            }

            ports.Add(new GroupPort(unique, type, direction));
            return unique;
        }

        // Each outside output that feeds the group becomes one input, however many nodes inside it feeds.
        foreach (var source in Links.Where(l => !inside.Contains(l.From) && inside.Contains(l.To)).GroupBy(l => (l.From, l.Output)))
        {
            var port = Port(source.First().Output, typeOf(source.First()), PortDirection.Input);
            outerLinks.Add(new LookLink(source.Key.From, source.Key.Output, group, port));
            innerLinks.AddRange(source.Select(l => new LookLink(input.Id, port, l.To, l.Input)));
        }

        // Each output used outside becomes one output of the group.
        foreach (var source in Links.Where(l => inside.Contains(l.From) && !inside.Contains(l.To)).GroupBy(l => (l.From, l.Output)))
        {
            var port = Port(source.First().Output, typeOf(source.First()), PortDirection.Output);
            innerLinks.Add(new LookLink(source.Key.From, source.Key.Output, output.Id, port));
            outerLinks.AddRange(source.Select(l => new LookLink(group, port, l.To, l.Input)));
        }

        var inner = new LookGraph([input, .. chosen, output], [.. innerLinks]) { Ports = [.. ports] };
        var node = new LookNode(group, GroupKind, new PanelPoint(Centre(chosen, n => n.Position.X), Middle(chosen))) { Label = label, Inner = inner };
        var at = Nodes.FindIndex(n => inside.Contains(n.Id));
        var nodes = Nodes.Where(n => !inside.Contains(n.Id)).ToList();
        nodes.Insert(Math.Min(at, nodes.Count), node);
        return (this with { Nodes = [.. nodes], Links = [.. outerLinks] }, group);
    }

    /// <summary>
    /// The graph with group <paramref name="id"/> replaced by the nodes inside it, wired as they were through its ports.
    /// Inner nodes whose IDs are already used outside get new ones.
    /// </summary>
    public LookGraph Ungroup(NodeId id)
    {
        var group = Find(id);
        if (group?.Inner is not { } inner)
        {
            throw new InvalidOperationException($"Node {id} isn't a group.");
        }

        var ends = inner.Nodes.Where(n => n.Kind is GroupInputKind or GroupOutputKind).Select(n => n.Id).ToHashSet();
        var renamed = new Dictionary<NodeId, NodeId>();
        foreach (var node in inner.Nodes.Where(n => !ends.Contains(n.Id)))
        {
            renamed[node.Id] = Find(node.Id) is null ? node.Id : NodeId.New();
        }

        var offset = new PanelPoint(group.Position.X - Centre(inner.Nodes, n => n.Position.X), group.Position.Y - Middle(inner.Nodes));
        var nodes = inner.Nodes.Where(n => !ends.Contains(n.Id))
            .Select(n => n with { Id = renamed[n.Id], Position = new PanelPoint(n.Position.X + offset.X, n.Position.Y + offset.Y) })
            .ToList();
        var links = Links.Where(l => l.From != id && l.To != id).ToList();
        links.AddRange(inner.Links.Where(l => !ends.Contains(l.From) && !ends.Contains(l.To))
            .Select(l => l with { From = renamed[l.From], To = renamed[l.To] }));

        // Through an input: whatever fed the group's port now feeds each inner node the port fed.
        foreach (var l in inner.Links.Where(l => ends.Contains(l.From) && !ends.Contains(l.To)))
        {
            if (LinkInto(id, l.Output) is { } outside)
            {
                links.Add(new LookLink(outside.From, outside.Output, renamed[l.To], l.Input));
            }
        }

        // Through an output: each node the group's port fed is now fed by the inner node behind the port.
        foreach (var l in inner.Links.Where(l => !ends.Contains(l.From) && ends.Contains(l.To)))
        {
            links.AddRange(Links.Where(o => o.From == id && o.Output == l.Input).Select(o => o with { From = renamed[l.From], Output = l.Output }));
        }

        var at = Nodes.FindIndex(n => n.Id == id);
        var all = Nodes.Where(n => n.Id != id).ToList();
        all.InsertRange(at, nodes);
        return this with { Nodes = [.. all], Links = [.. links] };
    }

    /// <summary>Every node of this graph and of the groups inside it.</summary>
    public IEnumerable<LookNode> AllNodes()
    {
        foreach (var node in Nodes)
        {
            yield return node;
            if (node.Inner is { } inner)
            {
                foreach (var innerNode in inner.AllNodes())
                {
                    yield return innerNode;
                }
            }
        }
    }

    /// <summary>The graph with every setting changed by <paramref name="map"/>, inside groups too. Unchanged parts stay the same objects.</summary>
    public LookGraph MapSettings(Func<LookValue, LookValue> map)
    {
        ArgumentNullException.ThrowIfNull(map);
        var changed = false;
        var nodes = Nodes.Select(n =>
        {
            var settings = n.Settings.Select(s => map(s.Value) is var v && !ReferenceEquals(v, s.Value) ? s with { Value = v } : s).ToList();
            var inner = n.Inner?.MapSettings(map);
            if (settings.SequenceEqual(n.Settings, ReferenceEqualityComparer.Instance) && ReferenceEquals(inner, n.Inner))
            {
                return n;
            }

            changed = true;
            return n with { Settings = [.. settings], Inner = inner };
        }).ToList();
        return changed ? this with { Nodes = [.. nodes] } : this;
    }

    /// <summary>The graph with only the settings <paramref name="keep"/> accepts, inside groups too; a dropped setting goes back to its default.</summary>
    public LookGraph KeepSettings(Func<NodeSetting, bool> keep)
    {
        ArgumentNullException.ThrowIfNull(keep);
        return this with
        {
            Nodes = [.. Nodes.Select(n => n with { Settings = [.. n.Settings.Where(keep)], Inner = n.Inner?.KeepSettings(keep) })],
        };
    }

    /// <summary>Every value set in this graph and in the groups inside it.</summary>
    public IEnumerable<LookValue> Values() => AllNodes().SelectMany(n => n.Settings).Select(s => s.Value);

    /// <summary>The project's own pictures the graph's nodes use, each once.</summary>
    public IEnumerable<string> Assets() => Values().OfType<AssetSetting>().Select(a => a.Asset).Distinct(StringComparer.Ordinal);

    private static decimal Middle(IReadOnlyCollection<LookNode> nodes) => Centre(nodes, n => n.Position.Y);

    private static decimal Centre(IReadOnlyCollection<LookNode> nodes, Func<LookNode, decimal> along) =>
        nodes.Count == 0 ? 0 : (nodes.Min(along) + nodes.Max(along)) / 2;
}

/// <summary>A layer's look: the graph that works out how the layer is drawn on each card.</summary>
public sealed record LayerLook(LayerId Layer, LookGraph Graph);

/// <summary>
/// Where the project's light comes from (Phase 5, step 4), as Photoshop's global light: <see cref="Angle"/> in degrees
/// round from the right, anticlockwise (120 is up and to the left), and <see cref="Altitude"/> in degrees above the
/// card (0 grazing, 90 straight down). Light nodes use it unless told otherwise, so every bevel and shadow on every
/// card agrees, and changing it changes them all.
/// </summary>
public sealed record GlobalLight(decimal Angle, decimal Altitude)
{
    public static GlobalLight Default { get; } = new(120, 30);
}
