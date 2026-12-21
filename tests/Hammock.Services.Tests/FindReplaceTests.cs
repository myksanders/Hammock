using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

/// <summary>Find and Replace (Phase 3 step 7).</summary>
public sealed class FindReplaceTests
{
    private readonly Sample _s = new(cards: 3);
    private readonly ProjectCommands _commands;

    public FindReplaceTests() => _commands = new ProjectCommands(_s.Document);

    private Project P => _s.Document.Current;

    private CardId[] Cards => [.. _s.CardIds];

    private IReadOnlyList<FieldId> TextFields => [_s.Name.Id, _s.Rules.Id];

    private void Set(int card, FieldDef field, string? text) =>
        _commands.SetValue(_s.CardIds[card], field.Id, text is null ? null : new TextValue(text));

    private IReadOnlyList<TextChange> Changes(FindOptions options) => FindReplace.Changes(P, Cards, TextFields, options, TestContext.Current.CancellationToken);

    [Fact]
    public void Plain_words_are_found_whatever_their_capitals_and_replaced_in_every_text_field()
    {
        Set(0, _s.Name, "Goblin Archer");
        Set(0, _s.Rules, "When a goblin enters, draw a card.");
        Set(1, _s.Rules, "Nothing to see.");

        var changes = Changes(new FindOptions("goblin", "orc"));

        Assert.Equal(
            [(_s.CardIds[0], _s.Name.Id, "orc Archer", 1), (_s.CardIds[0], _s.Rules.Id, "When a orc enters, draw a card.", 1)],
            changes.Select(c => (c.Card, c.Field, c.After, c.Matches)));
        Assert.Equal("Goblin Archer", changes[0].Before);
    }

    [Fact]
    public void Match_case_and_whole_word_narrow_what_is_found()
    {
        Set(0, _s.Rules, "Art, art and start.");

        Assert.Equal("X, X and stX.", Assert.Single(Changes(new FindOptions("art", "X"))).After);
        Assert.Equal("Art, X and stX.", Assert.Single(Changes(new FindOptions("art", "X", MatchCase: true))).After);
        Assert.Equal("X, X and start.", Assert.Single(Changes(new FindOptions("art", "X", WholeWord: true))).After);
    }

    [Fact]
    public void Plain_words_are_taken_as_typed_even_with_pattern_characters()
    {
        Set(0, _s.Rules, "Costs (2) gold. Costs 22.");

        var change = Assert.Single(Changes(new FindOptions("(2)", "$1 or $")));

        Assert.Equal("Costs $1 or $ gold. Costs 22.", change.After);
    }

    [Fact]
    public void A_pattern_reuses_what_was_found()
    {
        Set(0, _s.Rules, "Deal 3 damage, then 12 damage.");

        var change = Assert.Single(Changes(new FindOptions(@"(\d+) damage", "$1 {DMG}", UsePattern: true)));

        Assert.Equal("Deal 3 {DMG}, then 12 {DMG}.", change.After);
        Assert.Equal(2, change.Matches);
    }

    [Fact]
    public void Options_that_cant_be_used_find_nothing_and_say_why()
    {
        Set(0, _s.Rules, "Anything");

        Assert.Equal(PatternProblemKind.Empty, FindReplace.Check(new FindOptions("", "x"))!.Kind);
        Assert.Equal(PatternProblemKind.Unreadable, FindReplace.Check(new FindOptions("(a", "x", UsePattern: true))!.Kind);
        Assert.Equal(PatternProblemKind.MatchesNothing, FindReplace.Check(new FindOptions("a*", "x", UsePattern: true))!.Kind);
        Assert.Null(FindReplace.Check(new FindOptions("(a", "x"))); // plain words: brackets are just brackets
        Assert.Empty(Changes(new FindOptions("(a", "x", UsePattern: true)));
    }

    [Fact]
    public void Only_the_chosen_cards_and_text_fields_are_searched()
    {
        Set(0, _s.Rules, "Fast");
        Set(1, _s.Rules, "Fast");
        _commands.SetValue(_s.CardIds[2], _s.Keywords.Id, new MultiChoiceValue(["Fast"]));

        var changes = FindReplace.Changes(P, [_s.CardIds[1], _s.CardIds[2]], [_s.Rules.Id, _s.Keywords.Id], new FindOptions("Fast", "Quick"), TestContext.Current.CancellationToken);

        Assert.Equal(_s.CardIds[1], Assert.Single(changes).Card);
        Assert.True(FindReplace.CanSearch(_s.Rules));
        Assert.False(FindReplace.CanSearch(_s.Keywords));
    }

    [Fact]
    public void Replacing_is_one_undo_step_and_text_replaced_by_nothing_empties_the_field()
    {
        Set(0, _s.Name, "Goblin");
        Set(1, _s.Rules, "A goblin.");
        var before = P;

        _commands.ReplaceText(Changes(new FindOptions("goblin", "", WholeWord: true)));

        Assert.Null(P.Cards[_s.CardIds[0]].Get(_s.Name.Id));
        Assert.Equal(new TextValue("A ."), P.Cards[_s.CardIds[1]].Get(_s.Rules.Id));
        Assert.Equal(EditLabels.ReplaceText, _s.Document.UndoLabel);
        _s.Document.Undo();
        Assert.Equal(before, P);
    }

    [Fact]
    public void The_first_match_is_found_for_showing_it_in_context()
    {
        Assert.Equal((5, 6), FindReplace.FirstMatch("Fly, flying, fly", new FindOptions("flying", "x")));
        Assert.Null(FindReplace.FirstMatch("Nothing", new FindOptions("flying", "x")));
    }
}
