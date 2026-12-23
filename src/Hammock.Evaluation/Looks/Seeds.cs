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
}
