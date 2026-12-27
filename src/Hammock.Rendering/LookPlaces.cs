using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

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
    /// The places <paramref name="points"/> stand for, in order, and whether there would have been more than <see cref="LookPoints.Most"/>.
    /// </summary>
    public static (IReadOnlyList<LookPlace> Places, bool IsCut) Of(LookPoints points, IReadOnlyList<DrawOp> layer, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        return points switch
        {
            EdgePoints e => EdgePlaces.Of(e, layer, sources),
            _ => ([], false),
        };
    }

    /// <summary>The turn of what stands with its top towards (<paramref name="x"/>, <paramref name="y"/>), y down.</summary>
    internal static double Turned(double x, double y) => Math.Atan2(-x, -y) * 180 / Math.PI;
}
