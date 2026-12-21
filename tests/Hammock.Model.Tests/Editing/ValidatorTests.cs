using System.Collections.Immutable;
using Hammock.Model.Editing;

namespace Hammock.Model.Tests.Editing;

public sealed class ValidatorTests
{
    private readonly Sample _s = new();

    private Project Valid => _s.Document.Current;

    private Card FirstCard => Valid.Cards.Values.First();

    [Fact]
    public void The_sample_project_follows_every_rule() => Assert.Empty(ProjectValidator.Validate(Valid));

    [Theory]
    [InlineData("")]
    [InlineData(" Padded")]
    [InlineData("{Braced}")]
    [InlineData("Two\nlines")]
    public void A_keyword_must_be_written_as_words_on_one_line_without_braces(string word)
    {
        var keyword = Model.Templates.Keyword.Create("Flying");

        Assert.NotEmpty(ProjectValidator.Validate(Valid with { Keywords = [keyword with { Name = word }] }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { Keywords = [keyword with { Spellings = [word] }] }));
    }

    [Fact]
    public void Two_keywords_cannot_be_written_the_same_even_in_different_case()
    {
        var flying = Model.Templates.Keyword.Create("Flying") with { Spellings = ["flies"] };

        Assert.Empty(ProjectValidator.Validate(Valid with { Keywords = [flying, Model.Templates.Keyword.Create("Reach")] }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { Keywords = [flying, Model.Templates.Keyword.Create("FLIES")] }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { Keywords = [flying with { Spellings = ["FLYING"] }] }));
    }

    [Fact]
    public void Keyword_and_reminder_styles_must_use_swatches_that_exist_and_sensible_weights()
    {
        var missing = new Model.Templates.SwatchColour(SwatchId.New());

        Assert.NotEmpty(ProjectValidator.Validate(Valid with { Keywords = [Model.Templates.Keyword.Create("Flying") with { Style = new(Colour: missing) }] }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { ReminderStyle = new(Colour: missing) }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { ReminderStyle = new(Weight: 0) }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { ReminderStyle = new(FontFamily: " ") }));
    }

