using System.Collections.Immutable;

namespace Hammock.Model;

/// <summary>
/// One game, as one immutable value. Every change produces a new <see cref="Project"/> that shares all
/// unchanged parts with the previous one, which makes keeping every version (for undo) cheap and lets other
/// threads read a version without locks. Change it only through <see cref="Editing.Document"/>.
/// </summary>
public sealed record Project(
    string Name,
    Schema Schema,
    ImmutableList<CardSet> Sets,
    ImmutableSortedDictionary<CardId, Card> Cards)
{
    /// <summary>A new, empty project with one set.</summary>
    public static Project Create(string name, string firstSetName) =>
        new(name, Schema.Empty, [CardSet.Create(firstSetName)], ImmutableSortedDictionary<CardId, Card>.Empty);

    public CardSet? FindSet(SetId id) => Sets.Find(s => s.Id == id);

    public IEnumerable<Card> CardsIn(SetId set) => Cards.Values.Where(c => c.Set == set);
}
