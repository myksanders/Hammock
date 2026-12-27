using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Services.Editing;

namespace Hammock.Services.Design;

/// <summary>
/// Copying nodes of a look and pasting them into it or another of the project's, as pure functions; the caller makes a
/// paste one undoable edit. What is copied is a graph of its own: the nodes and the wires among them.
/// </summary>
public static class NodeClipboard
{
    /// <summary>
    /// The chosen nodes and the wires among them. The ends of a group stay behind: they are the group's own ports. Null
    /// when that leaves nothing.
    /// </summary>
    public static LookGraph? Copy(LookGraph graph, IReadOnlyCollection<NodeId> nodes)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(nodes);
        var chosen = graph.Nodes.Where(n => nodes.Contains(n.Id) && n.Kind is not (LookGraph.GroupInputKind or LookGraph.GroupOutputKind)).ToList();
        var ids = chosen.Select(n => n.Id).ToHashSet();
        return chosen.Count == 0 ? null : new LookGraph([.. chosen], [.. graph.Links.Where(l => ids.Contains(l.From) && ids.Contains(l.To))]);
    }

    /// <summary>
    /// Pastes copies with the leftmost and topmost of them at <paramref name="at"/>, wired among themselves as the originals
    /// were, and returns them. A look has one layer node, so a copied one's wires come from the one there. A copied look
    /// output becomes the look's own only while the look does nothing yet: copying a whole look onto a layer without one
    /// gives it that look.
    /// </summary>
    public static (LookGraph Graph, IReadOnlyList<NodeId> Pasted) Paste(LookGraph graph, LookGraph copied, PanelPoint at)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(copied);
        var input = graph.Nodes.FirstOrDefault(n => n.Kind == NodeCatalogue.LayerIn);
        var output = graph.Nodes.FirstOrDefault(n => n.Kind == NodeCatalogue.LookOut);
        var takesOutput = output is not null && graph.Nodes.All(n => n.Kind is NodeCatalogue.LayerIn or NodeCatalogue.LookOut);
        var ids = new Dictionary<NodeId, NodeId>();
        var added = new List<LookNode>();
        foreach (var node in copied.Nodes)
        {
            if (node.Kind == NodeCatalogue.LayerIn && input is not null)
            {
                ids[node.Id] = input.Id;
            }
            else if (node.Kind == NodeCatalogue.LookOut)
            {
                if (takesOutput)
                {
                    ids[node.Id] = output!.Id;
                }
            }
            else
            {
                ids[node.Id] = NodeId.New();
                added.Add(node);
            }
        }

        var whole = takesOutput && copied.Nodes.Any(n => n.Kind == NodeCatalogue.LookOut);
        var result = graph;
        if (added.Count > 0)
        {
            var offset = whole ? new PanelPoint(0, 0) : Clear(graph, new PanelPoint(at.X - added.Min(n => n.Position.X), at.Y - added.Min(n => n.Position.Y)), added);
            foreach (var node in added)
            {
                result = result.AddNode(node with { Id = ids[node.Id], Position = new PanelPoint(node.Position.X + offset.X, node.Position.Y + offset.Y) });
            }
        }

        if (whole)
        {
            // Laid out as the look it came from, its ends included.
            foreach (var end in copied.Nodes.Where(n => n.Kind is NodeCatalogue.LayerIn or NodeCatalogue.LookOut && ids.ContainsKey(n.Id)))
            {
                result = result.UpdateNode(ids[end.Id], n => n with { Position = end.Position });
            }
        }

        foreach (var link in copied.Links.Where(l => ids.ContainsKey(l.From) && ids.ContainsKey(l.To)))
        {
            result = result.Connect(link with { From = ids[link.From], To = ids[link.To] });
        }

        return (result, [.. added.Select(n => ids[n.Id])]);
    }

    /// <summary>The copied nodes without what the project no longer has: a field's setting is cleared, a swatch's colour is black.</summary>
    public static LookGraph Fit(Project project, LookGraph copied)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(copied);
        return copied
            .KeepSettings(s => s.Value is not FieldSetting f || project.Schema.Find(f.Field) is not null)
            .MapSettings(v => v.MapColours(c => c is SwatchColour s && project.FindSwatch(s.Swatch) is null ? RgbColour.Black : c));
    }

    // Pasting twice in one place doesn't hide the first behind the second.
    private static PanelPoint Clear(LookGraph graph, PanelPoint offset, List<LookNode> added)
    {
        while (graph.Nodes.Any(n => added.Any(a => a.Position.X + offset.X == n.Position.X && a.Position.Y + offset.Y == n.Position.Y)))
        {
            offset = new PanelPoint(offset.X + LookCommands.DuplicateOffset, offset.Y + LookCommands.DuplicateOffset);
        }

        return offset;
    }
}
