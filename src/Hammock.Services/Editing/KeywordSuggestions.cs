using System.Text.RegularExpressions;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Editing;

/// <summary>What in the card data makes a word look like a keyword, strongest first.</summary>
public enum KeywordClue
{
    /// <summary>A card explains it in brackets: "Flying (It can't be blocked.)".</summary>
    Explained,

    /// <summary>It is a choice of a field that holds several, such as Keywords or Tags, and card text uses it.</summary>
    Listed,

    /// <summary>Cards set it in bold.</summary>
    Bold,

    /// <summary>Cards give it a line of its own, or start one with it: "Flying, Guard" or "Last words: draw a card".</summary>
    OnItsOwn,

    /// <summary>Cards write it with a capital in the middle of a sentence.</summary>
    Capital,
}

/// <summary>A word the cards use as if it were a keyword, which the glossary doesn't have yet.</summary>
/// <param name="Word">As the cards write it.</param>
/// <param name="Reminder">What a card says about it in brackets; empty when none does.</param>
/// <param name="Cards">How many cards use it.</param>
/// <param name="Clue">What gave it away.</param>
public sealed record KeywordSuggestion(string Word, string Reminder, int Cards, KeywordClue Clue);

/// <summary>
/// Finds the words a game's cards already use as keywords (ADR 0050), so its glossary can be filled in with a click
/// instead of typed. Guesses only from the card data itself: nothing is looked up, and nothing changes until one is added.
/// </summary>
public static partial class KeywordSuggestions
{
    private const int LongestPhrase = 3;

    // One card can write anything; a word two cards share is a rule of the game. A reminder or a list says so by itself.
    private const int FewestCards = 2;

    // Stands for a symbol: no word, and no space either.
    private const char NotAWord = '\uFFFC';

    /// <summary>The suggestions for <paramref name="project"/>, best first, without <paramref name="dismissed"/> words.</summary>
    public static IReadOnlyList<KeywordSuggestion> For(Project project, IEnumerable<string>? dismissed = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        var texts = Texts(project);
        var names = Names(project).Distinct(StringComparer.Ordinal).ToList();
        var namePattern = AnyOf(names);
        var no = new HashSet<string>(dismissed ?? [], StringComparer.OrdinalIgnoreCase);
        no.UnionWith(project.Keywords.SelectMany(k => k.Words));
        no.UnionWith(names);

        // A field with one choice, such as Type, names kinds of card: its words are capitalised without being keywords.
        var kinds = project.Schema.Fields.Where(f => f.Type == FieldType.Choice).SelectMany(f => f.Choices).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var found = new Dictionary<string, Found>(StringComparer.OrdinalIgnoreCase);
        foreach (var (card, text) in texts)
        {
            foreach (var clue in Clues(text, namePattern))
            {
                var word = clue.Clue == KeywordClue.Explained ? WithoutTheVerb(clue.Word, texts) : clue.Word;
                if (!no.Contains(word) && (clue.Clue == KeywordClue.Explained || !kinds.Contains(word)))
                {
                    At(word).Add(card, clue.Clue, clue.Reminder);
                }
            }
        }

        foreach (var field in project.Schema.Fields.Where(f => f.Type == FieldType.MultiChoice))
        {
            // Words the cards both choose from a list and write in their text.
            foreach (var choice in field.Choices.Where(c => Keyword.IsValidWord(c) && !no.Contains(c)))
            {
                var pattern = Whole(choice);
                foreach (var (card, _) in texts.Where(t => t.Text.Plain.Contains(choice, StringComparison.OrdinalIgnoreCase) && pattern.IsMatch(t.Text.Plain)))
                {
                    At(choice).Add(card, KeywordClue.Listed, null);
                }
            }
        }

        return
        [
            .. found.Values
                .Select(f => (f.Word, Clue: f.Best(FewestCards), f.Reminder))
                .Where(f => f.Clue is not null)
                .Select(f => new KeywordSuggestion(f.Word, f.Reminder, UsedOn(f.Word, texts), f.Clue!.Value))
                .OrderBy(s => s.Clue)
                .ThenByDescending(s => s.Cards)
                .ThenBy(s => s.Word, StringComparer.OrdinalIgnoreCase),
        ];

        Found At(string word) => found.TryGetValue(word, out var there) ? there : found[word] = new Found(word);
    }

