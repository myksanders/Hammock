using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>
/// A gradient's colours from end to end as its bar shows them: the two ends, which are the node's own inputs, and the
/// ones between them, which the bar adds, moves and takes away.
/// </summary>
/// <param name="Middle">The colour a gradient map uses halfway while it has no others between its ends; null for none.</param>
public sealed record ColourRow(Colour Start, Colour? Middle, Colour End, ValueList<PlacedColour> Between)
{
    /// <summary>Every colour with its place, the ends included.</summary>
    public IReadOnlyList<PlacedColour> All =>
        [new PlacedColour(0, Start), .. Between.IsEmpty && Middle is { } middle ? [new PlacedColour(0.5, middle)] : Between, new PlacedColour(1, End)];

    /// <summary>The colour at a place along the row, a plain one: between swatches it is mixed from what they are now.</summary>
    public Colour At(double place, Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var all = All;
        for (var i = 1; i < all.Count; i++)
        {
            var (from, to) = (all[i - 1], all[i]);
            if (place <= to.Place)
            {
                var t = to.Place > from.Place ? Math.Clamp((place - from.Place) / (to.Place - from.Place), 0, 1) : 1;
                var (a, b) = (project.Resolve(from.Colour), project.Resolve(to.Colour));
                return ColourMix.Between(a, b, t) ?? (t < 0.5 ? a : b);
            }
        }

        return project.Resolve(End);
    }

    /// <summary>
    /// What is between the ends after a colour is added at <paramref name="place"/>, looking as before until it changes: a
    /// middle colour that only counts while nothing else is between the ends is kept among them.
    /// </summary>
    public (ValueList<PlacedColour> Between, int Added) Adding(double place, Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var row = Between;
        if (row.IsEmpty && Middle is { } middle && ColourMix.Between(project.Resolve(Start), project.Resolve(End), 0.5) is { } straight
            && !IsNear(project.Resolve(middle), straight))
        {
            row = [new PlacedColour(0.5, middle)];
        }

        return Put(row, new PlacedColour(Rounded(place), At(place, project)));
    }

    /// <summary>A row with <paramref name="colour"/> in its place, and where in the row that is.</summary>
    public static (ValueList<PlacedColour> Between, int At) Put(ValueList<PlacedColour> row, PlacedColour colour)
    {
        ArgumentNullException.ThrowIfNull(colour);
        var placed = colour with { Place = Rounded(colour.Place) };
        var at = row.Count(c => c.Place <= placed.Place);
        return ([.. row.Take(at), placed, .. row.Skip(at)], at);
    }

    // To a tenth of a percent, so files stay short.
    private static double Rounded(double place) => Math.Round(Math.Clamp(place, 0, 1), 3);

    // Within what rounding to whole steps can make.
    private static bool IsNear(Colour a, Colour b) => (a, b) switch
    {
        (RgbColour x, RgbColour y) => Math.Abs(x.R - y.R) <= 1 && Math.Abs(x.G - y.G) <= 1 && Math.Abs(x.B - y.B) <= 1,
        _ => a == b,
    };
}