    [Fact]
    public void A_text_rule_needs_a_name_templates_that_exist_and_a_sound_style_but_may_have_a_broken_pattern()
    {
        var rule = Model.Templates.TextRule.Create("Brackets", "(unclosed", Model.Templates.CharacterStyle.ItalicText);

        Assert.Empty(ProjectValidator.Validate(Valid with { TextRules = [rule] }));
        Assert.Empty(ProjectValidator.Validate(Valid with { TextRules = [rule with { Templates = [] }] }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { TextRules = [rule with { Name = " " }] }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { TextRules = [rule with { Templates = [TemplateId.New()] }] }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { TextRules = [rule with { Style = new(Weight: 1001) }] }));
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { TextRules = [rule, rule] }));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" Padded")]
    public void Names_must_be_present_and_trimmed(string name)
    {
        Assert.NotEmpty(ProjectValidator.Validate(Valid with { Name = name }));
        Assert.NotEmpty(ProjectValidator.Validate(WithField(_s.Name with { Name = name })));
    }

    [Fact]
    public void Two_fields_cannot_share_a_name_even_in_different_case()
    {
        var copy = FieldDef.Create("COST", FieldType.Number);

        Assert.Single(ProjectValidator.Validate(Valid with { Schema = new Schema(Valid.Schema.Fields.Add(copy)) }));
    }

    [Fact]
    public void Only_choice_fields_have_choices_and_without_repeats()
    {
        Assert.NotEmpty(ProjectValidator.Validate(WithField(_s.Rules with { Choices = ["A"] })));
        Assert.NotEmpty(ProjectValidator.Validate(WithField(_s.Keywords with { Choices = ["Fast", "fast"] })));
    }

    [Fact]
    public void Two_sets_cannot_share_a_name()
    {
        Assert.Single(ProjectValidator.Validate(Valid with { Sets = Valid.Sets.Add(CardSet.Create("core set")) }));
    }

    [Fact]
    public void A_card_must_be_in_a_set_that_exists()
    {
        Assert.Single(ProjectValidator.Validate(WithCard(FirstCard with { Set = SetId.New() })));
    }

    [Fact]
    public void A_card_cannot_hold_a_value_for_a_field_that_does_not_exist()
    {
        Assert.Single(ProjectValidator.Validate(WithCard(FirstCard.With(FieldId.New(), new TextValue("x")))));
    }

    [Fact]
    public void Number_fields_take_numbers_and_placeholders()
    {
        Assert.Empty(ProjectValidator.Validate(WithCard(FirstCard.With(_s.Cost.Id, new PlaceholderValue("(x)")))));
        Assert.Single(ProjectValidator.Validate(WithCard(FirstCard.With(_s.Cost.Id, new PlaceholderValue(" ")))));
        Assert.Single(ProjectValidator.Validate(WithCard(FirstCard.With(_s.Cost.Id, new TextValue("3")))));
    }

    [Fact]
    public void Single_line_text_cannot_contain_line_breaks_but_multi_line_text_can()
    {
        Assert.Single(ProjectValidator.Validate(WithCard(FirstCard.With(_s.Name.Id, new TextValue("Two\nlines")))));
        Assert.Empty(ProjectValidator.Validate(WithCard(FirstCard.With(_s.Rules.Id, new TextValue("Two\nlines")))));
    }

    [Fact]
    public void Empty_text_is_stored_as_no_value()
    {
        var card = FirstCard.With(_s.Name.Id, new TextValue(""));

        Assert.Null(card.Get(_s.Name.Id));

        var forced = FirstCard with { Values = FirstCard.Values.SetItem(_s.Rules.Id, new TextValue("")) };
        Assert.Single(ProjectValidator.Validate(WithCard(forced)));
    }

    [Fact]
    public void Choices_must_come_from_the_field_and_match_exactly()
    {
        Assert.Single(ProjectValidator.Validate(WithCard(FirstCard.With(_s.Type.Id, new ChoiceValue("unit")))));
        Assert.Single(ProjectValidator.Validate(WithCard(FirstCard.With(_s.Keywords.Id, new MultiChoiceValue(["Fast", "Swim"])))));
        Assert.Single(ProjectValidator.Validate(WithCard(FirstCard.With(_s.Keywords.Id, new MultiChoiceValue(["Fast", "Fast"])))));
        Assert.Empty(ProjectValidator.Validate(WithCard(FirstCard.With(_s.Keywords.Id, new MultiChoiceValue(["Guard", "Fast"])))));
    }

    [Fact]
    public void Every_broken_rule_is_listed()
    {
        var broken = WithCard(FirstCard.With(_s.Type.Id, new ChoiceValue("Nope")).With(_s.Rare.Id, new NumberValue(1))) with { Name = "" };

        Assert.Equal(3, ProjectValidator.Validate(broken).Count);
    }

    [Fact]
    public void Values_and_cards_compare_by_content()
    {
        Assert.Equal(new MultiChoiceValue(["Fast", "Guard"]), new MultiChoiceValue(ImmutableList.Create("Fast", "Guard")));
        Assert.NotEqual(new MultiChoiceValue(["Fast", "Guard"]), new MultiChoiceValue(["Guard", "Fast"]));

        var card = FirstCard;
        var rebuilt = card with { Values = ImmutableDictionary.CreateRange(card.Values) };
        Assert.Equal(card, rebuilt);
        Assert.Same(card, card.With(_s.Rare.Id, null));
    }

    private Project WithField(FieldDef field) =>
        Valid with { Schema = new Schema(Valid.Schema.Fields.SetItem(Valid.Schema.IndexOf(field.Id), field)) };

    private Project WithCard(Card card) => Valid with { Cards = Valid.Cards.SetItem(card.Id, card) };
}
