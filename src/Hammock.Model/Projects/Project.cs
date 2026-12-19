using System.Collections.Immutable;
using Hammock.Model.Units;

namespace Hammock.Model.Projects;

/// <summary>A field of the schema: a column in the card grid. Choices apply to choice fields.</summary>
public sealed record FieldDef(FieldId Id, string Name, FieldType Type, ImmutableList<string> Choices)
{
    public string Name { get; init; } = Name ?? throw new ArgumentNullException(nameof(Name));

    public ImmutableList<string> Choices { get; init; } = Choices ?? throw new ArgumentNullException(nameof(Choices));

    public static FieldDef Create(string name, FieldType type) => new(FieldId.New(), name, type, []);
}

/// <summary>A set of cards that are printed at one size, such as a core set or an expansion.</summary>
public sealed record CardSet(SetId Id, string Name, PhysicalSize CardSize)
{
    public string Name { get; init; } = Name ?? throw new ArgumentNullException(nameof(Name));

    public static CardSet Create(string name, PhysicalSize cardSize) => new(SetId.New(), name, cardSize);
}

/// <summary>A card: a stable ID, the set it belongs to, and its value for each field that has one.</summary>
public sealed record Card(CardId Id, SetId SetId, ImmutableDictionary<FieldId, FieldValue> Values)
{
    public ImmutableDictionary<FieldId, FieldValue> Values { get; init; } = Values ?? throw new ArgumentNullException(nameof(Values));

    public static Card Create(SetId setId) => new(CardId.New(), setId, ImmutableDictionary<FieldId, FieldValue>.Empty);

    public FieldValue? ValueOf(FieldId field) => Values.GetValueOrDefault(field);
}

/// <summary>
/// One version of a whole project, as an immutable tree. A change builds a new version that shares
/// every unchanged part with this one, so keeping past versions for undo costs little, and a version can
/// be read from any thread while editing goes on. Change a project only through
/// <see cref="Editing.Document.Edit"/>, which records what changed and makes it undoable (ADR 0008).
/// </summary>
public sealed record Project(
    string Name,
    ImmutableList<FieldDef> Fields,
    ImmutableList<CardSet> Sets,
    ImmutableSortedDictionary<CardId, Card> Cards)
{
    public string Name { get; init; } = Name ?? throw new ArgumentNullException(nameof(Name));

    /// <summary>The schema, in the order the lead arranged the fields.</summary>
    public ImmutableList<FieldDef> Fields { get; init; } = Fields ?? throw new ArgumentNullException(nameof(Fields));

    /// <summary>The sets, in the order the lead arranged them.</summary>
    public ImmutableList<CardSet> Sets { get; init; } = Sets ?? throw new ArgumentNullException(nameof(Sets));

    /// <summary>Every card of every set, by ID.</summary>
    public ImmutableSortedDictionary<CardId, Card> Cards { get; init; } = Cards ?? throw new ArgumentNullException(nameof(Cards));

    public static Project Empty(string name) => new(name, [], [], ImmutableSortedDictionary<CardId, Card>.Empty);

    public FieldDef? FindField(FieldId id) => Fields.Find(f => f.Id == id);

    public CardSet? FindSet(SetId id) => Sets.Find(s => s.Id == id);

    public Card? FindCard(CardId id) => Cards.GetValueOrDefault(id);
}
