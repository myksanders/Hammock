using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;

namespace Hammock.Services.Editing;

/// <summary>
/// What the node panel does to a layer's look (Phase 5, ADR 0044), each as one undoable edit. <c>path</c> leads through
/// groups to the graph being changed: empty for the layer's own graph. Drags (moving nodes, sliding a value) are
/// gestures: pass <see cref="InGraph"/> to <see cref="TemplateChange.Show"/> while dragging.
/// </summary>
public sealed class LookCommands(TemplateCommands templates)
{
    private readonly TemplateCommands _templates = templates ?? throw new ArgumentNullException(nameof(templates));

    /// <summary>Where a new look's nodes sit: the layer coming in on the left, the look going out on the right.</summary>
    public static PanelPoint StartIn { get; } = new(0, 0);

    public static PanelPoint StartOut { get; } = new(400, 0);

    /// <summary>Moves the project's light (angle round, altitude above): every light node using it follows.</summary>
    public void SetLight(GlobalLight light)
    {
        ArgumentNullException.ThrowIfNull(light);
        var fixedLight = new GlobalLight(Math.Clamp(light.Angle, -360, 360), Math.Clamp(light.Altitude, 0, 90));
        if (fixedLight != _templates.Document.Current.Light)
        {
            _templates.Document.Edit(EditLabels.ProjectLight, t => t.SetLight(fixedLight));
        }
    }

    /// <summary>A new look: the layer wired straight to the look's output, so the layer draws as it did.</summary>
    public static LookGraph Starting()
    {
        var input = new LookNode(NodeId.New(), NodeCatalogue.LayerIn, StartIn);
        var output = new LookNode(NodeId.New(), NodeCatalogue.LookOut, StartOut);
        return new LookGraph([input, output], [new LookLink(input.Id, "Picture", output.Id, "Look")]);
    }