    // Every card's text, a field at a time, as it reads: Markdown's marks gone and bold words marked.
    private static List<(CardId Card, CardText Text)> Texts(Project project) =>
    [
        .. from card in project.Cards.Values
           from field in project.Schema.Fields
           where field.Type == FieldType.MultilineText
           let value = card.Get(field.Id) as TextValue
           where value is not null
           select (card.Id, CardText.Of(value.Text)),
    ];

    // What cards are called: other cards' text names them with capitals too.
    private static IEnumerable<string> Names(Project project) =>
        from card in project.Cards.Values
        from field in project.Schema.Fields
        where field.Type == FieldType.Text
        let value = card.Get(field.Id) as TextValue
        where value is not null
        select value.Text.Trim();

    private static IEnumerable<(string Word, KeywordClue Clue, string? Reminder)> Clues(CardText text, Regex? names)
    {
        foreach (Match match in ExplainedWords().Matches(text.Plain))
        {
            var reminder = match.Groups["reminder"].Value.Trim();
            if (reminder.Count(c => c == ' ') >= 2 && !char.IsLower(reminder[0]) && // an aside, not a sentence, starts small
                 Phrase(match.Groups["lead"].Value) is { } word)
            {
                yield return (word, KeywordClue.Explained, reminder);
            }
        }

        foreach (var bold in text.Bold.Select(b => b.Trim().TrimEnd(':', '.', ',').Trim()).Where(IsPhrase))
        {
            yield return (WithoutNumber(bold), KeywordClue.Bold, null);
        }

        foreach (var line in Unexplained().Replace(text.Plain, string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (LineStart().Match(line) is { Success: true } start && IsPhrase(start.Groups["word"].Value))
            {
                yield return (WithoutNumber(start.Groups["word"].Value), KeywordClue.OnItsOwn, null);
                continue;
            }

            var parts = line.Split(',', StringSplitOptions.TrimEntries);
            if (parts.All(p => p.Count(c => c == ' ') < LongestPhrase && WithoutNumber(p) is var w && w.Length > 1 && w.All(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '’')) && char.IsUpper(line[0]))
            {
                foreach (var part in parts)
                {
                    yield return (WithoutNumber(part), KeywordClue.OnItsOwn, null);
                }
            }
        }

        // Text that names another card has capitals that mean only that.
        foreach (Match match in Capitals().Matches(names?.Replace(text.Plain, NotAWord.ToString()) ?? text.Plain))
        {
            yield return (match.Value, KeywordClue.Capital, null);
        }
    }

    // The keyword right before a bracket: all of a short lead ("First strike"), or the capitals that end a longer one
    // ("This unit gains Flying"). Null when neither.
    private static string? Phrase(string lead)
    {
        var words = WithoutNumber(lead.Trim()).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is > 0 and <= LongestPhrase && char.IsUpper(words[0][0]))
        {
            return IsPhrase(string.Join(' ', words)) ? string.Join(' ', words) : null;
        }

        var ending = words.Reverse().TakeWhile(w => char.IsUpper(w[0])).Take(LongestPhrase).Reverse().ToList();
        return ending.Count > 0 && IsPhrase(string.Join(' ', ending)) ? string.Join(' ', ending) : null;
    }

    // "Gain Flying (…)": the keyword is Flying, if cards also write it after other words. "First Strike" is one keyword.
    private static string WithoutTheVerb(string phrase, List<(CardId Card, CardText Text)> texts)
    {
        var space = phrase.IndexOf(' ', StringComparison.Ordinal);
        if (space < 0 || !char.IsUpper(phrase[space + 1]))
        {
            return phrase;
        }

        var (verb, rest) = (phrase[..space], phrase[(space + 1)..]);
        var elsewhere = new Regex($"(?<!\\b{Regex.Escape(verb)}\\s)(?<![\\p{{L}}\\p{{N}}_]){Regex.Escape(rest)}(?![\\p{{L}}\\p{{N}}_])", RegexOptions.CultureInvariant, Patience);
        return texts.Any(t => elsewhere.IsMatch(t.Text.Plain)) ? rest : phrase;
    }

