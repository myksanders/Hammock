using System.Globalization;
using Hammock.Evaluation;

namespace Hammock.Services.Graphics.Svg;

/// <summary>References between elements: <c>#id</c>, possibly quoted.</summary>
internal static class SvgReferences
{
    /// <summary>The id <paramref name="reference"/> points at, or null when it points outside the file.</summary>
    public static string? Id(string? reference)
    {
        var text = reference?.Trim().Trim('"', '\'').Trim();
        return text is { Length: > 1 } && text[0] == '#' ? text[1..] : null;
    }
}

/// <summary>SVG lengths, in user units (CSS pixels, 1/96 inch) unless the file's units say otherwise.</summary>
internal static class SvgLengths
{
    public const double PixelsPerInch = 96;

    /// <summary>
    /// The length <paramref name="text"/> gives, in user units; a percentage is of <paramref name="percentOf"/>.
    /// Null when there is no length to read.
    /// </summary>
    public static double? Parse(string? text, double percentOf = 0)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var (number, unit) = Split(text.Trim());
        if (number is not { } n)
        {
            return null;
        }

        return unit.ToLowerInvariant() switch
        {
            "" or "px" => n,
            "pt" => n * PixelsPerInch / 72,
            "pc" => n * PixelsPerInch / 6,
            "mm" => n * PixelsPerInch / 25.4,
            "cm" => n * PixelsPerInch / 2.54,
            "in" => n * PixelsPerInch,
            "em" => n * 16,
            "ex" => n * 8,
            "%" => n / 100 * percentOf,
            _ => null,
        };
    }

    /// <summary>The unit <paramref name="text"/> is written in ("" for plain numbers).</summary>
    public static string Unit(string? text) => text is null ? string.Empty : Split(text.Trim()).Unit.ToLowerInvariant();

    /// <summary>A number or a percentage: gradient offsets and bounding-box coordinates.</summary>
    public static double? Fraction(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var (number, unit) = Split(text.Trim());
        return number is not { } n ? null : unit == "%" ? n / 100 : unit.Length == 0 ? n : null;
    }

    /// <summary>A list of numbers, separated by spaces or commas (viewBox, points, stroke-dasharray).</summary>
    public static List<double> Numbers(string? text)
    {
        var numbers = new List<double>();
        if (text is null)
        {
            return numbers;
        }

        var scanner = new SvgPathData.NumberScanner(text);
        while (true)
        {
            scanner.SkipSeparators();
            if (scanner.AtEnd || !scanner.TryNumber(out var n))
            {
                return numbers;
            }

            numbers.Add(n);
        }
    }

    private static (double? Number, string Unit) Split(string text)
    {
        var end = text.Length;
        while (end > 0 && (char.IsAsciiLetter(text[end - 1]) || text[end - 1] == '%'))
        {
            end--;
        }

        return double.TryParse(text.AsSpan(0, end), NumberStyles.Float, CultureInfo.InvariantCulture, out var n)
            ? (n, text[end..])
            : (null, string.Empty);
    }
}

/// <summary>Reads <c>transform</c> and <c>gradientTransform</c> lists into one affine transform.</summary>
internal static class SvgTransforms
{
    public static Affine Parse(string? text)
    {
        var result = Affine.Identity;
        if (string.IsNullOrWhiteSpace(text))
        {
            return result;
        }

        var at = 0;
        while (at < text.Length)
        {
            var open = text.IndexOf('(', at);
            var close = open < 0 ? -1 : text.IndexOf(')', open);
            if (close < 0)
            {
                break;
            }

            var name = text[at..open].Trim(' ', ',', '\t', '\r', '\n');
            var args = SvgLengths.Numbers(text[(open + 1)..close]);
            if (One(name, args) is not { } step)
            {
                return Affine.Identity; // like a browser, an unreadable list means no transform at all
            }

            // The list applies right to left: the last transform is the first to move the shape.
            result = step.Then(result);
            at = close + 1;
        }

        return result;
    }

    private static Affine? One(string name, List<double> a) => (name, a.Count) switch
    {
        ("matrix", 6) => new Affine(a[0], a[1], a[2], a[3], a[4], a[5]),
        ("translate", 1) => Affine.Translation(a[0], 0),
        ("translate", 2) => Affine.Translation(a[0], a[1]),
        ("scale", 1) => Affine.Scale(a[0], a[0]),
        ("scale", 2) => Affine.Scale(a[0], a[1]),
        ("rotate", 1) => Affine.Rotation(a[0]),
        ("rotate", 3) => Affine.Translation(-a[1], -a[2]).Then(Affine.Rotation(a[0])).Then(Affine.Translation(a[1], a[2])),
        ("skewX", 1) => new Affine(1, 0, Math.Tan(a[0] * Math.PI / 180), 1, 0, 0),
        ("skewY", 1) => new Affine(1, Math.Tan(a[0] * Math.PI / 180), 0, 1, 0, 0),
        _ => null,
    };
}
