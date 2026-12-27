using Hammock.Evaluation;
using Hammock.Evaluation.Looks;

namespace Hammock.Rendering;

/// <summary>One of a look's points, worked out: where it is in the layer's points, how far what goes there is turned (degrees, anticlockwise), and how large it is made (1 for as it was).</summary>
public readonly record struct LookPlace(double X, double Y, double Turn, double Size)
{
    /// <summary>What puts something here that is held by <paramref name="middle"/>, the middle of the layer's own box.</summary>
    public Affine From(PointD middle) =>
        Affine.Translation(-middle.X, -middle.Y).Then(Affine.Scale(Size, Size)).Then(Affine.Rotation(-Turn)).Then(Affine.Translation(X, Y));
}

/// <summary>
/// Works out a look's points (ADR 0061), in the layer's points and in a fixed order: the screen, thumbnails and print draw at the same
/// ones whatever their resolution.
/// </summary>
public static class LookPlaces
{
    /// <summary>
    /// The places <paramref name="points"/> stand for on <paramref name="layer"/>, in order, and whether there would have been more than <see cref="LookPoints.Most"/>.
    /// </summary>
    public static (IReadOnlyList<LookPlace> Places, bool IsCut) Of(LookPoints points, IReadOnlyList<DrawOp> layer, IRenderSources sources) =>
        new LookGeometry(layer, sources).Places(points);

    internal static (IReadOnlyList<LookPlace> Places, bool IsCut) Of(LookPoints points, LookGeometry geometry) => points switch
    {
        EdgePoints e => EdgePlaces.Of(e, geometry),
        CirclePoints c => ([.. Circle(c, geometry.Middle)], false),
        GridPoints g => ([.. Grid(g, geometry.Box).Take(LookPoints.Most)], (long)g.Across * g.Down > LookPoints.Most),
        ScatterPoints s => (ScatterPlaces.Of(s, geometry), false),
        VariedPoints v => geometry.Places(v.Points) is var (places, isCut) ? (VariedPlaces.Of(v, places, geometry), isCut) : default,
        _ => ([], false),
    };

    /// <summary>The turn of what stands with its top towards (<paramref name="x"/>, <paramref name="y"/>), y down.</summary>
    internal static double Turned(double x, double y) => Math.Atan2(-x, -y) * 180 / Math.PI;

    private static IEnumerable<LookPlace> Circle(CirclePoints c, PointD middle)
    {
        // Round a whole circle the last isn't put on the first; over part of one they go from end to end, and a single one is halfway.
        var gaps = Math.Abs(c.Sweep) >= 360 ? c.Count : c.Count - 1;
        for (var i = 0; i < c.Count; i++)
        {
            var angle = (c.Start - (c.Sweep * (gaps == 0 ? 0.5 : i / (double)gaps))) * Math.PI / 180;
            var (x, y) = (Math.Cos(angle), -Math.Sin(angle));
            yield return new LookPlace(middle.X + (x * c.Radius.Points), middle.Y + (y * c.Radius.Points), c.Upright ? 0 : Turned(x, y), 1);
        }
    }

    private static IEnumerable<LookPlace> Grid(GridPoints g, RectD box)
    {
        var (across, down) = g.Apart is { } apart ? (apart.Points, apart.Points) : (box.Width / Math.Max(1, g.Across), box.Height / Math.Max(1, g.Down));
        for (var row = 0; row < g.Down; row++)
        {
            // Half a step between rows, a quarter each way, so the whole stays in the middle.
            var over = !g.IsShifted ? 0 : row % 2 == 0 ? -0.25 : 0.25;
            for (var column = 0; column < g.Across; column++)
            {
                yield return new LookPlace(
                    box.Centre.X + ((column - ((g.Across - 1) / 2.0) + over) * across), box.Centre.Y + ((row - ((g.Down - 1) / 2.0)) * down), 0, 1);
            }
        }
    }
}
