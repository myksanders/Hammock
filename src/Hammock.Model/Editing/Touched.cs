namespace Hammock.Model.Editing;

/// <summary>The keys an edit touched. Only these are compared to build its <see cref="ChangeSet"/>.</summary>
public sealed class Touched
{
    public SortedSet<CardId> Cards { get; } = [];

    public SortedSet<FieldId> Fields { get; } = [];

    public SortedSet<SetId> Sets { get; } = [];

    public bool Structure { get; set; }

    public bool IsEmpty => Cards.Count == 0 && Fields.Count == 0 && Sets.Count == 0 && !Structure;

    public void UnionWith(Touched other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Cards.UnionWith(other.Cards);
        Fields.UnionWith(other.Fields);
        Sets.UnionWith(other.Sets);
        Structure |= other.Structure;
    }
}
