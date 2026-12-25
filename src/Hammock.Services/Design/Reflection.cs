using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>Which way a reflection goes.</summary>
public enum ReflectAcross
{
    /// <summary>Left becomes right.</summary>
    LeftRight,

    /// <summary>Top becomes bottom.</summary>
    TopBottom,
}

/// <summary>
/// Reflecting layers. Shapes are reflected in their points and gradients, not by a negative scale: their looks are lit in the
/// layer's own space, so the light still falls from the project's side, and points and handles keep working as on any path.
/// Pictures and card art do flip. Text goes where its reflection would be, and still reads.
/// </summary>
public static class Reflection
{
    /// <summary>
    /// Reflects layers about <paramref name="centre"/> on the card. Refuses, with <see cref="InvalidOperationException"/>, a
    /// layer whose group would skew it.
    /// </summary>
    public static Template Reflect(Template template, IEnumerable<LayerId> ids, ReflectAcross across, PointD centre)
    {
        ArgumentNullException.ThrowIfNull(template);
        var onCard = across == ReflectAcross.LeftRight ? new Affine(-1, 0, 0, 1, 2 * centre.X, 0) : new Affine(1, 0, 0, -1, 0, 2 * centre.Y);
        var paints = new Dictionary<LayerId, Affine>();
        var result = template;
        foreach (var id in TemplateEdits.Outermost(template, ids))
        {
            var parent = LayerGeometry.ParentToCard(template, id);
            var inParent = parent.Invert() is { } back ? parent.Then(onCard).Then(back) : onCard;
            result = result.UpdateLayer(id, l => Reflect(l, inParent, across, paints));
        }

        // A gradient that a variant rule gives a reflected shape runs the other way too.
        return result with
        {
            Rules = [.. result.Rules.Select(r => r with
            {
                Changes = [.. r.Changes.Select(c => !paints.TryGetValue(c.Layer, out var flip) ? c : c switch
                {
                    SetFill { Fill: { } fill } f => f with { Fill = Reflect(fill, flip) },
                    SetStrokePaint s => s with { Paint = Reflect(s.Paint, flip) },
                    _ => c,
                })],
            })],
        };
    }

    /// <summary>Copies layers, each just above its original, and reflects the copies about the middle of the card.</summary>
    public static (Template Template, IReadOnlyList<LayerId> Copies) Copy(Template template, IEnumerable<LayerId> ids, ReflectAcross across, Func<string, string> copyName)
    {
        var (result, copies) = LayerPanelEdits.Duplicate(template, ids, copyName);
        var middle = new PointD(template.Size.Width.Points / 2, template.Size.Height.Points / 2);
        return (Reflect(result, copies, across, middle), copies);
    }

    /// <summary>The middle of what <paramref name="ids"/> cover on the card: what they flip in place about.</summary>
    public static PointD CentreOf(Template template, IEnumerable<LayerId> ids) =>
        TemplateEdits.Outermost(template, ids).Select(id => LayerGeometry.CardBounds(template, id)).Aggregate((a, b) => a.Union(b)).Centre;

    // `reflection` is in the space the layer is placed in. Where the layer would come out as a mirror image, its own space is
    // flipped once more (`flip`), so its transform stays an ordinary one, and its content is reflected in its place.
    private static Layer Reflect(Layer layer, Affine reflection, ReflectAcross across, Dictionary<LayerId, Affine> paints)
    {
        var placed = Affine.Of(layer.Transform).Then(reflection);
        if (placed.Determinant > 0)
        {
            return layer with { Transform = Place(placed) }; // it was a mirror image, as imported drawings can be: now it isn't
        }

        var box = LayerGeometry.LocalBounds(layer);
        var flip = (layer, across) switch
        {
            (PathLayer or GroupLayer, ReflectAcross.LeftRight) => Affine.Scale(-1, 1),
            (PathLayer or GroupLayer, _) => Affine.Scale(1, -1),
            (_, ReflectAcross.LeftRight) => new Affine(-1, 0, 0, 1, (2 * box.X) + box.Width, 0),
            _ => new Affine(1, 0, 0, -1, 0, (2 * box.Y) + box.Height),
        };
        if (layer is ImageLayer or ArtFrameLayer)
        {
            // What a picture shows can only be flipped by its scale.
            var picture = Place((across == ReflectAcross.LeftRight ? Affine.Scale(-1, 1) : Affine.Scale(1, -1)).Then(placed));
            return layer with
            {
                Transform = across == ReflectAcross.LeftRight ? picture with { ScaleX = -picture.ScaleX } : picture with { ScaleY = -picture.ScaleY },
            };
        }

        var moved = layer with { Transform = Place(flip.Then(placed)) };
        if (moved is ShapeLayer shape)
        {
            paints[layer.Id] = flip;
            moved = shape with
            {
                Fill = shape.Fill is { } fill ? Reflect(fill, flip) : null,
                Stroke = shape.Stroke is { } stroke ? stroke with { Paint = Reflect(stroke.Paint, flip) } : null,
            };
        }

        return moved switch
        {
            PathLayer p => p with { Path = PathEdits.Scale(p.Path, flip.M11, flip.M22) },
            GroupLayer g => g with { Layers = [.. g.Layers.Select(l => Reflect(l, flip, across, paints))] },
            _ => moved,
        };
    }

    private static Transform Place(Affine m) =>
        TemplateEdits.Decompose(m) ?? throw new InvalidOperationException("This layer would have to be skewed to be reflected inside its group.");

    private static Paint Reflect(Paint paint, Affine flip)
    {
        LengthPoint Map(LengthPoint p)
        {
            var at = flip.Apply(new PointD(p.X.Points, p.Y.Points));
            return new LengthPoint(LengthOf(at.X), LengthOf(at.Y));
        }

        return paint switch
        {
            LinearGradient l => l with { Start = Map(l.Start), End = Map(l.End) },
            RadialGradient r => r with { Centre = Map(r.Centre) },
            _ => paint,
        };
    }

    private static Model.Units.Length LengthOf(double points) => Model.Units.Length.Point((decimal)points);
}
