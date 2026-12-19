namespace Hammock.Model;

// Stable identities. A card, field or set keeps its ID for life, through renames, moves and edits, so
// references, history and re-imports always find the same thing. IDs are UUID v7: they start with a timestamp, so
// sorting by ID roughly follows creation time (not exactly, within the same millisecond). They are never shown to the user.

/// <summary>The identity of a card.</summary>
public readonly record struct CardId(Guid Value) : IComparable<CardId>
{
    public static CardId New() => new(Guid.CreateVersion7());

    public static CardId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(CardId other) => Value.CompareTo(other.Value);

    public static bool operator <(CardId left, CardId right) => left.CompareTo(right) < 0;

    public static bool operator >(CardId left, CardId right) => left.CompareTo(right) > 0;

    public static bool operator <=(CardId left, CardId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(CardId left, CardId right) => left.CompareTo(right) >= 0;

    /// <summary>32 lowercase hex digits, no dashes: safe as a file name.</summary>
    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a field in the schema. Renaming a field keeps its ID, so card data stays attached.</summary>
public readonly record struct FieldId(Guid Value) : IComparable<FieldId>
{
    public static FieldId New() => new(Guid.CreateVersion7());

    public static FieldId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(FieldId other) => Value.CompareTo(other.Value);

    public static bool operator <(FieldId left, FieldId right) => left.CompareTo(right) < 0;

    public static bool operator >(FieldId left, FieldId right) => left.CompareTo(right) > 0;

    public static bool operator <=(FieldId left, FieldId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(FieldId left, FieldId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}

/// <summary>The identity of a set (a release, expansion or deck of the game).</summary>
public readonly record struct SetId(Guid Value) : IComparable<SetId>
{
    public static SetId New() => new(Guid.CreateVersion7());

    public static SetId Parse(string text) => new(Guid.ParseExact(text, "N"));

    public int CompareTo(SetId other) => Value.CompareTo(other.Value);

    public static bool operator <(SetId left, SetId right) => left.CompareTo(right) < 0;

    public static bool operator >(SetId left, SetId right) => left.CompareTo(right) > 0;

    public static bool operator <=(SetId left, SetId right) => left.CompareTo(right) <= 0;

    public static bool operator >=(SetId left, SetId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString("N");
}
