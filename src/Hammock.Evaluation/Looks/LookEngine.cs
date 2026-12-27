using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Evaluation.Looks;

/// <summary>What a graph works out from: the card, the schema its fields are in, and how field values read as text.</summary>
public sealed record LookContext(Card Card, Schema Schema, ValueFormatter Format)
{
    /// <summary>The project's light, which light nodes use unless told otherwise.</summary>
    public GlobalLight Light { get; init; } = GlobalLight.Default;

    /// <summary>
    /// The layer whose look this is, as it is on the card (<see cref="CardEvaluator.ForCard"/>): what the layer node's
    /// property outputs give. Null gives none.
    /// </summary>
    public Layer? Layer { get; init; }

    /// <summary>Whether the project has the picture of a name, for a node that uses one to say when it's missing; null when nobody asks.</summary>
    public Func<string, bool>? HasPicture { get; init; }
}

/// <summary>
/// A layer's look for one card: the effect to draw (null when the layer draws as it is) and the nodes that passed their
/// input through, and why.
/// </summary>
public sealed record LookResult(Effect? Effect, ValueList<LookProblem> Problems)
{
    /// <summary>What is wired into the look's Foil (ADR 0062): null when nothing is, <see cref="EmptyPicture"/> when what is gives nothing.</summary>
    public Effect? Foil { get; init; }

    /// <summary>As <see cref="Foil"/>, for Gloss.</summary>
    public Effect? Gloss { get; init; }

    /// <summary>As <see cref="Foil"/>, for Height.</summary>
    public Effect? Height { get; init; }

    public static LookResult Plain { get; } = new(null, []);
}

/// <summary>
/// Works out a look graph for a card (ADR 0044). Values are pulled from the look's output backwards, so a node whose
/// result nobody uses is never worked out. A node that can't do its work (muted, of a kind not known, a field gone, a
/// sum with no answer) passes its first input of the wanted type through, and the reason is kept for the node panel:
/// a graph never breaks a card.
/// </summary>
public static class LookEngine
{
    public static LookResult Evaluate(LookGraph graph, LookContext context)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(context);
        if (graph.Nodes.FirstOrDefault(n => n.Kind == NodeCatalogue.LookOut) is not { } output)
        {
            return LookResult.Plain;
        }

        var run = new Run(context);
        var top = new Frame(graph, [], null, null);
        var picture = ((PictureFlow)run.Input(top, output, "Look", PortType.Picture)).Picture;
        var (foil, gloss, height) = (Finish("Foil"), Finish("Gloss"), Finish("Height"));
        return new LookResult(picture is LayerPicture ? null : picture, [.. run.Problems]) { Foil = foil, Gloss = gloss, Height = height };