    private static bool IsPhrase(string words) =>
        words.Length > 1 && char.IsUpper(words[0]) && words.Count(c => c == ' ') < LongestPhrase
        && words.All(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '\'' or '’') && Keyword.IsValidWord(words) && WithoutNumber(words).Length > 1;

    // "Armour 2" and "Armour X" are both the keyword Armour.
    private static string WithoutNumber(string words) => EndNumber().Replace(words, string.Empty);

    private static int UsedOn(string word, List<(CardId Card, CardText Text)> texts)
    {
        var pattern = Whole(word);
        return texts.Where(t => t.Text.Plain.Contains(word, StringComparison.OrdinalIgnoreCase) && pattern.IsMatch(t.Text.Plain)).Select(t => t.Card).Distinct().Count();
    }

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(1);

    // Finds any of the card names worth finding, the longest first; null when there are none.
    private static Regex? AnyOf(List<string> names)
    {
        var some = names.Where(n => n.Length > 2).OrderByDescending(n => n.Length).Select(Regex.Escape).ToList();
        return some.Count == 0 ? null : new Regex($"(?<![\\p{{L}}\\p{{N}}_])(?:{string.Join('|', some)})(?![\\p{{L}}\\p{{N}}_])", RegexOptions.CultureInvariant, Patience);
    }

    private static Regex Whole(string word) =>
        new($"(?<![\\p{{L}}\\p{{N}}_]){Regex.Escape(word)}(?![\\p{{L}}\\p{{N}}_])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, Patience);

    [GeneratedRegex(@"(?<lead>[\p{L}\p{N}'’ -]+?)[ \n]*\((?<reminder>[^()\n]+)\)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex ExplainedWords();

    [GeneratedRegex(@"\s*\([^()\n]*\)", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Unexplained();

    // "Last words: draw a card", "Rush — attack at once".
    [GeneratedRegex(@"^(?<word>[\p{L}\p{N}'’ -]+?)\s*(?::|\s[–—-])\s*\S", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex LineStart();

    // One to three words in capitals after a word or a comma, so never one that is only starting a sentence.
    [GeneratedRegex(@"(?<=[\p{Ll}\p{N}],?[ ])\p{Lu}[\p{L}'’-]{2,}(?:[ ]\p{Lu}[\p{L}'’-]+){0,2}(?![\p{L}\p{N}_])", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex Capitals();

    [GeneratedRegex(@"\s+(?:\p{N}+|X)$", RegexOptions.CultureInvariant, 1000)]
    private static partial Regex EndNumber();

    /// <summary>One field's text as it reads, and the words in it set bold.</summary>
    private sealed record CardText(string Plain, IReadOnlyList<string> Bold)
    {
        public static CardText Of(string markdown)
        {
            var runs = CardMarkdown.Read(markdown);
            return new CardText(
                string.Concat(runs.Select(r => r.Mark is not null ? "\n" : r.IsWords && !r.Verbatim ? r.Text : NotAWord.ToString())),
                [.. runs.Where(r => r.IsWords && !r.Verbatim && r.Emphasis.HasFlag(Emphasis.Strong)).Select(r => r.Text)]);
        }
    }

    /// <summary>What was found out about one word.</summary>
    private sealed class Found(string word)
    {
        private readonly Dictionary<KeywordClue, HashSet<CardId>> _cards = [];
        private readonly Dictionary<string, int> _reminders = new(StringComparer.Ordinal);

        public string Word { get; } = word;

        /// <summary>What most cards say it means.</summary>
        public string Reminder => _reminders.Count == 0 ? string.Empty : _reminders.MaxBy(r => r.Value).Key;

        public void Add(CardId card, KeywordClue clue, string? reminder)
        {
            if (!_cards.TryGetValue(clue, out var cards))
            {
                _cards[clue] = cards = [];
            }

            cards.Add(card);
            if (reminder is not null)
            {
                _reminders[reminder] = _reminders.GetValueOrDefault(reminder) + 1;
            }
        }

        /// <summary>The strongest clue there is enough of; null when there is none.</summary>
        public KeywordClue? Best(int fewest) =>
            _cards.Where(c => c.Key <= KeywordClue.Listed || c.Value.Count >= fewest).Select(c => (KeywordClue?)c.Key).Min();
    }
}
