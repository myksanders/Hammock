using Avalonia;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;

namespace Hammock.App.ViewModels;

/// <summary>What a row of a node shows: an output (port on the right), an input (port on the left), or an option.</summary>
internal enum NodeRowKind
{
    Output,

    Input,

    Option,
}

/// <summary>One row of a drawn node. <see cref="Port"/> is where its wire attaches, in panel units; options have none.</summary>
internal sealed record NodeRow(NodeRowKind Kind, string Name, PortType? Type, Point Port, Rect Bounds);

/// <summary>A node as the panel draws it: its box and rows, in panel units.</summary>
internal sealed record NodeBox(LookNode Node, Rect Bounds, IReadOnlyList<NodeRow> Rows)
{
    public Rect Header => new(Bounds.X, Bounds.Y, Bounds.Width, NodeLayout.HeaderHeight);

    public NodeRow? Output(string name) => Rows.FirstOrDefault(r => r.Kind == NodeRowKind.Output && r.Name == name);

    public NodeRow? Input(string name) => Rows.FirstOrDefault(r => r.Kind == NodeRowKind.Input && r.Name == name);
}

/// <summary>
/// Where each node, row and port of a graph sits on the node panel, in panel units (one unit is one pixel at 100 %
/// zoom). Outputs come first, then inputs, then options, as Blender lays its nodes out. A node's position is its
/// top-left corner.
/// </summary>
internal static class NodeLayout
{
    public const double Width = 180;
    public const double HeaderHeight = 26;
    public const double RowHeight = 22;
    public const double BottomPadding = 8;

    public static IReadOnlyList<NodeBox> Lay(LookGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return [.. graph.Nodes.Select(n => Lay(graph, n))];
    }

    public static NodeBox Lay(LookGraph graph, LookNode node)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(node);
        var (inputs, outputs, options) = Ports(graph, node);
        var x = (double)node.Position.X;
        var y = (double)node.Position.Y;
        var rows = new List<NodeRow>();
        var top = y + HeaderHeight;

        void Add(NodeRowKind kind, string name, PortType? type)
        {
            var bounds = new Rect(x, top, Width, RowHeight);
            var port = kind switch
            {
                NodeRowKind.Output => new Point(x + Width, top + (RowHeight / 2)),
                NodeRowKind.Input => new Point(x, top + (RowHeight / 2)),
                _ => default,
            };
            rows.Add(new NodeRow(kind, name, type, port, bounds));
            top += RowHeight;
        }

        foreach (var (name, type) in outputs)
        {
            Add(NodeRowKind.Output, name, type);
        }

        foreach (var (name, type) in inputs)
        {
            Add(NodeRowKind.Input, name, type);
        }

        foreach (var name in options)
        {
            Add(NodeRowKind.Option, name, null);
        }

        return new NodeBox(node, new Rect(x, y, Width, top - y + BottomPadding), rows);
    }

    /// <summary>
    /// A node's inputs, outputs and options: from the catalogue; for groups and their ends, from the group's ports; for
    /// a kind not known, from the wires it has, so they can still be seen and taken away.
    /// </summary>
    public static (IReadOnlyList<(string Name, PortType? Type)> Inputs, IReadOnlyList<(string Name, PortType? Type)> Outputs, IReadOnlyList<string> Options) Ports(LookGraph graph, LookNode node)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(node);
        static List<(string, PortType?)> Of(IEnumerable<GroupPort> ports, PortDirection direction) =>
            [.. ports.Where(p => p.Direction == direction).Select(p => (p.Name, (PortType?)p.Type))];

        return node.Kind switch
        {
            LookGraph.GroupKind => (Of(node.Inner!.Ports, PortDirection.Input), Of(node.Inner.Ports, PortDirection.Output), []),
            LookGraph.GroupInputKind => ([], Of(graph.Ports, PortDirection.Input), []),
            LookGraph.GroupOutputKind => (Of(graph.Ports, PortDirection.Output), [], []),
            _ when NodeCatalogue.Find(node.Kind) is { } kind => (
                [.. kind.Inputs.Select(p => (p.Name, (PortType?)p.Type))],
                [.. kind.Outputs.Select(p => (p.Name, (PortType?)p.Type))],
                [.. kind.Options.Select(o => o.Name)]),
            _ => (
                [.. graph.Links.Where(l => l.To == node.Id).Select(l => (l.Input, (PortType?)null)).Distinct()],
                [.. graph.Links.Where(l => l.From == node.Id).Select(l => (l.Output, (PortType?)null)).Distinct()],
                []),
        };
    }

    /// <summary>The bounds of all nodes, for Frame All; empty for no nodes.</summary>
    public static Rect Extent(IReadOnlyList<NodeBox> boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        if (boxes.Count == 0)
        {
            return default;
        }

        var extent = boxes[0].Bounds;
        foreach (var box in boxes.Skip(1))
        {
            extent = extent.Union(box.Bounds);
        }

        return extent;
    }
}