        Effect? Finish(string input) =>
            graph.LinkInto(output.Id, input) is null ? null : ((PictureFlow)run.Input(top, output, input, PortType.Picture)).Picture;
    }

    /// <summary>
    /// The value on each wire of the graph at <paramref name="path"/> (through groups), for the node panel's previews,
    /// with the problems met working them out. A wire that carries nothing is left out.
    /// </summary>
    public static (IReadOnlyDictionary<LookLink, Flow> Values, ValueList<LookProblem> Problems) WireValues(LookGraph graph, IReadOnlyList<NodeId> path, LookContext context)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(context);
        var run = new Run(context);
        var frame = new Frame(graph, [], null, null);
        foreach (var id in path)
        {
            var group = frame.Graph.Find(id) is { Inner: not null } g ? g : throw new KeyNotFoundException($"Node {id} isn't a group in this graph.");
            frame = Run.Enter(frame, group);
        }

        var values = new Dictionary<LookLink, Flow>();
        foreach (var link in frame.Graph.Links)
        {
            if (frame.Graph.Find(link.From) is { } from && run.Probe(frame, from, link.Output) is { } flow)
            {
                values[link] = flow;
            }
        }

        return (values, [.. run.Problems]);
    }

    // One graph being worked out: the top graph, or a group's inner graph inside the frame that holds the group.
    private sealed class Frame(LookGraph graph, ValueList<NodeId> path, Frame? parent, LookNode? group)
    {
        public LookGraph Graph { get; } = graph;

        public ValueList<NodeId> Path { get; } = path;

        public Frame? Parent { get; } = parent;

        public LookNode? Group { get; } = group;

        public Dictionary<NodeId, IReadOnlyDictionary<string, Flow>?> Done { get; } = [];

        public Dictionary<NodeId, Frame> Groups { get; } = [];

        public HashSet<NodeId> Working { get; } = [];
    }

    private sealed class Run(LookContext context)
    {
        private readonly HashSet<LookProblem> _seen = [];

        public List<LookProblem> Problems { get; } = [];

        // The value going into an input: its wire's, if that gives the right type; else the node's setting; else the
        // kind's default; else the type's empty value.
        public Flow Input(Frame frame, LookNode node, string input, PortType type)
        {
            if (frame.Graph.LinkInto(node.Id, input) is { } link && frame.Graph.Find(link.From) is { } from)
            {
                switch (Output(frame, from, link.Output, type))
                {
                    case { } flow when flow.Type == type:
                        return flow;
                    case not null:
                        Problem(frame, node, LookProblemKind.WrongType);
                        break;
                }
            }

            if (NodeCatalogue.FlowOf(node.SettingOf(input)) is { } set && set.Type == type)
            {
                return set;
            }

            return NodeCatalogue.FlowOf(NodeCatalogue.Find(node.Kind)?.Input(input)?.Default) ?? NodeCatalogue.EmptyOf(type);
        }

        // The value an output gives, or null when it gives none (nothing to pass through).
        private Flow? Output(Frame frame, LookNode node, string output, PortType wanted)
        {
            if (!frame.Working.Add(node.Id))
            {
                return null; // A loop, which a valid graph never has: give nothing rather than recurse forever.
            }

            try
            {
                if (node.Kind == LookGraph.GroupInputKind)
                {
                    return frame is { Parent: { } parent, Group: { } group } && GroupPortType(frame.Graph, PortDirection.Input, output) is { } t
                        ? Input(parent, group, output, t)
                        : null;
                }

                if (node.Muted)
                {
                    return PassThrough(frame, node, output, wanted);
                }

                if (node.Kind == LookGraph.GroupKind)
                {
                    return GroupOutput(frame, node, output, wanted);
                }

                var outputs = Work(frame, node);
                if (outputs is null)
                {
                    return PassThrough(frame, node, output, wanted);
                }

                if (!outputs.TryGetValue(output, out var flow))
                {
                    if (NodeCatalogue.Find(node.Kind)?.Output(output) is not null)
                    {
                        Problem(frame, node, LookProblemKind.NoValue);
                    }

                    return PassThrough(frame, node, output, wanted);
                }

                return flow;
            }
            finally
            {
                frame.Working.Remove(node.Id);
            }
        }

        private IReadOnlyDictionary<string, Flow>? Work(Frame frame, LookNode node)
        {
            if (frame.Done.TryGetValue(node.Id, out var done))
            {
                return done;
            }

            IReadOnlyDictionary<string, Flow>? outputs = null;
            if (NodeCatalogue.Find(node.Kind) is not { } kind)
            {
                Problem(frame, node, LookProblemKind.UnknownKind);
            }
            else
            {
                try
                {
                    outputs = kind.Work(new Inputs(this, frame, node, kind, context));
                }
                catch (NodeFailedException failed)
                {
                    Problem(frame, node, failed.Kind);
                }
            }

            frame.Done[node.Id] = outputs;
            return outputs;
        }

        // The value an output gives as its own type, for a preview: the type the catalogue or the group's ports say.
        public Flow? Probe(Frame frame, LookNode node, string output)
        {
            var type = node.Kind switch
            {
                LookGraph.GroupKind => GroupPortType(node.Inner!, PortDirection.Output, output),
                LookGraph.GroupInputKind => GroupPortType(frame.Graph, PortDirection.Input, output),
                _ => NodeCatalogue.Find(node.Kind)?.Output(output)?.Type,
            };
            return type is { } t ? Output(frame, node, output, t) : Output(frame, node, output, PortType.Picture);
        }

        public static Frame Enter(Frame frame, LookNode group)
        {
            if (!frame.Groups.TryGetValue(group.Id, out var inner))
            {
                inner = new Frame(group.Inner!, frame.Path.Add(group.Id), frame, group);
                frame.Groups[group.Id] = inner;
            }

            return inner;
        }

        private Flow? GroupOutput(Frame frame, LookNode group, string output, PortType wanted)
        {
            var inner = group.Inner!;
            var innerFrame = Enter(frame, group);

            if (GroupPortType(inner, PortDirection.Output, output) is not { } type
                || inner.Nodes.FirstOrDefault(n => n.Kind == LookGraph.GroupOutputKind) is not { } end
                || inner.LinkInto(end.Id, output) is null)
            {
                Problem(frame, group, LookProblemKind.GroupOutputMissing);
                return PassThrough(frame, group, output, wanted);
            }

            return Input(innerFrame, end, output, type);
        }

        // A node that can't work gives its first input of the wanted type: in its kind's order, in its group's port
        // order, or, for a kind not known, in the order its wires were made. A group that takes in what it gives out by the
        // same name, such as the foil so far, gives that alone: without the effect there is no other foil.
        private Flow? PassThrough(Frame frame, LookNode node, string output, PortType wanted)
        {
            IEnumerable<string> inputs = node.Kind == LookGraph.GroupKind
                ? GroupPortType(node.Inner!, PortDirection.Input, output) == wanted ? [output] : node.Inner!.Ports.Where(p => p.Direction == PortDirection.Input && p.Type == wanted).Select(p => p.Name)
                : NodeCatalogue.Find(node.Kind) is { } kind
                    ? kind.Inputs.Where(p => p.Type == wanted).Select(p => p.Name)
                    : frame.Graph.Links.Where(l => l.To == node.Id).Select(l => l.Input);
            foreach (var input in inputs)
            {
                if (frame.Graph.LinkInto(node.Id, input) is { } link
                    && frame.Graph.Find(link.From) is { } from
                    && Output(frame, from, link.Output, wanted) is { } flow
                    && flow.Type == wanted)
                {
                    return flow;
                }
            }

            return null;
        }

        private static PortType? GroupPortType(LookGraph graph, PortDirection direction, string name) =>
            graph.Ports.FirstOrDefault(p => p.Direction == direction && p.Name == name)?.Type;

        private void Problem(Frame frame, LookNode node, LookProblemKind kind)
        {
            var problem = new LookProblem(frame.Path, node.Id, kind);
            if (_seen.Add(problem))
            {
                Problems.Add(problem);
            }
        }

        private sealed class Inputs(Run run, Frame frame, LookNode node, NodeKind kind, LookContext context) : INodeInputs
        {
            public Card Card => context.Card;

            public Schema Schema => context.Schema;

            public string Format(FieldValue value) => context.Format(value);

            public GlobalLight Light => context.Light;

            public Layer? Layer => context.Layer;

            public bool HasPicture(string asset) => context.HasPicture?.Invoke(asset) ?? true;

            public Flow Input(string name) =>
                kind.Input(name) is { } port
                    ? run.Input(frame, node, name, port.Type)
                    : throw new InvalidOperationException($"Node kind {kind.Kind} has no input \"{name}\".");

            public LookValue? Setting(string name) => node.SettingOf(name);

            public void Note(LookProblemKind kind) => run.Problem(frame, node, kind);

            public string Choice(string name)
            {
                var option = kind.Options.FirstOrDefault(o => o.Name == name) ?? throw new InvalidOperationException($"Node kind {kind.Kind} has no option \"{name}\".");
                return node.SettingOf(name) switch
                {
                    null => option.Default!,
                    ChoiceSetting c when option.Choices.Contains(c.Choice) => c.Choice,
                    _ => throw new NodeFailedException(LookProblemKind.UnknownChoice),
                };
            }
        }
    }
}
