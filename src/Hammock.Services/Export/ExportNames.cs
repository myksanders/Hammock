using System.Text;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Export;

/// <summary>
/// The file names a set's exported cards get: built from fields with a pattern (<c>{Name}</c>), made safe on every
/// system, and never the same twice. A card the pattern leaves without a name is named by its place in the set.
/// </summary>
public static class ExportNames
{
    // Characters no file name may hold on Windows, which is the strictest of the three systems.
    private static readonly char[] Forbidden = ['<', '>', ':', '"', '/', '\\', '|', '?', '*'];

    private static readonly HashSet<string> Reserved = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>
    /// A file name for each card, in the order given, ending in <paramref name="extension"/> (".png"). Names that
    /// would be the same (ignoring capitals, as Windows and macOS do) get " (2)", " (3)"…
    /// </summary>
    public static IReadOnlyList<string> For(IReadOnlyList<Card> cards, ValueList<TextPart> pattern, ValueFormatter format, string extension)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(format);
        ArgumentNullException.ThrowIfNull(extension);
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var names = new List<string>(cards.Count);
        for (var i = 0; i < cards.Count; i++)
        {
            var (name, _) = Art.ArtLinks.NameFor(pattern, cards[i], format);
            var safe = Safe(name);
            if (safe.Length == 0)
            {
                safe = (i + 1).ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
            }

            var unique = safe;
            for (var n = 2; !taken.Add(unique + extension); n++)
            {
                unique = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{safe} ({n})");
            }

            names.Add(unique + extension);
        }

        return names;
    }

    /// <summary>Text made into a file name every system accepts: no slashes or other forbidden characters, no trailing dots.</summary>
    public static string Safe(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        var text = new StringBuilder(name.Length);
        foreach (var c in name)
        {
            text.Append(char.IsControl(c) || Forbidden.Contains(c) ? '_' : c);
        }

        var safe = text.ToString().Trim().TrimEnd('.', ' ');
        if (safe.Length > 120)
        {
            safe = safe[..120].TrimEnd('.', ' ');
        }

        return Reserved.Contains(safe) ? safe + "_" : safe;
    }
}
