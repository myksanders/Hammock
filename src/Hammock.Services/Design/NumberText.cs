using System.Globalization;
using System.Text.RegularExpressions;

namespace Hammock.Services.Design;

/// <summary>
/// Stepping the number in a box's text, for number boxes that change when dragged or when the arrow keys are pressed.
/// The rest of the text, such as a unit ("12.5 mm", "45°"), stays as it is, so the box's own reading of what was typed
/// decides what the number means.
/// </summary>
public static partial class NumberText
{
    // The first number in the text: an optional minus, digits, and a decimal part with either separator.
    [GeneratedRegex(@"-?(\d+([.,]\d*)?|[.,]\d+)")]
    private static partial Regex Number();

    /// <summary>
    /// The text with its first number changed by <paramref name="by"/> and kept between <paramref name="minimum"/>
    /// and <paramref name="maximum"/>, or null when the text has no number. The result keeps as many decimals as the
    /// number or the step had, whichever is more, so 20.37 stepped by 1 is 21.37 and 20 stepped by 0.1 is 20.1.
    /// </summary>
    public static string? Step(string? text, double by, double minimum, double maximum, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(culture);
        if (text is null || Number().Match(text) is not { Success: true } match)
        {
            return null;
        }

        var separator = culture.NumberFormat.NumberDecimalSeparator;
        var written = match.Value.Replace(",", ".", StringComparison.Ordinal);
        if (!double.TryParse(written, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return null;
        }

        var decimals = Math.Min(6, Math.Max(DecimalsOf(written), DecimalsOf(by.ToString("0.######", CultureInfo.InvariantCulture))));
        var stepped = Math.Round(Math.Clamp(value + by, minimum, maximum), decimals, MidpointRounding.AwayFromZero);
        var number = stepped.ToString("0." + new string('#', decimals), CultureInfo.InvariantCulture).Replace(".", separator, StringComparison.Ordinal);
        if (number == "-0")
        {
            number = "0";
        }

        return string.Concat(text.AsSpan(0, match.Index), number, text.AsSpan(match.Index + match.Length));
    }

    private static int DecimalsOf(string number) =>
        number.IndexOf('.', StringComparison.Ordinal) is var dot and >= 0 ? number.Length - dot - 1 : 0;
}
