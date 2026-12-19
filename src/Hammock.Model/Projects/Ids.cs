namespace Hammock.Model.Projects;

// Stable identities. A card, field or set keeps its ID for life, through renames and moves, so
// renaming a field keeps its data and a card file keeps its name. IDs are time-ordered (UUID v7), so
// sorting by ID lists things roughly in the order they were created. They are never shown in the UI.

/// <summary>Identifies a card for its whole life.</summary>
public readonly record struct CardId(Guid Value) : IComparable<CardId>
{
    public static CardId New() => new(TimeOrderedId.Next());

    public int CompareTo(CardId other) => Value.CompareTo(other.Value);

    public static bool operator <(CardId left, CardId right) => left.CompareTo(right) < 0;

    public static bool operator <=(CardId left, CardId right) => left.CompareTo(right) <= 0;

    public static bool operator >(CardId left, CardId right) => left.CompareTo(right) > 0;

    public static bool operator >=(CardId left, CardId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString();
}

/// <summary>Identifies a field of the schema; its name can change, its ID never does.</summary>
public readonly record struct FieldId(Guid Value) : IComparable<FieldId>
{
    public static FieldId New() => new(TimeOrderedId.Next());

    public int CompareTo(FieldId other) => Value.CompareTo(other.Value);

    public static bool operator <(FieldId left, FieldId right) => left.CompareTo(right) < 0;

    public static bool operator <=(FieldId left, FieldId right) => left.CompareTo(right) <= 0;

    public static bool operator >(FieldId left, FieldId right) => left.CompareTo(right) > 0;

    public static bool operator >=(FieldId left, FieldId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString();
}

/// <summary>Identifies a set of cards.</summary>
public readonly record struct SetId(Guid Value) : IComparable<SetId>
{
    public static SetId New() => new(TimeOrderedId.Next());

    public int CompareTo(SetId other) => Value.CompareTo(other.Value);

    public static bool operator <(SetId left, SetId right) => left.CompareTo(right) < 0;

    public static bool operator <=(SetId left, SetId right) => left.CompareTo(right) <= 0;

    public static bool operator >(SetId left, SetId right) => left.CompareTo(right) > 0;

    public static bool operator >=(SetId left, SetId right) => left.CompareTo(right) >= 0;

    public override string ToString() => Value.ToString();
}
