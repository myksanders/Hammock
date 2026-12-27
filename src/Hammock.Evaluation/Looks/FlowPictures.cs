using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Looks;

/// <summary>What is on a wire as a picture, for the node panel and wherever else a look is shown step by step.</summary>
public static class FlowPictures
{
    /// <summary>How much of the layer shows behind the marks at its points.</summary>
    private const double Faint = 0.3;

    /// <summary>With more points than this the marks get smaller, so that hundreds of them are still points and not one blot.</summary>
    private const double Roomy = 60;

    /// <summary>
    /// A picture as it is; a shape filled with <paramref name="ink"/>; points as a mark of <paramref name="ink"/> at each over the faint
    /// layer, a dot whose stem goes the way the point is turned. Null for a value, which is told in words.
    /// </summary>
    public static Effect? Of(Flow flow, Colour ink) => flow switch
    {
        PictureFlow p => p.Picture,
        ShapeFlow s => new ShapeFillEffect(s.Shape, ink, 1),
        PointsFlow p => new BlendEffect(new OpacityEffect(LayerPicture.Instance, Faint), new ShapeFillEffect(new CopiesShape(Mark(p.Points), p.Points), ink, 1), LookBlend.Normal, 1),
        _ => null,
    };

    private static LookShape Mark(LookPoints points) =>
        Math.Sqrt(Roomy / Math.Max(1, Count(points))) is < 1 and var size
            ? new TransformShape(MarkShape.Instance, Math.Max(size, 0.25), Math.Max(size, 0.25), 0, false, false, Length.Zero, Length.Zero)
            : MarkShape.Instance;

    // How many there are as asked for; how many a spacing gives is only known on the outline itself.
    private static int Count(LookPoints points) => points switch
    {
        EdgePoints e => e.Count ?? 0,
        CirclePoints c => c.Count,
        GridPoints g => (int)Math.Min((long)g.Across * g.Down, LookPoints.Most),
        ScatterPoints s => s.Count,
        VariedPoints v => Count(v.Points),
        _ => 0,
    };
}
