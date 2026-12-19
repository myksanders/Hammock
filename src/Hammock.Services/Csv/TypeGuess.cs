using System.Globalization;
using Hammock.Model;
using Hammock.Model.Conversion;

namespace Hammock.Services.Csv;

/// <summary>Guesses a sensible field type from a column's values. Only a starting point: the person can change it.</summary>
public static class TypeGuess
{
    public static FieldType Guess(IEnumerable<string> column, CultureInfo culture, YesNoWords words)
    {
        ArgumentNullException.ThrowIfNull(column);
        var values = column.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v.Trim()).ToList();
        if (values.Count == 0)
        {
            return FieldType.Text;
        }

        if (values.Any(v => v.Contains('\n', StringComparison.Ordinal)))
        {
            return FieldType.MultilineText;
        }

        var numbers = values.Count(v => ValueText.TryParseNumber(v, culture, out _));
        var yesNo = values.Count(v => ValueText.TryParseYesNo(v, words, out _));
        if (yesNo == values.Count && numbers < values.Count)
        {
            return FieldType.YesNo;
        }

        // Mostly numbers, the rest short markers like "(x)", "X" or "?": a number field with placeholders.
        if (numbers > 0 && numbers * 2 >= values.Count && values.All(v => ValueText.TryParseNumber(v, culture, out _) || v.Length <= 6))
        {
            return FieldType.Number;
        }

        // Lists like "Fast, Flying" drawn from a small vocabulary: several choices. Checked before single
        // choices, because a list that repeats ("Fast, Guard" on two cards) would otherwise look like one choice.
        var listed = values.Count(v => v.AsSpan().IndexOfAny(',', ';') >= 0);
        if (listed * 10 >= values.Count * 3)
        {
            var tokens = values.SelectMany(ValueText.SplitChoices).ToList();
            var vocabulary = tokens.Distinct(StringComparer.OrdinalIgnoreCase).Count();
            if (vocabulary <= Math.Min(30, tokens.Count / 3) && tokens.All(t => t.Length <= 30))
            {
                return FieldType.MultiChoice;
            }
        }

        var distinct = values.Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var few = Math.Max(3, Math.Min(30, values.Count / 2));
        if (values.Count >= 4 && distinct <= few && distinct < values.Count && values.All(v => v.Length <= 40))
        {
            return FieldType.Choice;
        }

        return FieldType.Text;
    }
}
