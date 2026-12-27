using System.Text;
using System.Text.RegularExpressions;

namespace Hammock.RecipeCards;

/// <summary>
/// Gives everything in the written files the same identity every time the tool runs, so that a new card changes only its own files. A project's
/// new identities come from the clock; here each is replaced by one made from the file it first appears in and its place there.
/// </summary>
internal static partial class StableIds
{
    /// <param name="files">The project's files by path.</param>
    /// <param name="known">The identities that are chosen already (cards, templates…), which stay as they are.</param>
    /// <param name="number">The number a file's own identities start with, by the file's path.</param>
    public static SortedDictionary<string, byte[]> In(IReadOnlyDictionary<string, byte[]> files, IEnumerable<Guid> known, Func<string, int> number)
    {
        var map = known.ToDictionary(k => k.ToString("N"), k => k.ToString("N"));
        var result = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (path, bytes) in files)
        {
            if (!path.EndsWith(".json", StringComparison.Ordinal))
            {
                result[path] = bytes;
                continue;
            }

            var count = 0;
            result[path] = Encoding.UTF8.GetBytes(Identity().Replace(Encoding.UTF8.GetString(bytes), found =>
            {
                if (!map.TryGetValue(found.Value, out var stable))
                {
                    map[found.Value] = stable = Make(number(path), ++count).ToString("N");
                }

                return stable;
            }));
        }

        return result;
    }

    /// <summary>The identity of the <paramref name="count"/>th thing in the file with this number.</summary>
    public static Guid Make(int number, int count) => Guid.Parse($"01a30000-{number:x4}-7000-8000-{count:x12}");

    [GeneratedRegex("(?<![0-9a-f])[0-9a-f]{12}7[0-9a-f]{3}[89ab][0-9a-f]{15}(?![0-9a-f])")]
    private static partial Regex Identity();
}
