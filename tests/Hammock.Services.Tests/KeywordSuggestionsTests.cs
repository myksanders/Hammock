using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Tests.Editing;
using Hammock.Services.Editing;

namespace Hammock.Services.Tests;

/// <summary>Keywords suggested from the words the cards already use (ADR 0050).</summary>
public sealed class KeywordSuggestionsTests
{
    private readonly Sample _s = new(5);

    // The suggestions for a game whose cards say these things.
    private IReadOnlyList<KeywordSuggestion> For(params string[] rules)
    {
        for (var i = 0; i < _s.CardIds.Length; i++)
        {
            var text = i < rules.Length ? new TextValue(rules[i]) : null;
            var card = _s.CardIds[i];
            _s.Document.Edit("Test", t => t.SetValue(card, _s.Rules.Id, text));
        }

        return KeywordSuggestions.For(_s.Document.Current);
    }

    [Theory]
    [InlineData("Haste (This can attack at once.)", "Haste")]
    [InlineData("First strike (It deals its damage first.)", "First strike")]
    [InlineData("Your units gain Haste (They can attack at once.)", "Haste")]
    [InlineData("**Armour 2** (Damage to this is 2 less.)", "Armour")]
    [InlineData("Draw a card.\nHaste (This can attack at once.)", "Haste")]
    public void A_word_explained_in_brackets_is_suggested_with_its_reminder(string rules, string word)
    {
        var suggestion = Assert.Single(For(rules));
        Assert.Equal((word, KeywordClue.Explained, 1), (suggestion.Word, suggestion.Clue, suggestion.Cards));
        Assert.EndsWith(".", suggestion.Reminder, StringComparison.Ordinal);
        Assert.DoesNotContain("(", suggestion.Reminder, StringComparison.Ordinal);
    }

    [Fact]
    public void A_verb_before_the_keyword_isnt_part_of_it()
    {
        var found = For("Gain Haste (This can attack at once.)", "If it has Haste, draw a card.");
        Assert.Equal(("Haste", 2), (Assert.Single(found).Word, found[0].Cards));
    }

    [Fact]
    public void Choices_of_a_list_field_are_suggested_once_the_text_uses_them()
    {
        // Fast, Flying and Guard are choices of the sample's Keywords field.
        var found = For("Deal 2 damage to a unit with flying.");
        Assert.Equal(new KeywordSuggestion("Flying", "", 1, KeywordClue.Listed), Assert.Single(found));
    }

    [Fact]
    public void Words_in_bold_on_a_line_of_their_own_or_capitalised_need_two_cards()
    {
        Assert.Empty(For("Draw a card, then Scry.", "**Rally** your units.", "Taunt, Ward"));
        var found = For("Draw a card, then Scry.", "You may Scry twice.\nTaunt, Ward", "**Rally** your units.\nTaunt", "Last words: **Rally** and draw.", "Last words: die.\nWard");
        Assert.Equal(
            [("Rally", KeywordClue.Bold), ("Last words", KeywordClue.OnItsOwn), ("Taunt", KeywordClue.OnItsOwn), ("Ward", KeywordClue.OnItsOwn), ("Scry", KeywordClue.Capital)],
            found.Select(f => (f.Word, f.Clue)));
    }

    [Fact]
    public void Card_names_kinds_of_card_and_the_starts_of_sentences_are_not_keywords()
    {
        Assert.Empty(For(
            "Draw a card. Discard a card.", "Draw two cards. Discard one.",
            "Search for Card 3 and a Spell.", "Return Card 3 or a Spell.", "Destroy it (if you can)."));
    }

    [Fact]
    public void Words_the_glossary_has_and_dismissed_ones_are_left_out()
    {
        var commands = new KeywordCommands(_s.Document);
        var rules = new[] { "Haste (This can attack at once.)\nWard (It can't be a target.)" };
        Assert.Equal(["Haste", "Ward"], For(rules).Select(f => f.Word));

        Assert.Equal(["Ward"], KeywordSuggestions.For(_s.Document.Current, ["haste"]).Select(f => f.Word));

        var ids = commands.Add(KeywordSuggestions.For(_s.Document.Current));
        Assert.Equal(2, ids.Count);
        var haste = _s.Document.Current.FindKeyword(ids[0])!;
        Assert.Equal(("Haste", "This can attack at once.", CharacterStyle.Bold), (haste.Name, haste.Reminder, haste.Style));
        Assert.Empty(KeywordSuggestions.For(_s.Document.Current));

        _s.Document.Undo(); // all of them in one step
        Assert.Empty(_s.Document.Current.Keywords);
    }

    [Fact]
    public void A_big_game_is_read_quickly()
    {
        var sample = new Sample(1000);
        sample.Document.Edit("Test", t =>
        {
            foreach (var (card, i) in sample.CardIds.Select((c, i) => (c, i)))
            {
                t.SetValue(card, sample.Rules.Id, new TextValue($"Flying, Guard\nWhen this enters, Scry {i % 4}. **Rally**: your units gain Haste (They can attack at once.) until the end of turn."));
            }
        });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var found = KeywordSuggestions.For(sample.Document.Current);
        Assert.Contains(found, f => f is { Word: "Haste", Cards: 1000 });
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(3), $"{clock.Elapsed}");
        TestContext.Current.SendDiagnosticMessage($"suggestions: {clock.ElapsedMilliseconds} ms");
    }
}
