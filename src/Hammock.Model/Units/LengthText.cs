using System.Globalization;
using System.Text.RegularExpressions;

namespace Hammock.Model.Units;

/// <summary>
/// Reading and writing lengths as text, as a designer types them: "63 mm", "63mm", "2.5 in", "2,5 in"
/// (in cultures that use a decimal comma), "180pt", or a bare number in a default unit. Thousands separators
/// are refused, so a comma is never misread.
/// </summary>
public static partial class LengthText
{
    private static readonly (string Suffix, LengthUnit Unit)[] Suffixes =
    [
        ("mm", LengthUnit.Millimetre),
        ("cm", LengthUnit.Centimetre),
        ("in", LengthUnit.Inch),
        ("\"", LengthUnit.Inch),
        ("″", LengthUnit.Inch),
        ("pt", LengthUnit.Point),
        ("pc", LengthUnit.Pica),
    ];

    [GeneratedRegex(@"^\s*(?<number>[+-]?[\d.,]*\d[\d.,]*)\s*(?<unit>[a-zA-Z""″]*)\s*$")]
    private static partial Regex Pattern();

    /// <summary>
    /// Parses a length. A bare number uses <paramref name="defaultUnit"/>. Numbers use the culture's decimal
    /// separator. Returns false for anything that isn't a length, including pixels ("px"), which are not physical.
    /// </summary>
    public static bool TryParse(string? text, IFormatProvider culture, LengthUnit defaultUnit, out Length length)
    {
        length = default;
        if (text is null || Pattern().Match(text) is not { Success: true } m)
        {
            return false;
        }

        var unitText = m.Groups["unit"].Value;
        LengthUnit unit;
        if (unitText.Length == 0)
        {
            unit = defaultUnit;
        }
        else if (Suffixes.FirstOrDefault(s => string.Equals(s.Suffix, unitText, StringComparison.OrdinalIgnoreCase)) is { Suffix: not null } found)
        {
            unit = found.Unit;
        }
        else
        {
            return false;
        }

        // No thousands separators: lengths never need them, and in English "1,5 mm" would otherwise
        // silently become 15 mm. Refusing it is safer than guessing.
        if (!decimal.TryParse(m.Groups["number"].Value, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, culture, out var value))
        {
            return false;
        }

        try
        {
            length = Length.From(value, unit);
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    /// <summary>
    /// Formats for display: "63 mm", "2.5 in". Rounded to what matters in that unit
    /// (0.001 mm, 0.0001 cm/in, 0.01 pt/pc); trailing zeros dropped.
    /// </summary>
    public static string Format(Length length, LengthUnit unit, IFormatProvider culture)
    {
        var decimals = unit switch
        {
            LengthUnit.Millimetre => 3,
            LengthUnit.Centimetre or LengthUnit.Inch => 4,
            _ => 2,
        };
        var value = decimal.Round(length.In(unit), decimals, MidpointRounding.AwayFromZero);
        return $"{value.ToString("0.############", culture)} {Symbol(unit)}";
    }

    /// <summary>
    /// Text that converts back to exactly the same length, for files: millimetres with up to 6 decimals,
    /// invariant culture. Six decimals of a millimetre is finer than half an EMU, so parsing restores the exact value.
    /// </summary>
    public static string FormatExact(Length length)
    {
        var mm = decimal.Round(length.In(LengthUnit.Millimetre), 6, MidpointRounding.ToEven);
        return $"{mm.ToString("0.######", CultureInfo.InvariantCulture)}mm";
    }

    public static string Symbol(LengthUnit unit) => unit switch
    {
        LengthUnit.Millimetre => "mm",
        LengthUnit.Centimetre => "cm",
        LengthUnit.Inch => "in",
        LengthUnit.Point => "pt",
        LengthUnit.Pica => "pc",
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };
}
