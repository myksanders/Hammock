using Hammock.Model.Templates;

namespace Hammock.Model.Editing;

/// <summary>The keys an edit touched. Only these are compared to build its <see cref="ChangeSet"/>.</summary>
public sealed class Touched
{
    public SortedSet<CardId> Cards { get; } = [];

    public SortedSet<FieldId> Fields { get; } = [];

    public SortedSet<SetId> Sets { get; } = [];

    public SortedSet<TemplateId> Templates { get; } = [];

    public bool Structure { get; set; }

    public bool IsEmpty => Cards.Count == 0 && Fields.Count == 0 && Sets.Count == 0 && Templates.Count == 0 && !Structure;

    /// <summary>Every key in either project, so a comparison covers all of both.</summary>
    public static Touched Everything(Project a, Project b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        var touched = new Touched { Structure = true };
        foreach (var p in (Project[])[a, b])
        {
            touched.Cards.UnionWith(p.Cards.Keys);
            touched.Fields.UnionWith(p.Schema.Fields.Select(f => f.Id));
            touched.Sets.UnionWith(p.Sets.Select(s => s.Id));
            touched.Templates.UnionWith(p.Templates.Keys);
        }

        return touched;
    }

    public void UnionWith(Touched other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Cards.UnionWith(other.Cards);
        Fields.UnionWith(other.Fields);
        Sets.UnionWith(other.Sets);
        Templates.UnionWith(other.Templates);
        Structure |= other.Structure;
    }
}
