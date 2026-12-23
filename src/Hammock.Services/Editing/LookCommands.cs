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

    /// <summary>Adds a node of a kind from the catalogue at <paramref name="at"/>, and returns its ID.</summary>
    public NodeId AddNode(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, string kind, PanelPoint at)
    {
        if (NodeCatalogue.Find(kind) is null)
        {
            throw new ArgumentException($"\"{kind}\" isn't a kind of node.", nameof(kind));
        }

        var node = new LookNode(NodeId.New(), kind, at);
        Change(EditLabels.AddNode, template, layer, path, g => g.AddNode(node));
        return node.Id;
    }

    /// <summary>Adds <paramref name="recipe"/> as a group at <paramref name="at"/>, fitted to this project (ADR 0045), and returns its ID.</summary>
    public NodeId AddRecipe(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, LookRecipe recipe, PanelPoint at)
    {
        var node = Looks.LookRecipes.Fit(_templates.Document.Current, recipe, at);
        Change(EditLabels.AddRecipe, template, layer, path, g => g.AddNode(node));
        return node.Id;
    }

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

    /// <summary>How far a copy sits from its original, right and down, in panel units.</summary>
    public const decimal DuplicateOffset = 40;

    public void RemoveNodes(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, IReadOnlyCollection<NodeId> nodes) =>
        Change(EditLabels.DeleteNodes, template, layer, path, g => g.RemoveNodes(nodes));

    public void MoveNodes(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, IReadOnlyCollection<NodeId> nodes, decimal dx, decimal dy) =>
        Change(EditLabels.MoveNodes, template, layer, path, g => Moved(g, nodes, dx, dy));

    /// <summary>Sets one of a node's settings, or puts it back to its default when <paramref name="value"/> is null.</summary>
    public void SetSetting(TemplateId template, LayerId layer, IReadOnlyList<NodeId> path, NodeId node, string name, LookValue? value) =>
        Change(EditLabels.ChangeNodeSetting, template, layer, path, g => g.UpdateNode(node, n => n.Set(name, value)));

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
