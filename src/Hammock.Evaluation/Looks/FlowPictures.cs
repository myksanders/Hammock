using Hammock.Model.Templates;

namespace Hammock.Evaluation.Looks;

/// <summary>What is on a wire as a picture, for the node panel and wherever else a look is shown step by step.</summary>
public static class FlowPictures
{
    /// <summary>How much of the layer shows behind the marks at its points.</summary>
    private const double Faint = 0.3;

    /// <summary>
    /// A picture as it is; a shape filled with <paramref name="ink"/>; points as a mark of <paramref name="ink"/> at each over the faint
    /// layer, a dot whose stem goes the way the point is turned. Null for a value, which is told in words.
    /// </summary>
    public static Effect? Of(Flow flow, Colour ink) => flow switch
    {
        PictureFlow p => p.Picture,
        ShapeFlow s => new ShapeFillEffect(s.Shape, ink, 1),
        PointsFlow p => new BlendEffect(new OpacityEffect(LayerPicture.Instance, Faint), new ShapeFillEffect(new CopiesShape(MarkShape.Instance, p.Points), ink, 1), LookBlend.Normal, 1),
        _ => null,
    };
}
