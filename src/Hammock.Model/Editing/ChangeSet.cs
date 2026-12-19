using System.Collections.Immutable;
using Hammock.Model.Projects;

namespace Hammock.Model.Editing;

/// <summary>
/// Exactly what differs between two versions of a project: which cards, fields and sets were added,
/// changed or removed, and whether the field or set order or the project's own settings changed.
/// Views refresh only what is listed, and autosave writes only those files. It is computed from what a
/// transaction touched, so its cost depends on the size of the edit, not the size of the project.
/// </summary>
public sealed class ChangeSet
{
    private ChangeSet(
        ImmutableArray<CardId> cardsAdded,
        ImmutableArray<CardId> cardsChanged,
        ImmutableArray<CardId> cardsRemoved,
        ImmutableArray<FieldId> fieldsAdded,
        ImmutableArray<FieldId> fieldsChanged,
        ImmutableArray<FieldId> fieldsRemoved,
        bool fieldsReordered,
        ImmutableArray<SetId> setsAdded,
        ImmutableArray<SetId> setsChanged,
        ImmutableArray<SetId> setsRemoved,
        bool setsReordered,
        bool projectChanged)
    {
        CardsAdded = cardsAdded;
        CardsChanged = cardsChanged;
        CardsRemoved = cardsRemoved;
        FieldsAdded = fieldsAdded;
        FieldsChanged = fieldsChanged;
        FieldsRemoved = fieldsRemoved;
        FieldsReordered = fieldsReordered;
        SetsAdded = setsAdded;
        SetsChanged = setsChanged;
        SetsRemoved = setsRemoved;
        SetsReordered = setsReordered;
        ProjectChanged = projectChanged;
    }

    public static ChangeSet None { get; } = new([], [], [], [], [], [], false, [], [], [], false, false);

    public ImmutableArray<CardId> CardsAdded { get; }

    /// <summary>Cards that exist in both versions but are no longer the same object.</summary>
    public ImmutableArray<CardId> CardsChanged { get; }

    public ImmutableArray<CardId> CardsRemoved { get; }

    public ImmutableArray<FieldId> FieldsAdded { get; }

    public ImmutableArray<FieldId> FieldsChanged { get; }

    public ImmutableArray<FieldId> FieldsRemoved { get; }

    /// <summary>The fields present in both versions are in a different order.</summary>
    public bool FieldsReordered { get; }

    public ImmutableArray<SetId> SetsAdded { get; }

    public ImmutableArray<SetId> SetsChanged { get; }

    public ImmutableArray<SetId> SetsRemoved { get; }

    /// <summary>The sets present in both versions are in a different order.</summary>
    public bool SetsReordered { get; }

    /// <summary>The project's own settings (its name) changed.</summary>
    public bool ProjectChanged { get; }

    public bool IsEmpty =>
        CardsAdded.IsEmpty && CardsChanged.IsEmpty && CardsRemoved.IsEmpty &&
        FieldsAdded.IsEmpty && FieldsChanged.IsEmpty && FieldsRemoved.IsEmpty && !FieldsReordered &&
        SetsAdded.IsEmpty && SetsChanged.IsEmpty && SetsRemoved.IsEmpty && !SetsReordered &&
        !ProjectChanged;

    /// <summary>The changes that lead back again: what was added is removed, and the other way round.</summary>
    public ChangeSet Inverse() => new(
        CardsRemoved, CardsChanged, CardsAdded,
        FieldsRemoved, FieldsChanged, FieldsAdded, FieldsReordered,
        SetsRemoved, SetsChanged, SetsAdded, SetsReordered,
        ProjectChanged);

