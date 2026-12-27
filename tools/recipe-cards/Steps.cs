using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.RecipeCards;

/// <summary>Makes looks from ready-made effects, whole or stopped at one of their nodes.</summary>
internal static class Steps
{
    /// <summary>The look with all its effects, one after the other.</summary>
    public static LookGraph Whole(IEnumerable<Effect> effects) => Chain(effects.Select(Group));

    /// <summary>The look up to one node of the effect with this <paramref name="key"/>, with the effects before it whole.</summary>
    public static LookGraph Until(IReadOnlyList<Effect> effects, string key, string step)
    {
        var before = effects.TakeWhile(e => e.Key != key).ToList();
        return Chain([.. before.Select(Group), Stopped(Group(effects[before.Count]), step)]);
    }

    private static LookNode Group(Effect effect)
    {
        var recipe = BuiltInRecipes.All.Single(r => r.Key == effect.Key).Recipe;
        var group = (recipe with { Name = App.ViewModels.NodeText.Recipe(effect.Key) }).AsGroup(new PanelPoint(0, 0));
        foreach (var (port, value) in effect.Settings)
        {
            var at = group.Settings.FindIndex(s => s.Name == port);
            if (at < 0 || group.Settings[at].Value.GetType() != value.GetType())
            {
                throw new InvalidOperationException($"{effect.Key} has no {port} that takes a {value.GetType().Name}.");
            }

            group = group with { Settings = group.Settings.SetItem(at, new NodeSetting(port, value)) };
        }

        // Its own identities, so the same effect twice on a card stays two.
        return group with { Inner = Renewed(group.Inner!) };
    }

    private static LookGraph Renewed(LookGraph graph)
    {
        var ids = graph.Nodes.ToDictionary(n => n.Id, _ => NodeId.New());
        return graph with
        {
            Nodes = [.. graph.Nodes.Select(n => n with { Id = ids[n.Id] })],
            Links = [.. graph.Links.Select(l => l with { From = ids[l.From], To = ids[l.To] })],
        };
    }

    // The group with its picture taken from one of the nodes in it, and the nodes that no longer do anything left out.
    private static LookNode Stopped(LookNode group, string step)
    {
        var inner = group.Inner!;
        var parts = step.Split(':');
        var node = inner.Nodes.Where(n => n.Kind == parts[0]).ElementAt(parts.Length > 1 ? int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) - 1 : 0);
        var end = inner.Nodes.Single(n => n.Kind == LookGraph.GroupOutputKind);
        var output = NodeCatalogue.Find(node.Kind)!.Outputs[0].Name;

        // A texture without an edge is shown inside the layer, or it would hide the drawing.
        var start = inner.Nodes.Single(n => n.Kind == LookGraph.GroupInputKind);
        var links = inner.Links.Where(l => l.To != end.Id).ToList();
        if (IsEndless(group with { Inner = inner with { Links = [.. links, new LookLink(node.Id, output, end.Id, "Picture")] } }))
        {
            var inside = new LookNode(NodeId.New(), "picture.mask", end.Position, []);
            inner = inner with { Nodes = inner.Nodes.Add(inside) };
            links.AddRange([new LookLink(node.Id, output, inside.Id, "Picture"), new LookLink(start.Id, "Picture", inside.Id, "Mask"), new LookLink(inside.Id, "Picture", end.Id, "Picture")]);
        }
        else
        {
            links.Add(new LookLink(node.Id, output, end.Id, "Picture"));
        }

        var used = new HashSet<NodeId> { end.Id };
        while (links.Where(l => used.Contains(l.To)).Any(l => used.Add(l.From)))
        {
        }

        return group with
        {
            Inner = inner with
            {
                Nodes = [.. inner.Nodes.Where(n => used.Contains(n.Id) || n.Kind == LookGraph.GroupInputKind)],
                Links = [.. links.Where(l => used.Contains(l.To))],
            },
        };
    }

    private static bool IsEndless(LookNode group) =>
        LookEngine.Evaluate(Chain([group]), new LookContext(Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!)).Effect is { } effect && EffectMeasure.IsEndless(effect);

    private static LookGraph Chain(IEnumerable<LookNode> groups)
    {
        var start = new LookNode(NodeId.New(), NodeCatalogue.LayerIn, new PanelPoint(0, 0), []);
        var nodes = new List<LookNode> { start };
        var links = new List<LookLink>();
        foreach (var group in groups)
        {
            links.Add(new LookLink(nodes[^1].Id, "Picture", group.Id, "Picture"));
            nodes.Add(group with { Position = new PanelPoint(260 * nodes.Count, 0) });
        }

        var end = new LookNode(NodeId.New(), NodeCatalogue.LookOut, new PanelPoint(260 * nodes.Count, 0), []);
        links.Add(new LookLink(nodes[^1].Id, "Picture", end.Id, "Look"));
        return new LookGraph([.. nodes, end], [.. links]);
    }
}
