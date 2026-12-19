using System.Globalization;
using Hammock.Model.Conversion;
using Hammock.Model.Tests.Editing;

namespace Hammock.Model.Tests.Conversion;

public sealed class FieldTypeChangeTests
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");
    private readonly Sample _s = new(cards: 6);

    [Fact]
    public void Text_that_holds_numbers_becomes_numbers_and_the_rest_is_kept_as_placeholders()
    {
        var cards = Values(_s.Rules.Id, new TextValue("3"), new TextValue("-1.5"), new TextValue("(x)"), new TextValue("lots"));

        var plan = FieldTypeChange.Plan(_s.Document.Current, _s.Rules.Id, FieldType.Number, English, YesNoWords.English);

        Assert.Equal(new NumberValue(3), plan.Values[cards[0]]);
        Assert.Equal(new NumberValue(-1.5m), plan.Values[cards[1]]);
        Assert.Equal(new PlaceholderValue("(x)"), plan.Values[cards[2]]);
        Assert.Equal(new PlaceholderValue("lots"), plan.Values[cards[3]]);
        Assert.Equal([cards[2], cards[3]], plan.Altered.Order());
        Assert.Empty(plan.Lost);
    }

    [Fact]
    public void Numbers_are_read_in_the_persons_language()
    {
        var cards = Values(_s.Rules.Id, new TextValue("2,5"));

        var plan = FieldTypeChange.Plan(_s.Document.Current, _s.Rules.Id, FieldType.Number, German, YesNoWords.English);

        Assert.Equal(new NumberValue(2.5m), plan.Values[cards[0]]);
    }

    [Fact]
    public void Text_becomes_a_choice_field_with_the_values_used_as_its_choices()
    {
        Values(_s.Rules.Id, new TextValue("Unit"), new TextValue("Spell"), new TextValue("Unit"));

        var plan = FieldTypeChange.Plan(_s.Document.Current, _s.Rules.Id, FieldType.Choice, English, YesNoWords.English);

        Assert.Equal(["Spell", "Unit"], plan.After.Choices.Order());
        Assert.Empty(plan.Altered);
    }

    [Fact]
    public void Spellings_that_differ_only_in_case_become_one_choice_the_most_used()
    {
        var cards = Values(_s.Rules.Id, new TextValue("Unit"), new TextValue("unit"), new TextValue("Unit"));

        var plan = FieldTypeChange.Plan(_s.Document.Current, _s.Rules.Id, FieldType.Choice, English, YesNoWords.English);

        Assert.Equal(["Unit"], plan.After.Choices);
        Assert.Equal(new ChoiceValue("Unit"), plan.Values[cards[1]]);
        Assert.Equal([cards[1]], plan.Altered);
    }

    [Fact]
    public void Look_alike_spellings_are_offered_for_merging_and_merged_only_when_accepted()
    {
        var cards = Values(_s.Rules.Id, new TextValue("Creature"), new TextValue("Creature"), new TextValue("Creatrue"), new TextValue("Spell."));
        Values(_s.Rules.Id, cards.Length, new TextValue("Spell"));

        var plan = FieldTypeChange.Plan(_s.Document.Current, _s.Rules.Id, FieldType.Choice, English, YesNoWords.English);

        Assert.Equal(2, plan.Suggestions.Count);
        var creature = Assert.Single(plan.Suggestions, m => m.Into == "Creature");
        Assert.Equal(["Creatrue"], creature.From);
        Assert.Equal(4, plan.After.Choices.Count);

        var merged = plan.WithMerges([creature]);

        Assert.Equal(new ChoiceValue("Creature"), merged.Values[cards[2]]);
        Assert.Equal(3, merged.After.Choices.Count);
        Assert.Single(merged.Suggestions);
        Assert.Contains(cards[2], merged.Altered);
    }

    [Fact]
    public void Text_becomes_several_choices_split_at_commas_semicolons_and_line_breaks()
    {
        var cards = Values(_s.Rules.Id, new TextValue("Fast, Flying;Guard\nFast"));

        var plan = FieldTypeChange.Plan(_s.Document.Current, _s.Rules.Id, FieldType.MultiChoice, English, YesNoWords.English);

        Assert.Equal(new MultiChoiceValue(["Fast", "Flying", "Guard"]), plan.Values[cards[0]]);
    }

    [Fact]
    public void Several_choices_becoming_one_keep_the_combination_as_a_choice()
    {
        var cards = Values(_s.Keywords.Id, new MultiChoiceValue(["Fast", "Guard"]), new MultiChoiceValue(["Flying"]));

        var plan = FieldTypeChange.Plan(_s.Document.Current, _s.Keywords.Id, FieldType.Choice, English, YesNoWords.English);

        Assert.Equal(new ChoiceValue("Fast, Guard"), plan.Values[cards[0]]);
        Assert.Equal(new ChoiceValue("Flying"), plan.Values[cards[1]]);
        Assert.Contains("Fast, Guard", plan.After.Choices);
        Assert.Equal([cards[0]], plan.Altered);
    }

    [Fact]
    public void Multi_line_text_becoming_single_line_joins_the_lines()
    {
        var cards = Values(_s.Rules.Id, new TextValue("Draw a card.\nThen discard."));

        var plan = FieldTypeChange.Plan(_s.Document.Current, _s.Rules.Id, FieldType.Text, English, YesNoWords.English);

        Assert.Equal(new TextValue("Draw a card. Then discard."), plan.Values[cards[0]]);
        Assert.Equal([cards[0]], plan.Altered);
    }

    [Fact]
    public void Yes_no_reads_common_spellings_and_reports_what_it_cannot_read()
    {
        var cards = Values(_s.Rules.Id, new TextValue("yes"), new TextValue("x"), new TextValue("FALSE"), new TextValue("Ja"), new TextValue("maybe"));

        var plan = FieldTypeChange.Plan(_s.Document.Current, _s.Rules.Id, FieldType.YesNo, English, new YesNoWords("Ja", "Nein"));

        Assert.Equal(new YesNoValue(true), plan.Values[cards[0]]);
        Assert.Equal(new YesNoValue(true), plan.Values[cards[1]]);
        Assert.Equal(new YesNoValue(false), plan.Values[cards[2]]);
        Assert.Equal(new YesNoValue(true), plan.Values[cards[3]]);
        Assert.Null(plan.Values[cards[4]]);
        Assert.Equal([cards[4]], plan.Lost);
    }

    [Fact]
    public void Applying_a_type_change_is_one_undo_step_that_brings_every_value_back()
    {
        Values(_s.Rules.Id, new TextValue("3"), new TextValue("maybe"));
        var before = _s.Document.Current;
        var plan = FieldTypeChange.Plan(before, _s.Rules.Id, FieldType.YesNo, English, YesNoWords.English);

        _s.Document.Edit("Change type", plan.Apply);

        Assert.Equal(FieldType.YesNo, _s.Document.Current.Schema.Find(_s.Rules.Id)!.Type);
        _s.Document.Undo();
        Assert.Same(before, _s.Document.Current);
    }

    [Fact]
    public void Every_type_converts_to_every_other_and_the_result_follows_the_rules()
    {
        var types = Enum.GetValues<FieldType>();
        foreach (var from in types)
        {
            foreach (var to in types.Where(t => t != from))
            {
                var s = new Sample(cards: 3);
                var field = s.Document.Current.Schema.Fields.First(f => f.Type == from);
                s.Document.Edit("Fill", t =>
                {
                    foreach (var id in s.CardIds)
                    {
                        t.SetValue(id, field.Id, SampleValue(field));
                    }
                });

                var plan = FieldTypeChange.Plan(s.Document.Current, field.Id, to, English, YesNoWords.English);
                s.Document.Edit("Convert", plan.Apply); // throws if the result broke a rule
                Assert.Equal(to, s.Document.Current.Schema.Find(field.Id)!.Type);
            }
        }
    }

    private static FieldValue SampleValue(FieldDef field) => field.Type switch
    {
        FieldType.Text => new TextValue("Goblin"),
        FieldType.MultilineText => new TextValue("Two\nlines"),
        FieldType.Number => new NumberValue(2),
        FieldType.Choice => new ChoiceValue(field.Choices[0]),
        FieldType.MultiChoice => new MultiChoiceValue([field.Choices[0], field.Choices[1]]),
        FieldType.YesNo => new YesNoValue(true),
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
    };

    // Puts the values on the first cards (in ID order) and returns those cards' IDs.
    private CardId[] Values(FieldId field, params FieldValue[] values) => Values(field, 0, values);

    private CardId[] Values(FieldId field, int offset, params FieldValue[] values)
    {
        var ids = _s.CardIds.Skip(offset).Take(values.Length).ToArray();
        _s.Document.Edit("Fill", t =>
        {
            for (var i = 0; i < ids.Length; i++)
            {
                t.SetValue(ids[i], field, values[i]);
            }
        });
        return ids;
    }
}