    /// <summary>The template with the graph at <paramref name="path"/> in <paramref name="layer"/>'s look changed.</summary>
    public static Template InGraph(Template template, LayerId layer, IReadOnlyList<NodeId> path, Func<LookGraph, LookGraph> change)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(change);
        var look = template.LookOf(layer) ?? throw new InvalidOperationException($"Layer {layer} has no look.");
        return template.SetLook(layer, look.Within(path, change));
    }

    /// <summary>Moves nodes on the panel by (<paramref name="dx"/>, <paramref name="dy"/>) panel units.</summary>
    public static LookGraph Moved(LookGraph graph, IReadOnlyCollection<NodeId> nodes, decimal dx, decimal dy)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(nodes);
        return graph with
        {
            Nodes = [.. graph.Nodes.Select(n => nodes.Contains(n.Id) ? n with { Position = new PanelPoint(n.Position.X + dx, n.Position.Y + dy) } : n)],
        };
    }

    public void AddLook(TemplateId template, LayerId layer)
    {
        if (_templates.Get(template).LookOf(layer) is not null)
        {
            throw new InvalidOperationException($"Layer {layer} already has a look.");
        }

        _templates.Apply(EditLabels.AddLook, template, t => t.SetLook(layer, Starting()));
    }

    public void RemoveLook(TemplateId template, LayerId layer) =>
        _templates.Apply(EditLabels.RemoveLook, template, t => t.SetLook(layer, null));

    /// <summary>
    /// Adds a node of a kind from the catalogue at <paramref name="at"/>, wired up by <paramref name="wire"/> if there is
    /// one, in one undoable step, and returns its ID.
    /// </summary>
    public NodeId AddNode(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, string kind, PanelPoint at, NewNodeWire? wire = null)
    {
        if (NodeCatalogue.Find(kind) is null)
        {
            throw new ArgumentException($"\"{kind}\" isn't a kind of node.", nameof(kind));
        }

        var node = new LookNode(NodeId.New(), kind, at);
        Change(EditLabels.AddNode, template, layer, path, g => Wired(g.AddNode(node), node.Id, wire));
        return node.Id;
    }

    /// <summary>
    /// Adds <paramref name="recipe"/> as a group at <paramref name="at"/>, fitted to this project (ADR 0045) and wired up by
    /// <paramref name="wire"/> if there is one, and returns its ID.
    /// </summary>
    public NodeId AddRecipe(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, LookRecipe recipe, PanelPoint at, NewNodeWire? wire = null)
    {
        var node = Looks.LookRecipes.Fit(_templates.Document.Current, recipe, at);
        Change(EditLabels.AddRecipe, template, layer, path, g => Wired(g.AddNode(node), node.Id, wire));
        return node.Id;
    }

    // A wire that doesn't fit is left out: the node is still added.
    private static LookGraph Wired(LookGraph graph, NodeId added, NewNodeWire? wire)
    {
        if (wire is null)
        {
            return graph;
        }

        graph = wire.FromOther ? WithShape(graph, added, wire.Other) : graph;
        var link = wire.FromOther ? new LookLink(wire.Other, wire.OtherPort, added, wire.Port) : new LookLink(added, wire.Port, wire.Other, wire.OtherPort);
        if (!NodeCatalogue.CanConnect(graph, link))
        {
            return graph;
        }

        // Put into the one wire the other node's output had: what it fed is now fed by the new node.
        if (wire is { Inserts: true, FromOther: true } && graph.Links.Where(l => l.From == wire.Other && l.Output == wire.OtherPort).ToList() is [var before]
            && NodeCatalogue.OutputType(graph, before.From, before.Output) is { } type && OutputOf(graph, added, type) is { } output)
        {
            graph = WithFinishes(MakeRoom(graph.Connect(before with { From = added, Output = output }), added, wire.Room), added);
        }

        return graph.Connect(link);
    }

    // An effect that also gives foil, gloss or height (ADR 0062) has it wired to the look, once its picture goes there. What an effect before it gives of the
    // same goes through it; if the one that gives it comes after, the new one's goes through that.
    private static LookGraph WithFinishes(LookGraph graph, NodeId added)
    {
        if (graph.Nodes.FirstOrDefault(n => n.Kind == NodeCatalogue.LookOut) is not { } look || !graph.Feeds(added, look.Id))
        {
            return graph;
        }

        foreach (var finish in Enum.GetNames<Finish>().Where(f => NodeCatalogue.OutputType(graph, added, f) == PortType.Picture))
        {
            var into = look.Id;
            while (graph.LinkInto(into, finish) is { } before)
            {
                if (graph.Feeds(added, before.From))
                {
                    into = before.From;
                    continue;
                }

                graph = Joined(graph, before with { To = added });
                break;
            }

            graph = Joined(graph, new LookLink(added, finish, into, finish));
        }

        return graph;
    }

    private static LookGraph Joined(LookGraph graph, LookLink link) => NodeCatalogue.CanConnect(graph, link) ? graph.Connect(link) : graph;

    // An effect that follows its layer's outline takes that beside the picture (ADR 0061): from what it is put after, or the nearest before that which has one,
    // so that studs follow an edge torn before them.
    private static LookGraph WithShape(LookGraph graph, NodeId added, NodeId after)
    {
        if (graph.Find(added) is not { Kind: LookGraph.GroupKind, Inner: { } inner }
            || inner.Ports.FirstOrDefault(p => p is { Direction: PortDirection.Input, Type: PortType.Shape }) is not { } port)
        {
            return graph;
        }

        var (seen, next) = (new HashSet<NodeId> { after }, new Queue<NodeId>([after]));
        while (next.TryDequeue(out var id))
        {
            if (OutputOf(graph, id, PortType.Shape) is { } shape && new LookLink(id, shape, added, port.Name) is var link && NodeCatalogue.CanConnect(graph, link))
            {
                return graph.Connect(link);
            }

            foreach (var before in graph.Links.Where(l => l.To == id).Select(l => l.From).Where(seen.Add))
            {
                next.Enqueue(before);
            }
        }

        return graph;
    }

    // Moves everything after a node right, together, until its nearest is clear of it.
    private static LookGraph MakeRoom(LookGraph graph, NodeId added, decimal room)
    {
        var after = new HashSet<NodeId>();
        var next = new Queue<NodeId>([added]);
        while (next.TryDequeue(out var id))
        {
            foreach (var to in graph.Links.Where(l => l.From == id).Select(l => l.To).Where(after.Add))
            {
                next.Enqueue(to);
            }
        }

        var missing = graph.Find(added)!.Position.X + room - graph.Nodes.Where(n => after.Contains(n.Id)).Min(n => n.Position.X);
        return missing <= 0 || room <= 0
            ? graph
            : graph with { Nodes = [.. graph.Nodes.Select(n => after.Contains(n.Id) ? n with { Position = new PanelPoint(n.Position.X + missing, n.Position.Y) } : n)] };
    }

    private static string? OutputOf(LookGraph graph, NodeId node, PortType type) => graph.Find(node) switch
    {
        { Inner: { } inner } => inner.Ports.FirstOrDefault(p => p.Direction == PortDirection.Output && p.Type == type)?.Name,
        { } n => NodeCatalogue.Find(n.Kind)?.Outputs.FirstOrDefault(p => p.Type == type)?.Name,
        null => null,
    };

    /// <summary>
    /// Copies nodes a little below and to the right, with the wires between them (not those from outside, as Blender's
    /// Shift+D), and returns the copies' IDs in the same order.
    /// </summary>
    public IReadOnlyList<NodeId> Duplicate(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, IReadOnlyCollection<NodeId> nodes)
    {
        var graph = Graph(template, layer, path);
        var copies = graph.Nodes.Where(n => nodes.Contains(n.Id)).ToDictionary(n => n.Id, _ => NodeId.New());
        if (copies.Count == 0)
        {
            return [];
        }

        Change(EditLabels.DuplicateNodes, template, layer, path, g =>
        {
            foreach (var node in g.Nodes.Where(n => copies.ContainsKey(n.Id)).ToList())
            {
                g = g.AddNode(node with { Id = copies[node.Id], Position = new PanelPoint(node.Position.X + DuplicateOffset, node.Position.Y + DuplicateOffset) });
            }

            return g with
            {
                Links = [.. g.Links, .. g.Links.Where(l => copies.ContainsKey(l.From) && copies.ContainsKey(l.To)).Select(l => l with { From = copies[l.From], To = copies[l.To] })],
            };
        });
        return [.. copies.Values];
    }

    /// <summary>
    /// Pastes nodes copied with <see cref="Design.NodeClipboard"/> with their top left at <paramref name="at"/> and returns the
    /// pasted ones' IDs. A layer without a look gets one, in the same undoable step.
    /// </summary>
    public IReadOnlyList<NodeId> Paste(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, LookGraph copied, PanelPoint at)
    {
        var fitted = Design.NodeClipboard.Fit(_templates.Document.Current, copied);
        IReadOnlyList<NodeId> pasted = [];
        _templates.Apply(EditLabels.PasteNodes, template, t => InGraph(t.LookOf(layer) is null ? t.SetLook(layer, Starting()) : t, layer, path, g =>
        {
            (var graph, pasted) = Design.NodeClipboard.Paste(g, fitted, at);
            return graph;
        }));
        return pasted;
    }

    /// <summary>Removes nodes that were copied to be pasted elsewhere.</summary>
    public void CutNodes(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, IReadOnlyCollection<NodeId> nodes) =>
        Change(EditLabels.CutNodes, template, layer, path, g => g.RemoveNodes(nodes));

    /// <summary>How far a copy sits from its original, right and down, in panel units.</summary>
    public const decimal DuplicateOffset = 40;

    public void RemoveNodes(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, IReadOnlyCollection<NodeId> nodes) =>
        Change(EditLabels.DeleteNodes, template, layer, path, g => g.RemoveNodes(nodes));

    public void MoveNodes(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, IReadOnlyCollection<NodeId> nodes, decimal dx, decimal dy) =>
        Change(EditLabels.MoveNodes, template, layer, path, g => Moved(g, nodes, dx, dy));

    /// <summary>Sets one of a node's settings, or puts it back to its default when <paramref name="value"/> is null.</summary>
    public void SetSetting(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, NodeId node, string name, LookValue? value) =>
        Change(EditLabels.ChangeNodeSetting, template, layer, path, g => g.UpdateNode(node, n => n.Set(name, value)));

    /// <summary>
    /// Stops a node following the shared light. It starts from where that light is, so nothing moves until its own angle
    /// or altitude is changed.
    /// </summary>
    public void GiveOwnLight(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, NodeId node)
    {
        var light = _templates.Document.Current.Light;
        Change(EditLabels.ChangeNodeSetting, template, layer, path, g => g.UpdateNode(node, n =>
        {
            var own = n.Set(SharedLight.Port, new YesNoSetting(false));
            foreach (var input in (string[])[SharedLight.Angle, SharedLight.Altitude])
            {
                if (SharedLight.ValueOf(light, g, n, input) is { } value)
                {
                    own = own.Set(input, new NumberSetting(value));
                }
            }

            return own;
        }));
    }

    /// <summary>Wires an output to an input, in place of any wire already into it; false, changing nothing, when the two don't fit.</summary>
    public bool Connect(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, LookLink link)
    {
        ArgumentNullException.ThrowIfNull(link);
        var graph = Graph(template, layer, path);
        if (!NodeCatalogue.CanConnect(graph, link))
        {
            return false;
        }

        if (graph.Links.Contains(link))
        {
            return true;
        }

        Change(EditLabels.ConnectNodes, template, layer, path, g => g.Connect(link));
        return true;
    }

    public void Disconnect(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, NodeId node, string input) =>
        Change(EditLabels.DisconnectNodes, template, layer, path, g => g.Disconnect(node, input));

    /// <summary>Moves nodes into a new group called <paramref name="name"/>, wired as before; returns the group's ID.</summary>
    public NodeId Group(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, IReadOnlyCollection<NodeId> nodes, string name)
    {
        var graph = Graph(template, layer, path);
        var (grouped, group) = graph.Group(nodes, name, l => NodeCatalogue.OutputType(graph, l.From, l.Output)
            ?? NodeCatalogue.InputType(graph, l.To, l.Input)
            ?? throw new InvalidEditException(["Nodes of a kind Hammock doesn't know can't be grouped with what they're wired to."]));
        Change(EditLabels.GroupNodes, template, layer, path, _ => grouped);
        return group;
    }

    public void Ungroup(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, NodeId group) =>
        Change(EditLabels.UngroupNodes, template, layer, path, g => g.Ungroup(group));

    /// <summary>Names a node (a recipe's name), or gives it back its kind's name when <paramref name="label"/> is empty.</summary>
    public void Rename(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, NodeId node, string? label) =>
        Change(EditLabels.RenameNode, template, layer, path, g => g.UpdateNode(node, n => n with { Label = string.IsNullOrWhiteSpace(label) ? null : label.Trim() }));

    public void Mute(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, IReadOnlyCollection<NodeId> nodes, bool muted) =>
        Change(muted ? EditLabels.MuteNodes : EditLabels.UnmuteNodes, template, layer, path, g => g with
        {
            Nodes = [.. g.Nodes.Select(n => nodes.Contains(n.Id) ? n with { Muted = muted } : n)],
        });

    private LookGraph Graph(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path) =>
        (_templates.Get(template).LookOf(layer) ?? throw new InvalidOperationException($"Layer {layer} has no look.")).At(path);

    private void Change(string label, TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, Func<LookGraph, LookGraph> change) =>
        _templates.Apply(label, template, t => InGraph(t, layer, path, change));
}

/// <summary>
/// The wire a node is added on: from <paramref name="OtherPort"/> of a node already there into <paramref name="Port"/> of
/// the new one, or, when not <paramref name="FromOther"/>, from the new one's output into the other's input.
/// </summary>
public sealed record NewNodeWire(NodeId Other, string OtherPort, bool FromOther, string Port)
{
    /// <summary>
    /// Whether the new node goes into the wire already there: when the other's output feeds one input, the new node's
    /// output takes its place.
    /// </summary>
    public bool Inserts { get; init; }

    /// <summary>
    /// How far right of the new node what follows it starts, at least, when it goes into a wire: nodes nearer than that
    /// move over. 0 leaves everything where it is.
    /// </summary>
    public decimal Room { get; init; }
}
