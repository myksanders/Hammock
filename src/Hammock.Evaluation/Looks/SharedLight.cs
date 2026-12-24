using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Evaluation.Looks;

/// <summary>
/// Which nodes follow the project's one light (shown as "Shared light"; ADR 0047): a Light or Direction node whose
/// <see cref="Port"/> is on, or a group whose own is on and whose angle goes straight to such a node inside, as the
/// built-in effects do. Their own angle and altitude are then not used.
/// </summary>
public static class SharedLight
{
    /// <summary>The input that turns it on, by its name in files.</summary>
    public const string Port = "Project light";

    public const string Angle = "Angle";

    public const string Altitude = "Altitude";

    /// <summary>What the light gives for <paramref name="input"/>, when that input of the node follows it; null otherwise.</summary>
    public static decimal? ValueOf(GlobalLight light, LookGraph graph, LookNode node, string input)
    {
        ArgumentNullException.ThrowIfNull(light);
        return !Follows(graph, node, input) ? null : input == Angle ? light.Angle : light.Altitude;
    }

    /// <summary>Whether <paramref name="input"/> of the node is the shared light's, not the node's own.</summary>
    public static bool Follows(LookGraph graph, LookNode node, string input)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(node);
        if (graph.LinkInto(node.Id, Port) is not null
            || (node.SettingOf(Port) ?? NodeCatalogue.Find(node.Kind)?.Input(Port)?.Default) is not YesNoSetting { Value: true })
        {
            return false;
        }

        if (node.Inner is not { } inner)
        {
            return Has(node.Kind, input);
        }

        var inputs = inner.Nodes.Where(n => n.Kind == LookGraph.GroupInputKind).Select(n => n.Id).ToHashSet();
        return inner.Links.Any(l => inputs.Contains(l.From) && l.Output == input && l.Input == input
            && inner.Find(l.To) is { } to && Has(to.Kind, input)
            && inner.LinkInto(to.Id, Port) is { Output: Port } on && inputs.Contains(on.From));
    }

    /// <summary>Whether any node of the look, or in its groups, follows the shared light.</summary>
    public static bool IsUsedBy(LookGraph look)
    {
        ArgumentNullException.ThrowIfNull(look);
        return look.Nodes.Any(n => Follows(look, n, Angle) || (n.Inner is { } inner && IsUsedBy(inner)));
    }

    /// <summary>How many layers of the project have a look that follows the shared light, leaving out <paramref name="layer"/> of <paramref name="template"/>.</summary>
    public static int OtherLayers(Project project, TemplateId template, LayerId layer)
    {
        ArgumentNullException.ThrowIfNull(project);
        return project.Templates.Values.Sum(t => t.Looks.Count(l => (t.Id != template || l.Layer != layer) && IsUsedBy(l.Graph)));
    }

    private static bool Has(string kind, string input) =>
        (kind == NodeCatalogue.Light && (input is Angle or Altitude)) || (kind == NodeCatalogue.Direction && input == Angle);
}
