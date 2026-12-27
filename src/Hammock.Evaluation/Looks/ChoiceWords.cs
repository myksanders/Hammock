using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Evaluation.Looks;

/// <summary>
/// The words a text setting is there for: those the Choose nodes it goes to look for, such as gold, silver and rainbow for a foil's colours. Any
/// other text may still be typed.
/// </summary>
public static class ChoiceWords
{
    /// <summary>The words for <paramref name="input"/> of <paramref name="node"/>, a Choose node's own key or a group's port that reaches one.</summary>
    public static IReadOnlyList<string> Of(LookNode node, string input)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (node.Kind.StartsWith("logic.choose-", StringComparison.Ordinal))
        {
            return input != "Key" ? [] : [.. node.Settings
                .Where(s => s.Name.StartsWith("When ", StringComparison.Ordinal)).OrderBy(s => s.Name, StringComparer.Ordinal)
                .Select(s => s.Value).OfType<TextSetting>().Select(t => t.Text.Trim()).Where(t => t.Length > 0)];
        }

        return node.Inner is not { } inner ? [] : [.. inner.Links
            .Where(l => l.Output == input && inner.Find(l.From)?.Kind == LookGraph.GroupInputKind)
            .SelectMany(l => inner.Find(l.To) is { } to ? Of(to, l.Input) : [])
            .Distinct(StringComparer.OrdinalIgnoreCase)];
    }
}
