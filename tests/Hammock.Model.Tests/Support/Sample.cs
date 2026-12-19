using System.Collections.Immutable;
using Hammock.Model.Projects;
using Hammock.Model.Units;

namespace Hammock.Model.Tests.Support;

/// <summary>An invented little game to edit in tests: one set, three fields, a few cards.</summary>
internal sealed class Sample
{
    public static readonly string[] Types = ["Attack", "Movement", "Special", "Defense"];

    public Sample(int cards = 3)
    {
        Core = CardSet.Create("Core", PhysicalSize.Cards.Poker);
        Name = FieldDef.Create("Name", FieldType.Text);
        Type = FieldDef.Create("Type", FieldType.Choice) with { Choices = [.. Types] };
        Cost = FieldDef.Create("Cost", FieldType.Number);

        var all = ImmutableSortedDictionary.CreateBuilder<CardId, Card>();
        for (var i = 0; i < cards; i++)
        {
            var card = Card.Create(Core.Id) with
            {
                Values = ImmutableDictionary<FieldId, FieldValue>.Empty
                    .Add(Name.Id, new TextValue($"Card {i}"))
                    .Add(Type.Id, new ChoiceValue(Types[i % Types.Length]))
                    .Add(Cost.Id, new NumberValue(i % 7)),
            };
            all.Add(card.Id, card);
        }

        Project = new Project("Sample game", [Name, Type, Cost], [Core], all.ToImmutable());
    }

    public CardSet Core { get; }

    public FieldDef Name { get; }

    public FieldDef Type { get; }

    public FieldDef Cost { get; }

    public Project Project { get; }

    public CardId FirstCard => Project.Cards.Keys.First();

    public CardId LastCard => Project.Cards.Keys.Last();
}
