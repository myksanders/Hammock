using Hammock.Model.Editing;
using Hammock.Model.Projects;

namespace Hammock.Model.Tests.Support;

/// <summary>
/// Describes a change set as text, and works out the true changes between two versions the slow way, by
/// comparing everything. The document's change sets, which look only where a transaction touched, must
/// always agree with this.
/// </summary>
internal static class Changes
{
    public static string Describe(ChangeSet c) => string.Join('\n',
        $"cards +[{string.Join(',', c.CardsAdded)}] ~[{string.Join(',', c.CardsChanged)}] -[{string.Join(',', c.CardsRemoved)}]",
        $"fields +[{string.Join(',', c.FieldsAdded)}] ~[{string.Join(',', c.FieldsChanged)}] -[{string.Join(',', c.FieldsRemoved)}] reordered={c.FieldsReordered}",
        $"sets +[{string.Join(',', c.SetsAdded)}] ~[{string.Join(',', c.SetsChanged)}] -[{string.Join(',', c.SetsRemoved)}] reordered={c.SetsReordered}",
        $"project={c.ProjectChanged}");

    public static string ComparingEverything(Project before, Project after)
    {
        var (cardsAdded, cardsChanged, cardsRemoved) = Compare(
            before.Cards.ToDictionary(kv => kv.Key, kv => (object)kv.Value),
            after.Cards.ToDictionary(kv => kv.Key, kv => (object)kv.Value));
        var (fieldsAdded, fieldsChanged, fieldsRemoved) = Compare(
            before.Fields.ToDictionary(f => f.Id, f => (object)f),
            after.Fields.ToDictionary(f => f.Id, f => (object)f));
        var (setsAdded, setsChanged, setsRemoved) = Compare(
            before.Sets.ToDictionary(s => s.Id, s => (object)s),
            after.Sets.ToDictionary(s => s.Id, s => (object)s));

        return string.Join('\n',
            $"cards +[{string.Join(',', cardsAdded)}] ~[{string.Join(',', cardsChanged)}] -[{string.Join(',', cardsRemoved)}]",
            $"fields +[{string.Join(',', fieldsAdded)}] ~[{string.Join(',', fieldsChanged)}] -[{string.Join(',', fieldsRemoved)}] reordered={Reordered(before.Fields.Select(f => f.Id), after.Fields.Select(f => f.Id))}",
            $"sets +[{string.Join(',', setsAdded)}] ~[{string.Join(',', setsChanged)}] -[{string.Join(',', setsRemoved)}] reordered={Reordered(before.Sets.Select(s => s.Id), after.Sets.Select(s => s.Id))}",
            $"project={before.Name != after.Name}");
    }

    private static (List<T> Added, List<T> Changed, List<T> Removed) Compare<T>(Dictionary<T, object> before, Dictionary<T, object> after)
        where T : struct, IComparable<T>
    {
        var added = after.Keys.Where(k => !before.ContainsKey(k)).Order().ToList();
        var removed = before.Keys.Where(k => !after.ContainsKey(k)).Order().ToList();
        var changed = after.Keys.Where(k => before.TryGetValue(k, out var old) && !ReferenceEquals(old, after[k])).Order().ToList();
        return (added, changed, removed);
    }

    private static bool Reordered<T>(IEnumerable<T> before, IEnumerable<T> after)
    {
        var a = before.ToList();
        var b = after.ToList();
        return !a.Where(b.Contains).SequenceEqual(b.Where(a.Contains));
    }
}
