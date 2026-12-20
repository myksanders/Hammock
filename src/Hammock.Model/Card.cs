using System.Collections.Immutable;

namespace Hammock.Model;

/// <summary>One card: its set, a value for each field that isn't empty, and its own art settings, if any.</summary>
public sealed record Card(CardId Id, SetId Set, ImmutableDictionary<FieldId, FieldValue> Values)
{
    /// <summary>The card's own art link and placement, or null when the project's art folder and pattern apply as they are.</summary>
    public CardArt? Art { get; init; }

    public static Card Create(SetId set) => new(CardId.New(), set, ImmutableDictionary<FieldId, FieldValue>.Empty);

    public FieldValue? Get(FieldId field) => Values.GetValueOrDefault(field);

    /// <summary>
    /// The same card with a field set, or cleared when <paramref name="value"/> is null, empty text or no
    /// choices. Returns this same instance when nothing changes.
    /// </summary>
    public Card With(FieldId field, FieldValue? value)
    {
        if (IsEmpty(value))
        {
            return Values.ContainsKey(field) ? this with { Values = Values.Remove(field) } : this;
        }

        return Values.TryGetValue(field, out var old) && old.Equals(value)
            ? this
            : this with { Values = Values.SetItem(field, value!) };
    }

    /// <summary>The same card with its own art settings; empty settings are none.</summary>
    public Card WithArt(CardArt? art)
    {
        var normal = art is null || art.IsEmpty ? null : art;
        return Equals(Art, normal) ? this : this with { Art = normal };
    }

    /// <summary>Content equality: same identity, set, values (the dictionary instance doesn't matter) and art.</summary>
    public bool Equals(Card? other) =>
        other is not null
        && Id == other.Id
        && Set == other.Set
        && Equals(Art, other.Art)
        && Values.Count == other.Values.Count
        && Values.All(kv => other.Values.TryGetValue(kv.Key, out var v) && kv.Value.Equals(v));

    public override int GetHashCode() => HashCode.Combine(Id, Set, Values.Count);

    private static bool IsEmpty(FieldValue? value) => value switch
    {
        null => true,
        TextValue t => t.Text.Length == 0,
        MultiChoiceValue m => m.Choices.IsEmpty,
        _ => false,
    };
}
