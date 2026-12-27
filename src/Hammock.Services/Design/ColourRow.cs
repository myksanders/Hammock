using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>
/// A gradient's colours from end to end as its bar shows them: the two ends, which are the node's own inputs, and the
/// ones between them, which the bar adds, moves and takes away. Or a row of colours for copies, which has no ends of its own.
/// </summary>
/// <param name="Start">The colour at the start; null for a row without ends.</param>
/// <param name="Middle">The colour a gradient map uses halfway while it has no others between its ends; null for none.</param>
/// <param name="End">The colour at the end; null for a row without ends.</param>
public sealed record ColourRow(Colour? Start, Colour? Middle, Colour? End, ValueList<PlacedColour> Between)
{
    /// <summary>A row that is only its colours.</summary>
    public static ColourRow Only(ValueList<PlacedColour> row) => new(null, null, null, row);

    /// <summary>Whether the colours at the ends are the node's own, which the bar shows but doesn't change.</summary>
    public bool HasEnds => Start is not null && End is not null;

    /// <summary>Whether a colour can be taken away: the last one of a row without ends stays, as there is nothing to show without it.</summary>
    public bool CanRemove => HasEnds || Between.Count > 1;

    /// <summary>Every colour with its place, the ends included.</summary>
    public IReadOnlyList<PlacedColour> All => Start is { } start && End is { } end
        ? [new PlacedColour(0, start), .. Between.IsEmpty && Middle is { } middle ? [new PlacedColour(0.5, middle)] : Between, new PlacedColour(1, end)]
        : Between;

    /// <summary>
    /// The colours as bands side by side, each from halfway to the one before it to halfway to the next, from 0 to 1: how a row whose colours are used one
    /// by one shows.
    /// </summary>
    public IReadOnlyList<(double From, double To, Colour Colour)> Bands()
    {
        var all = All;
        return [.. all.Select((c, i) => (i == 0 ? 0 : (all[i - 1].Place + c.Place) / 2, i == all.Count - 1 ? 1 : (c.Place + all[i + 1].Place) / 2, c.Colour))];
    }

    /// <summary>The colour at a place along the row, a plain one: between swatches it is mixed from what they are now.</summary>
    public Colour At(double place, Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var all = All;
        if (all.Count == 0)
        {
            return RgbColour.Black;
        }

        if (place <= all[0].Place)
        {
            return project.Resolve(all[0].Colour);
        }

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

        return project.Resolve(all[^1].Colour);
    }

    /// <summary>
    /// What is between the ends after a colour is added at <paramref name="place"/>, looking as before until it changes: a
    /// middle colour that only counts while nothing else is between the ends is kept among them.
    /// </summary>
    public (ValueList<PlacedColour> Between, int Added) Adding(double place, Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        var row = Between;
        if (row.IsEmpty && Middle is { } middle && Start is { } start && End is { } end && ColourMix.Between(project.Resolve(start), project.Resolve(end), 0.5) is { } straight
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
