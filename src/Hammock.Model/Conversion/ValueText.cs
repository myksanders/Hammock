using System.Globalization;

namespace Hammock.Model.Conversion;

/// <summary>The words used for yes/no values when they become text, and recognised when text becomes yes/no.</summary>
/// <param name="Yes">The localized "yes", e.g. "Yes" or "Ja".</param>
/// <param name="No">The localized "no".</param>
public sealed record YesNoWords(string Yes, string No)
{
    public static YesNoWords English { get; } = new("Yes", "No");
}

/// <summary>
/// Turns field values into text and back, the common ground for every conversion between field types and
/// (later) for CSV. Numbers use the given culture, so "2,5" reads as two and a half in German.
/// </summary>
public static class ValueText
{
    /// <summary>The separators that split text into several choices: comma, semicolon, line break.</summary>
    public static readonly char[] ChoiceSeparators = [',', ';', '\n', '\r'];

    public static string ToText(FieldValue value, CultureInfo culture, YesNoWords words)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(culture);
        ArgumentNullException.ThrowIfNull(words);
        return value switch
        {
            TextValue t => t.Text,
            NumberValue n => n.Number.ToString(culture),
            PlaceholderValue p => p.Text,
            ChoiceValue c => c.Choice,
            MultiChoiceValue m => string.Join(", ", m.Choices),
            YesNoValue y => y.Value ? words.Yes : words.No,
            _ => throw new NotSupportedException(value.GetType().Name),
        };
    }

    /// <summary>Reads a number the way a person typed it in <paramref name="culture"/>; no thousands separators.</summary>
    public static bool TryParseNumber(string text, CultureInfo culture, out decimal number) =>
        decimal.TryParse(text.Trim(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, culture, out number);

    /// <summary>Recognises yes/no in many spellings: the culture's words, yes/no, true/false, y/n, 1/0, and "x" for a ticked box.</summary>
    public static bool TryParseYesNo(string text, YesNoWords words, out bool value)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(words);
        var t = text.Trim();
        if (Is(t, words.Yes) || t.ToUpperInvariant() is "YES" or "TRUE" or "Y" or "1" or "X" or "✓" or "✔")
        {
            value = true;
            return true;
        }

        if (Is(t, words.No) || t.ToUpperInvariant() is "NO" or "FALSE" or "N" or "0")
        {
            value = false;
            return true;
        }

        value = false;
        return false;

        static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Splits text into choices at commas, semicolons and line breaks, trimmed, empties and repeats dropped.</summary>
    public static IReadOnlyList<string> SplitChoices(string text) =>
        [.. text.Split(ChoiceSeparators, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Distinct(StringComparer.Ordinal)];
}
