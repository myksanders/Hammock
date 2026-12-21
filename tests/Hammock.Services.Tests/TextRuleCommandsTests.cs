using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Model.Tests.Templates;
using Hammock.Services.Editing;
using Hammock.Services.Snapshots;

namespace Hammock.Services.Tests;

public sealed class TextRuleCommandsTests
{
    private readonly Sample _s = new();
    private readonly TemplateSample _t;
    private readonly TextRuleCommands _c;

    public TextRuleCommandsTests()
    {
        _t = new TemplateSample(_s);
        _t.AddTo(_s);
        _c = new TextRuleCommands(_s.Document);
    }

    private Project P => _s.Document.Current;

    private TextRule Rule(TextRuleId id) => P.FindTextRule(id)!;

    [Fact]
    public void A_rule_added_from_a_preset_takes_its_pattern_and_look_in_one_undo_step()
    {
        var id = _c.Add(" Text in brackets ", TextRulePreset.Brackets);

        var rule = Rule(id);
        Assert.Equal(("Text in brackets", CharacterStyle.ItalicText, true, false), (rule.Name, rule.Style, rule.Enabled, rule.IgnoreCase));
        Assert.Null(rule.Templates);
        Assert.Null(TextRule.Check(rule.Pattern));
        Assert.Equal(EditLabels.AddTextRule, _s.Document.UndoLabel);
        Assert.Empty(ProjectValidator.Validate(P));

        _s.Document.Undo();
        Assert.Empty(P.TextRules);
    }

    [Theory]
    [InlineData(TextRulePreset.Brackets, "Draw (then discard).", "(then discard)")]
    [InlineData(TextRulePreset.PlusMinus, "Gain +2 and −1, not x+3.", "+2|−1")]
    [InlineData(TextRulePreset.Numbers, "Deal 3 or 1.5 to A2.", "3|1.5")]
    [InlineData(TextRulePreset.Capitals, "TAP it, I said A.", "TAP")]
    public void The_presets_find_what_they_say(TextRulePreset preset, string text, string found)
    {
        var (pattern, _) = TextRuleCommands.Preset(preset);

        var matches = System.Text.RegularExpressions.Regex.Matches(text, pattern).Select(m => m.Value);

        Assert.Equal(found, string.Join('|', matches));
    }

    [Fact]
    public void A_blank_preset_starts_with_an_empty_pattern_that_says_so()
    {
        var id = _c.Add("Mine");

        Assert.Equal(PatternProblemKind.Empty, TextRule.Check(Rule(id).Pattern)!.Kind);
        Assert.Empty(ProjectValidator.Validate(P));
    }

    [Fact]
    public void A_broken_pattern_is_kept_and_explained()
    {
        var id = _c.Add("Mine");

        var problem = _c.SetPattern(id, "(oops");

        Assert.Equal(PatternProblemKind.Unreadable, problem!.Kind);
        Assert.Equal("(oops", Rule(id).Pattern);
        Assert.Null(_c.SetPattern(id, "oops"));
        Assert.Equal(EditLabels.TextRulePattern, _s.Document.UndoLabel);
    }

    [Fact]
    public void Renaming_to_blank_changes_nothing()
    {
        var id = _c.Add("Mine");

        Assert.False(_c.Rename(id, "  "));
        Assert.True(_c.Rename(id, " Yours "));
        Assert.Equal("Yours", Rule(id).Name);
    }

    [Fact]
    public void Each_setting_is_one_undoable_edit_and_repeating_one_changes_nothing()
    {
        var id = _c.Add("Mine", TextRulePreset.Numbers);
        var style = new CharacterStyle(Weight: 900, Colour: new CmykColour(0, 100, 100, 0));

        _c.SetIgnoreCase(id, true);
        _c.SetEnabled(id, false);
        _c.SetStyle(id, style);
        var label = _s.Document.UndoLabel;
        _c.SetStyle(id, style);

        Assert.Equal(EditLabels.TextRuleStyle, label);
        Assert.Equal((true, false, style), (Rule(id).IgnoreCase, Rule(id).Enabled, Rule(id).Style));
        _s.Document.Undo();
        Assert.Equal(CharacterStyle.Bold, Rule(id).Style);
        Assert.Equal(EditLabels.TextRuleEnabled, _s.Document.UndoLabel);
    }

    [Fact]
    public void A_rule_can_be_kept_to_some_templates_and_deleting_one_drops_it_from_the_list()
    {
        var id = _c.Add("Mine", TextRulePreset.Numbers);

        _c.SetTemplates(id, [_t.Template.Id, TemplateId.New()]);
        Assert.Equal([_t.Template.Id], Rule(id).Templates!.Value);

        new TemplateCommands(_s.Document).DeleteTemplate(_t.Template.Id);
        Assert.Empty(Rule(id).Templates!.Value); // on none now, not on all
        Assert.Empty(ProjectValidator.Validate(P));

        _s.Document.Undo();
        Assert.Equal([_t.Template.Id], Rule(id).Templates!.Value);
        _c.SetTemplates(id, null);
        Assert.Null(Rule(id).Templates);
    }

    [Fact]
    public void Rules_can_be_moved_and_deleted()
    {
        var first = _c.Add("First");
        var second = _c.Add("Second");

        _c.Move(second, 0);
        Assert.Equal([second, first], P.TextRules.Select(r => r.Id));
        _c.Delete(second);
        Assert.Equal([first], P.TextRules.Select(r => r.Id));
        Assert.Equal(EditLabels.DeleteTextRule, _s.Document.UndoLabel);
    }

    [Fact]
    public void Cards_are_counted_for_each_rule_that_styles_something_on_them()
    {
        // The title shows the card's name ("Card 0", "Card 1"…); made rules text, rules find in it.
        _s.Document.Edit("Rules text", t => t.UpdateTemplate(_t.Template.Id, x => x.MapParagraphs(p => p with { Style = p.Style with { RulesText = true } })));
        var low = _c.Add("Low");
        _c.SetPattern(low, "Card [01]$");
        var none = _c.Add("None");
        _c.SetPattern(none, "Spell");

        var counts = TextRuleCommands.CountCards(P, TestContext.Current.CancellationToken);

        Assert.Equal(2, counts[low]);
        Assert.Equal(0, counts[none]);
    }

    [Fact]
    public void Changing_rules_shows_in_the_snapshot_summary()
    {
        var before = P;

        _c.Add("Mine", TextRulePreset.Brackets);

        Assert.True(ChangeSummary.Between(before, P).TextRulesChanged);
        Assert.False(ChangeSummary.Between(before, P).KeywordsChanged);
    }
}
