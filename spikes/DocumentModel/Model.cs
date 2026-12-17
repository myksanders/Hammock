using System.Collections.Immutable;

namespace Hammock.Spikes.DocumentModel;

// The project as one immutable tree. Every "change" builds a new tree that shares all unchanged
// parts with the old one, so keeping every past version (for undo) costs little.

public readonly record struct CardId(Guid Value) : IComparable<CardId>
{
    public static CardId New() => new(Guid.CreateVersion7());

    public int CompareTo(CardId other) => Value.CompareTo(other.Value);

    public static bool operator <(CardId a, CardId b) => a.CompareTo(b) < 0;

    public static bool operator <=(CardId a, CardId b) => a.CompareTo(b) <= 0;

    public static bool operator >(CardId a, CardId b) => a.CompareTo(b) > 0;

    public static bool operator >=(CardId a, CardId b) => a.CompareTo(b) >= 0;
}

public readonly record struct FieldId(string Value);

public readonly record struct LayerId(Guid Value)
{
    public static LayerId New() => new(Guid.NewGuid());
}

public enum FieldType
{
    Text,
    Number,
    Choice,
}

public sealed record FieldDef(FieldId Id, string Name, FieldType Type, ImmutableList<string> Choices);

public sealed record Schema(ImmutableList<FieldDef> Fields);

public abstract record FieldValue;

public sealed record TextValue(string Text) : FieldValue;

public sealed record NumberValue(decimal Number) : FieldValue;

public sealed record ChoiceValue(string Choice) : FieldValue;

/// <summary>A card: a stable ID that never changes (even on rename) plus one value per schema field.</summary>
public sealed record Card(CardId Id, string SetId, ImmutableDictionary<FieldId, FieldValue> Values);

public enum LayerKind
{
    Group,
    Shape,
    Image,
    Text,
}

/// <summary>A template layer. Groups hold children, like Illustrator's layers panel. Units: points.</summary>
public sealed record Layer(LayerId Id, string Name, LayerKind Kind, float X, float Y, float Width, float Height, bool Visible, ImmutableList<Layer> Children);

public sealed record Template(string Id, string Name, Layer Root);

public sealed record Project(
    string Name,
    Schema Schema,
    ImmutableSortedDictionary<CardId, Card> Cards,
    ImmutableSortedDictionary<string, Template> Templates);

/// <summary>Path-copying helpers for the layer tree: update one layer, rebuilding only its ancestors.</summary>
public static class LayerTree
{
    public static Layer Update(Layer root, LayerId id, Func<Layer, Layer> change)
    {
        if (root.Id == id)
        {
            return change(root);
        }

        for (var i = 0; i < root.Children.Count; i++)
        {
            var child = root.Children[i];
            var updated = Update(child, id, change);
            if (!ReferenceEquals(updated, child))
            {
                return root with { Children = root.Children.SetItem(i, updated) };
            }
        }

        return root;
    }

    public static IEnumerable<Layer> All(Layer root) => root.Children.SelectMany(All).Prepend(root);

    public static (Layer Root, Layer? Removed) Remove(Layer root, LayerId id)
    {
        var index = root.Children.FindIndex(c => c.Id == id);
        if (index >= 0)
        {
            return (root with { Children = root.Children.RemoveAt(index) }, root.Children[index]);
        }

        for (var i = 0; i < root.Children.Count; i++)
        {
            var (child, removed) = Remove(root.Children[i], id);
            if (removed is not null)
            {
                return (root with { Children = root.Children.SetItem(i, child) }, removed);
            }
        }

        return (root, null);
    }

    public static Layer InsertInto(Layer root, LayerId groupId, Layer layer, int index) =>
        Update(root, groupId, g => g with { Children = g.Children.Insert(Math.Clamp(index, 0, g.Children.Count), layer) });
}
