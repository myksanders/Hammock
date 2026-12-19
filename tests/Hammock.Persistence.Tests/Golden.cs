using System.Collections.Immutable;
using Hammock.Model;
using Hammock.Model.Units;

namespace Hammock.Persistence.Tests;

/// <summary>
/// A project with fixed IDs and every kind of value, saved once in TestData/format-v1. If a code change makes
/// Hammock write these files differently, a test fails: changing the format needs a new format version and
/// a migration, never a silent change.
/// </summary>
internal static class Golden
{
    public static readonly FieldDef Name = new(new FieldId(Id(1)), "Name", FieldType.Text, []);
    public static readonly FieldDef Cost = new(new FieldId(Id(2)), "Cost", FieldType.Number, []);
    public static readonly FieldDef Type = new(new FieldId(Id(3)), "Type", FieldType.Choice, ["Unit", "Spell"]);
    public static readonly FieldDef Keywords = new(new FieldId(Id(4)), "Keywords", FieldType.MultiChoice, ["Fast", "Flying", "Guard"]);
    public static readonly FieldDef Rules = new(new FieldId(Id(5)), "Rules", FieldType.MultilineText, []);
    public static readonly FieldDef Rare = new(new FieldId(Id(6)), "Rare", FieldType.YesNo, []);

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "TestData", "format-v1");

    public static Project Project()
    {
        var core = new CardSet(new SetId(Id(10)), "Core set", PhysicalSize.Cards.Poker);
        var mini = new CardSet(new SetId(Id(11)), "Été — mini", new PhysicalSize(Length.Millimetre(44), Length.Millimetre(67.5m)));
        var goblin = new Card(new CardId(Id(20)), core.Id, ImmutableDictionary<FieldId, FieldValue>.Empty)
            .With(Name.Id, new TextValue("Goblin \"Grin\" Ragà"))
            .With(Cost.Id, new NumberValue(1.50m))
            .With(Type.Id, new ChoiceValue("Unit"))
            .With(Keywords.Id, new MultiChoiceValue(["Guard", "Fast"]))
            .With(Rules.Id, new TextValue("When this enters, draw a card.\nFlavour: 🗡️ sharp."))
            .With(Rare.Id, new YesNoValue(false));
        var fireball = new Card(new CardId(Id(21)), mini.Id, ImmutableDictionary<FieldId, FieldValue>.Empty)
            .With(Name.Id, new TextValue("Fireball"))
            .With(Cost.Id, new PlaceholderValue("(x)"))
            .With(Type.Id, new ChoiceValue("Spell"))
            .With(Rare.Id, new YesNoValue(true));
        var empty = new Card(new CardId(Id(22)), core.Id, ImmutableDictionary<FieldId, FieldValue>.Empty).With(Cost.Id, new NumberValue(-0.25m));
        return new Project(
            "Golden game",
            new Schema([Name, Cost, Type, Keywords, Rules, Rare]),
            [core, mini],
            new[] { goblin, fireball, empty }.ToImmutableSortedDictionary(c => c.Id, c => c));
    }

    private static Guid Id(int n) => Guid.Parse($"01900000-0000-7000-8000-{n:000000000000}");
}
