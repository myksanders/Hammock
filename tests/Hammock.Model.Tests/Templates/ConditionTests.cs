using Hammock.Model.Templates;

namespace Hammock.Model.Tests.Templates;

public sealed class ConditionTests
{
    private static readonly FieldId Field = FieldId.New();

    private static Card CardWith(FieldValue? value) => Card.Create(SetId.New()).With(Field, value);

    private static bool Matches(FieldValue? value, Test test, params FieldValue[] values) =>
        new Clause(Field, test, [.. values]).Matches(CardWith(value));

    [Fact]
    public void Is_compares_text_ignoring_capitals_and_other_values_exactly()
    {
        Assert.True(Matches(new TextValue("Goblin"), Test.Is, new TextValue("goblin")));
        Assert.True(Matches(new ChoiceValue("Unit"), Test.Is, new ChoiceValue("Unit")));
        Assert.False(Matches(new NumberValue(3), Test.Is, new NumberValue(4)));
        Assert.False(Matches(null, Test.Is, new TextValue("x")));
    }

    [Fact]
    public void Is_not_holds_for_other_values_and_for_empty_fields()
    {
        Assert.True(Matches(new ChoiceValue("Spell"), Test.IsNot, new ChoiceValue("Unit")));
        Assert.True(Matches(null, Test.IsNot, new ChoiceValue("Unit")));
        Assert.False(Matches(new ChoiceValue("Unit"), Test.IsNot, new ChoiceValue("Unit")));
    }

    [Fact]
    public void Is_one_of_holds_for_any_listed_value()
    {
        Assert.True(Matches(new ChoiceValue("Spell"), Test.IsOneOf, new ChoiceValue("Unit"), new ChoiceValue("Spell")));
        Assert.False(Matches(new ChoiceValue("Relic"), Test.IsOneOf, new ChoiceValue("Unit"), new ChoiceValue("Spell")));
        Assert.False(Matches(null, Test.IsOneOf, new ChoiceValue("Unit")));
    }

    [Fact]
    public void Contains_finds_words_in_text_and_a_choice_in_a_multi_choice()
    {
        Assert.True(Matches(new TextValue("Deal 3 damage"), Test.Contains, new TextValue("DAMAGE")));
        Assert.True(Matches(new MultiChoiceValue(["Fast", "Guard"]), Test.Contains, new ChoiceValue("Guard")));
        Assert.False(Matches(new MultiChoiceValue(["Fast"]), Test.Contains, new ChoiceValue("Guard")));
        Assert.False(Matches(null, Test.Contains, new TextValue("x")));
    }

    [Fact]
    public void Empty_tests_look_only_at_whether_there_is_a_value()
    {
        Assert.True(Matches(null, Test.IsEmpty));
        Assert.False(Matches(new NumberValue(0), Test.IsEmpty));
        Assert.True(Matches(new NumberValue(0), Test.IsNotEmpty));
        Assert.False(Matches(null, Test.IsNotEmpty));
    }

    [Theory]
    [InlineData(Test.LessThan, 2, true)]
    [InlineData(Test.LessThan, 3, false)]
    [InlineData(Test.LessOrEqual, 3, true)]
    [InlineData(Test.LessOrEqual, 4, false)]
    [InlineData(Test.GreaterThan, 4, true)]
    [InlineData(Test.GreaterThan, 3, false)]
    [InlineData(Test.GreaterOrEqual, 3, true)]
    [InlineData(Test.GreaterOrEqual, 2, false)]
    public void Number_comparisons_compare_the_cards_value_with_the_given_one(Test test, int cost, bool expected) =>
        Assert.Equal(expected, Matches(new NumberValue(cost), test, new NumberValue(3)));

    [Theory]
    [InlineData(Test.LessThan)]
    [InlineData(Test.LessOrEqual)]
    [InlineData(Test.GreaterThan)]
    [InlineData(Test.GreaterOrEqual)]
    public void Placeholders_and_empty_fields_never_match_a_number_comparison(Test test)
    {
        Assert.False(Matches(new PlaceholderValue("(x)"), test, new NumberValue(3)));
        Assert.False(Matches(null, test, new NumberValue(3)));
    }

    [Fact]
    public void A_condition_needs_every_clause_and_always_holds_with_none()
    {
        var other = FieldId.New();
        var card = CardWith(new ChoiceValue("Unit")).With(other, new NumberValue(5));
        var both = Condition.Where(Clause.Is(Field, new ChoiceValue("Unit")), new Clause(other, Test.GreaterThan, [new NumberValue(3)]));
        var oneFails = Condition.Where(Clause.Is(Field, new ChoiceValue("Unit")), Clause.IsEmpty(other));

        Assert.True(both.Matches(card));
        Assert.False(oneFails.Matches(card));
        Assert.True(Condition.Always.Matches(card));
        Assert.Equal([Field, other], both.Fields);
    }

    [Fact]
    public void A_set_uses_the_first_template_rule_that_matches_and_otherwise_its_own_template()
    {
        var (unit, spell, fast) = (TemplateId.New(), TemplateId.New(), TemplateId.New());
        var set = CardSet.Create("Core") with
        {
            Template = unit,
            TemplateRules =
            [
                new TemplateRule(Condition.Where(Clause.Is(Field, new ChoiceValue("Spell"))), spell),
                new TemplateRule(Condition.Where(Clause.IsEmpty(Field)), fast),
                new TemplateRule(Condition.Always, unit),
            ],
        };

        Assert.Equal(spell, set.TemplateFor(CardWith(new ChoiceValue("Spell"))));
        Assert.Equal(fast, set.TemplateFor(CardWith(null)));
        Assert.Equal(unit, set.TemplateFor(CardWith(new ChoiceValue("Unit"))));
        Assert.Null(CardSet.Create("Bare").TemplateFor(CardWith(null)));
        Assert.Equal([unit, spell, fast], set.Templates.Distinct());
    }
}
