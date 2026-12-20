using System.Collections;
using System.Collections.Immutable;
using System.Runtime.CompilerServices;

namespace Hammock.Model;

/// <summary>
/// An immutable list that compares by content, so records holding lists compare by content too (two layers
/// with the same points are equal). Write one with a collection expression: <c>ValueList&lt;int&gt; x = [1, 2];</c>.
/// </summary>
[CollectionBuilder(typeof(ValueList), nameof(ValueList.Create))]
public readonly struct ValueList<T> : IReadOnlyList<T>, IEquatable<ValueList<T>>
{
    private readonly ImmutableList<T>? _items;

    public ValueList(IEnumerable<T> items) => _items = [.. items];

    private ValueList(ImmutableList<T> items) => _items = items;

    private ImmutableList<T> Items => _items ?? [];

    public int Count => Items.Count;

    public bool IsEmpty => Items.IsEmpty;

    public T this[int index] => Items[index];

    public ValueList<T> Add(T item) => new(Items.Add(item));

    public ValueList<T> Insert(int index, T item) => new(Items.Insert(index, item));

    public ValueList<T> SetItem(int index, T item) => new(Items.SetItem(index, item));

    public ValueList<T> RemoveAt(int index) => new(Items.RemoveAt(index));

    public int FindIndex(Predicate<T> match) => Items.FindIndex(match);

    public ImmutableList<T>.Enumerator GetEnumerator() => Items.GetEnumerator();

    IEnumerator<T> IEnumerable<T>.GetEnumerator() => Items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => Items.GetEnumerator();

    public bool Equals(ValueList<T> other) =>
        ReferenceEquals(Items, other.Items) || Items.SequenceEqual(other.Items, EqualityComparer<T>.Default);

    public override bool Equals(object? obj) => obj is ValueList<T> other && Equals(other);

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Count);
        foreach (var item in Items.Take(8))
        {
            hash.Add(item);
        }

        return hash.ToHashCode();
    }

    public static bool operator ==(ValueList<T> left, ValueList<T> right) => left.Equals(right);

    public static bool operator !=(ValueList<T> left, ValueList<T> right) => !left.Equals(right);

    public override string ToString() => $"[{string.Join(", ", Items)}]";
}

/// <summary>Builds <see cref="ValueList{T}"/>s; collection expressions use it.</summary>
public static class ValueList
{
    public static ValueList<T> Create<T>(ReadOnlySpan<T> items) => new(items.ToArray());
}
