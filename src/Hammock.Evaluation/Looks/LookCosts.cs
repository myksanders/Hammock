using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Evaluation.Looks;

/// <summary>How a node's drawing time feels while editing, for the light on its header.</summary>
public enum DrawSpeed
{
    /// <summary>Goes unnoticed, even with a dozen like it.</summary>
    Fast,

    /// <summary>Takes a good part of a screen frame.</summary>
    Medium,

    /// <summary>Takes a whole screen frame (a 60th of a second) or more by itself.</summary>
    Slow,
}

/// <summary>Which node a look's drawing time is spent on (ADR 0050).</summary>
public static class LookCosts
{
    private const double MediumMilliseconds = 5;
    private const double SlowMilliseconds = 1000.0 / 60;

    /// <summary>
    /// The pictures each node of <paramref name="graph"/> makes itself: those in what it gives that aren't in what it
    /// takes. A group's are every picture made inside it. Nodes that make none (values, muted nodes) are left out.
    /// <paramref name="wires"/> is what each wire carries (<see cref="LookEngine.WireValues"/>).
    /// </summary>
    public static IReadOnlyDictionary<NodeId, IReadOnlySet<Effect>> OwnPictures(LookGraph graph, IReadOnlyDictionary<LookLink, Flow> wires)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(wires);
        var own = new Dictionary<NodeId, IReadOnlySet<Effect>>();
        foreach (var node in graph.Nodes.Where(n => n.Kind != LookGraph.GroupInputKind))
        {
            var pictures = Pictures(l => l.From == node.Id);
            pictures.ExceptWith(Pictures(l => l.To == node.Id));
            if (pictures.Count > 0)
            {
                own[node.Id] = pictures;
            }
        }

        return own;

        HashSet<Effect> Pictures(Func<LookLink, bool> which) =>
            [.. wires.Where(w => which(w.Key)).Select(w => w.Value).OfType<PictureFlow>().SelectMany(p => EffectTree.All(p.Picture))];
    }

    /// <summary>
    /// How long each node took, from the time each picture took. A node none of whose pictures were drawn, as nothing in
    /// the look uses it, is left out.
    /// </summary>
    public static IReadOnlyDictionary<NodeId, TimeSpan> Times(
        IReadOnlyDictionary<NodeId, IReadOnlySet<Effect>> ownPictures, IReadOnlyDictionary<Effect, TimeSpan> times)
    {
        ArgumentNullException.ThrowIfNull(ownPictures);
        ArgumentNullException.ThrowIfNull(times);
        return ownPictures
            .Select(n => (n.Key, Drawn: n.Value.Where(times.ContainsKey).ToList()))
            .Where(n => n.Drawn.Count > 0)
            .ToDictionary(n => n.Key, n => n.Drawn.Aggregate(TimeSpan.Zero, (sum, e) => sum + times[e]));
    }

    public static DrawSpeed SpeedOf(TimeSpan time) =>
        time.TotalMilliseconds >= SlowMilliseconds ? DrawSpeed.Slow : time.TotalMilliseconds >= MediumMilliseconds ? DrawSpeed.Medium : DrawSpeed.Fast;
}
