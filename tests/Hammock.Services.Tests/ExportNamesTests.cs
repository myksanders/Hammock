using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Services.Export;

namespace Hammock.Services.Tests;

public sealed class ExportNamesTests
{
    private readonly Sample _s = new(cards: 3);

    private List<Card> Cards => [.. _s.Document.Current.Cards.Values];

    [Fact]
    public void Cards_are_named_from_their_fields()
    {
        var names = ExportNames.For(Cards, [new FieldText(_s.Name.Id), new LiteralText(" – "), new FieldText(_s.Type.Id)], ValueFormatters.Plain, ".png");

        Assert.Equal(Cards.Select(c => $"{((TextValue)c.Get(_s.Name.Id)!).Text} – {((ChoiceValue)c.Get(_s.Type.Id)!).Choice}.png"), names);
    }

    [Fact]
    public void Names_that_clash_get_a_number_and_empty_ones_their_place()
    {
        var names = ExportNames.For(Cards, [new FieldText(_s.Type.Id)], ValueFormatters.Plain, ".png");
        var unnamed = ExportNames.For(Cards, [new FieldText(_s.Rules.Id)], ValueFormatters.Plain, ".png");

        Assert.Equal(3, names.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Contains("Unit (2).png", names);
        Assert.Equal(["001.png", "002.png", "003.png"], unnamed);
    }

    [Theory]
    [InlineData("Fire/Ice: \"Big\"?", "Fire_Ice_ _Big__")]
    [InlineData("Dragon...", "Dragon")]
    [InlineData("con", "con_")]
    [InlineData("  ", "")]
    public void Names_are_made_safe_on_every_system(string name, string safe) => Assert.Equal(safe, ExportNames.Safe(name));
}
