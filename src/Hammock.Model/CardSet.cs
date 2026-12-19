using Hammock.Model.Units;

namespace Hammock.Model;

/// <summary>A named group of cards, such as a release or expansion, with the size its cards are printed at.</summary>
public sealed record CardSet(SetId Id, string Name, PhysicalSize CardSize)
{
    public static CardSet Create(string name, PhysicalSize? cardSize = null) => new(SetId.New(), name, cardSize ?? PhysicalSize.Cards.Poker);
}
