using System.Globalization;
using System.Text;

namespace Hammock.Evaluation.Looks;

/// <summary>
/// Seeds for noise and random nodes: the same on every computer and every run, so a card always looks the same, and
/// different for each card when the node asks for that. FNV-1a over the card's ID and the node's seed, written out.
/// </summary>
public static class Seeds
{
    public static uint Of(string card, double seed)
    {
        ArgumentNullException.ThrowIfNull(card);
        var text = card + "/" + Math.Round(seed).ToString(CultureInfo.InvariantCulture);
        var hash = 2166136261u;
        foreach (var b in Encoding.UTF8.GetBytes(text))
        {
            hash = unchecked((hash ^ b) * 16777619u);
        }

        return hash;
    }

    /// <summary>
    /// A number from 0 up to 1 for the <paramref name="index"/>th of many things sharing a seed, a different one for each
    /// <paramref name="which"/>. It takes no notice of how many things there are.
    /// </summary>
    public static double Part(uint seed, int index, int which)
    {
        unchecked
        {
            var h = seed + (0x9E3779B9u * (uint)(index + 1)) + (0x85EBCA6Bu * (uint)(which + 1));
            h = (h ^ (h >> 16)) * 0x7FEB352Du;
            h = (h ^ (h >> 15)) * 0x846CA68Bu;
            return (h ^ (h >> 16)) / 4294967296.0;
        }
    }
}
