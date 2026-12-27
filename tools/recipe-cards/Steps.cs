using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.RecipeCards;

/// <summary>Makes looks from ready-made effects, whole or stopped at one of their nodes.</summary>
internal static class Steps
{
    /// <summary>The look with all its effects, one after the other.</summary>
    public static LookGraph Whole(IEnumerable<Effect> effects) => Chain(effects.Select(Made));

    /// <summary>The look up to one node of the effect <paramref name="card"/> is about, with the effects before it whole.</summary>
    public static LookGraph Until(IReadOnlyList<Effect> effects, RecipeCard card, string step)
    {
        var before = effects.TakeWhile(e => e.Key != card.Key).ToList();
        var own = effects[before.Count];
        return Chain([.. before.Select(Made), (Stopped(Group(own), step, card), own.FromCard)]);
    }

    private static (LookNode, string?) Made(Effect effect) => (Group(effect), effect.FromCard);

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
    private static LookNode Stopped(LookNode group, string step, RecipeCard card)
    {
        var inner = group.Inner!;
        var parts = step.Split(':');
        var node = inner.Nodes.Where(n => n.Kind == parts[0]).ElementAt(parts.Length > 1 ? int.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture) - 1 : 0);
        var end = inner.Nodes.Single(n => n.Kind == LookGraph.GroupOutputKind);
        var output = NodeCatalogue.Find(node.Kind)!.Outputs[0].Name;
        var start = inner.Nodes.Single(n => n.Kind == LookGraph.GroupInputKind);
        var links = inner.Links.Where(l => l.To != end.Id).ToList();
        if (NodeCatalogue.Find(node.Kind)!.Outputs[0].Type is var type and (PortType.Points or PortType.Shape))
        {
            (inner, node, output) = Shown(inner, node, output, type == PortType.Points, start, links, card);
        }

        // A texture without an edge is shown inside the layer, or it would hide the drawing.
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
                Ports = [.. inner.Ports.Where(p => p.Direction == PortDirection.Input || p.Name == "Picture")],
                Links = [.. links.Where(l => used.Contains(l.To))],
            },
        };
    }

    // A picture of what is not one: a shape in the colour of the card's wires, and points as marks over the faint layer. The marks are discs, or drops where the
    // points are turned different ways.
    private static (LookGraph Inner, LookNode Node, string Output) Shown(
        LookGraph inner, LookNode node, string output, bool isPoints, LookNode start, List<LookLink> links, RecipeCard card)
    {
        var added = new List<LookNode>();
        LookNode Add(string kind, params (string Name, LookValue Value)[] settings)
        {
            added.Add(new LookNode(NodeId.New(), kind, node.Position, [.. settings.Select(s => new NodeSetting(s.Name, s.Value))]));
            return added[^1];
        }

        var fill = Add("shape.fill", ("Colour", Effect.Rgb(card.Accent)));
        if (!isPoints)
        {
            links.Add(new LookLink(node.Id, output, fill.Id, "Shape"));
            return (inner with { Nodes = [.. inner.Nodes, .. added] }, fill, "Picture");
        }

        var mark = Add("shape.make", ("Kind", new ChoiceSetting(node.Kind == "points.vary" ? "drop" : "circle")), ("Inner", new NumberSetting(55)), ("Size", Effect.Mm(card.Mark * (node.Kind == "points.vary" ? 1.7 : 1))));
        var (marks, faint, over) = (Add("shape.copies"), Add("picture.opacity", ("Opacity", new NumberSetting(35))), Add("picture.blend"));
        links.AddRange(
        [
            new LookLink(mark.Id, "Shape", marks.Id, "Shape"), new LookLink(node.Id, output, marks.Id, "Points"), new LookLink(marks.Id, "Shape", fill.Id, "Shape"),
            new LookLink(start.Id, "Picture", faint.Id, "Picture"), new LookLink(faint.Id, "Picture", over.Id, "Below"), new LookLink(fill.Id, "Picture", over.Id, "Above"),
        ]);
        return (inner with { Nodes = [.. inner.Nodes, .. added] }, over, "Picture");
    }

    private static bool IsEndless(LookNode group) =>
        LookEngine.Evaluate(Chain([(group, null)]), new LookContext(Card.Create(SetId.New()), Schema.Empty, v => v.ToString()!)).Effect is { } effect && EffectMeasure.IsEndless(effect);

    // Each effect takes its picture from the one before, and its outline, if it follows one, from the last that gives one.
    private static LookGraph Chain(IEnumerable<(LookNode Group, string? FromCard)> groups)
    {
        var start = new LookNode(NodeId.New(), NodeCatalogue.LayerIn, new PanelPoint(0, 0), []);
        var nodes = new List<LookNode> { start };
        var links = new List<LookLink>();
        var (last, outline) = (start, start);
        var finishes = new SortedDictionary<string, LookNode>(StringComparer.Ordinal);
        var x = 260;
        foreach (var (group, fromCard) in groups)
        {
            if (fromCard is not null)
            {
                var field = new LookNode(NodeId.New(), "card.field", new PanelPoint(0, 240), [new NodeSetting("Field", new FieldSetting(Deck.Number))]);
                nodes.Add(field);
                links.Add(new LookLink(field.Id, "Number", group.Id, fromCard));
            }

            links.Add(new LookLink(last.Id, "Picture", group.Id, "Picture"));
            if (group.Inner!.Ports.Any(p => p is { Direction: PortDirection.Input, Type: PortType.Shape }))
            {
                links.Add(new LookLink(outline.Id, "Shape", group.Id, "Shape"));
            }

            // Foil and height go from one effect that gives them to the next, and then to the look, as the app wires them.
            foreach (var port in group.Inner.Ports.Where(p => p.Direction == PortDirection.Output && Enum.TryParse<Finish>(p.Name, out _)))
            {
                if (finishes.TryGetValue(port.Name, out var before))
                {
                    links.Add(new LookLink(before.Id, port.Name, group.Id, port.Name));
                }

                finishes[port.Name] = group;
            }

            last = group with { Position = new PanelPoint(x, 0) };
            outline = group.Inner.Ports.Any(p => p is { Direction: PortDirection.Output, Type: PortType.Shape }) ? last : outline;
            nodes.Add(last);
            x += 260;
        }

        var end = new LookNode(NodeId.New(), NodeCatalogue.LookOut, new PanelPoint(x, 0), []);
        links.Add(new LookLink(last.Id, "Picture", end.Id, "Look"));
        links.AddRange(finishes.Select(f => new LookLink(f.Value.Id, f.Key, end.Id, f.Key)));
        return new LookGraph([.. nodes, end], [.. links]);
    }
}