    /// <summary>
    /// Compares two versions, but only at the places listed in <paramref name="touched"/>. Anything not
    /// touched is assumed unchanged; the transaction guarantees that. Each list is sorted by ID, so the
    /// result never depends on the order of the edits.
    /// </summary>
    internal static ChangeSet Between(Project before, Project after, Touches touched)
    {
        if (ReferenceEquals(before, after))
        {
            return None;
        }

        var (cardsAdded, cardsChanged, cardsRemoved) = Classify(touched.Cards, id => before.FindCard(id), id => after.FindCard(id));

        var fieldsBefore = touched.Fields.Count == 0 ? null : before.Fields.ToDictionary(f => f.Id);
        var fieldsAfter = touched.Fields.Count == 0 ? null : after.Fields.ToDictionary(f => f.Id);
        var (fieldsAdded, fieldsChanged, fieldsRemoved) = Classify(touched.Fields, id => fieldsBefore!.GetValueOrDefault(id), id => fieldsAfter!.GetValueOrDefault(id));

        var (setsAdded, setsChanged, setsRemoved) = Classify(touched.Sets, id => before.FindSet(id), id => after.FindSet(id));

        var fieldsReordered = touched.FieldOrder && !ReferenceEquals(before.Fields, after.Fields) && Reordered(before.Fields.Select(f => f.Id), after.Fields.Select(f => f.Id));
        var setsReordered = touched.SetOrder && !ReferenceEquals(before.Sets, after.Sets) && Reordered(before.Sets.Select(s => s.Id), after.Sets.Select(s => s.Id));
        var projectChanged = touched.ProjectSettings && !string.Equals(before.Name, after.Name, StringComparison.Ordinal);

        return new ChangeSet(
            cardsAdded, cardsChanged, cardsRemoved,
            fieldsAdded, fieldsChanged, fieldsRemoved, fieldsReordered,
            setsAdded, setsChanged, setsRemoved, setsReordered,
            projectChanged);
    }

    private static (ImmutableArray<TId> Added, ImmutableArray<TId> Changed, ImmutableArray<TId> Removed) Classify<TId, TItem>(
        HashSet<TId> ids, Func<TId, TItem?> before, Func<TId, TItem?> after)
        where TId : struct, IComparable<TId>
        where TItem : class
    {
        if (ids.Count == 0)
        {
            return ([], [], []);
        }

        var added = ImmutableArray.CreateBuilder<TId>();
        var changed = ImmutableArray.CreateBuilder<TId>();
        var removed = ImmutableArray.CreateBuilder<TId>();
        foreach (var id in ids.Order())
        {
            var old = before(id);
            var now = after(id);
            if (old is null && now is not null)
            {
                added.Add(id);
            }
            else if (old is not null && now is null)
            {
                removed.Add(id);
            }
            else if (old is not null && !ReferenceEquals(old, now))
            {
                changed.Add(id); // shared structure: an untouched item is the very same object
            }
        }

        return (added.ToImmutable(), changed.ToImmutable(), removed.ToImmutable());
    }

    /// <summary>Whether the items present in both sequences appear in a different relative order.</summary>
    private static bool Reordered<TId>(IEnumerable<TId> before, IEnumerable<TId> after)
        where TId : struct
    {
        var a = before.ToList();
        var b = after.ToList();
        var inBoth = a.Intersect(b).ToHashSet();
        return !a.Where(inBoth.Contains).SequenceEqual(b.Where(inBoth.Contains));
    }
}

/// <summary>What a transaction or gesture touched: the only places a change set needs to look.</summary>
internal sealed class Touches
{
    public HashSet<CardId> Cards { get; } = [];

    public HashSet<FieldId> Fields { get; } = [];

    public HashSet<SetId> Sets { get; } = [];

    public bool FieldOrder { get; set; }

    public bool SetOrder { get; set; }

    public bool ProjectSettings { get; set; }

    public void Add(Touches other)
    {
        Cards.UnionWith(other.Cards);
        Fields.UnionWith(other.Fields);
        Sets.UnionWith(other.Sets);
        FieldOrder |= other.FieldOrder;
        SetOrder |= other.SetOrder;
        ProjectSettings |= other.ProjectSettings;
    }
}
