using System.Globalization;
using System.Text;

namespace Hammock.Model.Conversion;

/// <summary>A group of choice spellings that look like the same thing, and the spelling suggested for all of them.</summary>
public sealed record ChoiceMerge(string Into, IReadOnlyList<string> From);

/// <summary>
/// Finds spellings that probably mean the same choice: "Unit", "unit", " Unit", "Únit", "Unit." and, for longer words, one typo ("Creature", "Creatrue").
/// These are suggestions only: the person decides which to merge.
/// </summary>
public static class ChoiceSuggestions
{
    /// <summary>
    /// Groups near-duplicate values. <paramref name="counts"/> maps each spelling to how often it is used; the
    /// most used spelling of each group is suggested (ties: the first in order).
    /// </summary>
    public static List<ChoiceMerge> Find(IReadOnlyList<KeyValuePair<string, int>> counts)
    {
        ArgumentNullException.ThrowIfNull(counts);
        var groups = new List<List<KeyValuePair<string, int>>>();
        foreach (var entry in counts)
        {
            var key = Normalize(entry.Key);
            var group = groups.Find(g => g.Any(e => Similar(Normalize(e.Key), key)));
            if (group is null)
            {
                groups.Add([entry]);
            }
            else
            {
                group.Add(entry);
            }
        }

        return [.. groups
            .Where(g => g.Count > 1)
            .Select(g =>
            {
                var into = g.OrderByDescending(e => e.Value).First().Key;
                return new ChoiceMerge(into, [.. g.Select(e => e.Key).Where(k => k != into)]);
            })];
    }

    // Case, accents, surrounding spaces and punctuation, and repeated spaces don't make a different choice.
    internal static string Normalize(string text)
    {
        var decomposed = text.Trim().Normalize(NormalizationForm.FormD);
        var result = new StringBuilder(decomposed.Length);
        var lastWasSpace = false;
        foreach (var c in decomposed)
        {
            var category = CharUnicodeInfo.GetUnicodeCategory(c);
            if (category == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsWhiteSpace(c))
            {
                if (!lastWasSpace)
                {
                    result.Append(' ');
                }

                lastWasSpace = true;
                continue;
            }

            lastWasSpace = false;
            result.Append(char.ToLowerInvariant(c));
        }

        return result.ToString().Trim().TrimEnd('.', ',', ';', ':', '!');
    }

    // Equal after normalizing, or, for words of six letters or more, one typo apart.
    private static bool Similar(string a, string b) =>
        a == b || (Math.Min(a.Length, b.Length) >= 6 && OneEditApart(a, b));

    private static bool OneEditApart(string a, string b)
    {
        if (Math.Abs(a.Length - b.Length) > 1)
        {
            return false;
        }

        var (i, j, edits) = (0, 0, 0);
        while (i < a.Length && j < b.Length)
        {
            if (a[i] == b[j])
            {
                (i, j) = (i + 1, j + 1);
                continue;
            }

            if (++edits > 1)
            {
                return false;
            }

            if (a.Length == b.Length)
            {
                // A swap of neighbours ("Unti" for "Unit") counts as one typo.
                if (i + 1 < a.Length && a[i] == b[j + 1] && a[i + 1] == b[j])
                {
                    (i, j) = (i + 2, j + 2);
                    continue;
                }

                (i, j) = (i + 1, j + 1);
            }
            else if (a.Length > b.Length)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return edits + (a.Length - i) + (b.Length - j) <= 1;
    }
}
