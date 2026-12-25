using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Services.Design;

/// <summary>
/// A point of a path as the pen tool sees it: where it is, and its two handles. A handle at the point itself
/// means none, so a corner anchor has both handles at <see cref="At"/>.
/// </summary>
public readonly record struct Anchor(PointD At, PointD In, PointD Out)
{
    public static Anchor Corner(PointD at) => new(at, at, at);

    public bool HasHandles => In != At || Out != At;

    /// <summary>Whether the curve runs smoothly through it: both handles, in one line with the point between them.</summary>
    public bool IsSmooth
    {
        get
        {
            var (a, b) = (At - In, Out - At);
            var (la, lb) = (Math.Sqrt((a.X * a.X) + (a.Y * a.Y)), Math.Sqrt((b.X * b.X) + (b.Y * b.Y)));

            // Within about half a degree: handles are kept to the model's smallest length, so never quite exact.
            return la > 0 && lb > 0 && ((a.X * b.X) + (a.Y * b.Y)) / (la * lb) > 0.99996;
        }
    }

    public Anchor Map(Func<PointD, PointD> map) => new(map(At), map(In), map(Out));
}

/// <summary>One figure of a path as anchors, closed back to its first anchor or left open.</summary>
public sealed record AnchorFigure(IReadOnlyList<Anchor> Anchors, bool Closed);

/// <summary>Which part of an anchor the pointer holds.</summary>
public enum AnchorPart
{
    Point,
    In,
    Out,
}

/// <summary>An anchor of a path layer: the layer, the figure in its path, and the anchor's place in the figure.</summary>
public readonly record struct AnchorRef(LayerId Layer, int Figure, int Index);

/// <summary>A handle on show: whose it is, where its anchor is and where its end is, on the card.</summary>
public readonly record struct PathHandle(AnchorRef Anchor, AnchorPart Part, PointD From, PointD At);

/// <summary>What of a selected path is under the pointer.</summary>
public enum PathPart
{
    None,
    Handle,
    Anchor,

    /// <summary>The line or curve between two anchors.</summary>
    Segment,
}

/// <summary>
/// Paths as anchors and handles, and the pure edits the pen and direct selection tools make to them. Points
/// are in the path layer's own space unless a method says otherwise.
/// </summary>
public static class PathEdits
{
    // How far along a quarter circle's tangent its Bézier handles reach, as a fraction of the radius.
    private const double Kappa = 0.5522847498;

    /// <summary>
    /// A rectangle's or ellipse's outline as anchors in its own space, as Illustrator expands live shapes: a rectangle's
    /// four corners, clockwise from the top left (with rounded corners, two anchors to a corner, either end of its curve);
    /// an ellipse's top, right, bottom and left. Null for any other layer.
    /// </summary>
    public static AnchorFigure? ShapeAnchors(Layer layer) => layer switch
    {
        RectangleLayer r => RectangleAnchors(r.Width.Points, r.Height.Points, r.CornerRadius.Points),
        EllipseLayer e => EllipseAnchors(e.Width.Points, e.Height.Points),
        _ => null,
    };

    /// <summary>
    /// A rectangle or ellipse as a path layer that looks the same: same id, name, place, fill and outline, so its
    /// bindings, rules and show conditions carry on. Its points can then be moved, but its size and corners no longer
    /// edit as numbers. Null for any other layer.
    /// </summary>
    public static PathLayer? ToPathLayer(Layer layer) =>
        layer is ShapeLayer shape && ShapeAnchors(layer) is { } figure
            ? new PathLayer(shape.Id, shape.Name, shape.Transform, shape.Opacity, shape.Visible, shape.Locked, shape.Fill, shape.Stroke, ToPath([figure])) { Blend = shape.Blend }
            : null;

    private static AnchorFigure RectangleAnchors(double w, double h, double radius)
    {
        var r = Math.Clamp(radius, 0, Math.Min(w, h) / 2);
        if (r <= 0)
        {
            return new AnchorFigure([Anchor.Corner(new(0, 0)), Anchor.Corner(new(w, 0)), Anchor.Corner(new(w, h)), Anchor.Corner(new(0, h))], true);
        }

        var k = r * Kappa;

        // Either end of each corner's curve, its handle pointing round the corner; the straight sides between have none.
        return new AnchorFigure(
        [
            new(new(r, 0), new(r - k, 0), new(r, 0)),
            new(new(w - r, 0), new(w - r, 0), new(w - r + k, 0)),
            new(new(w, r), new(w, r - k), new(w, r)),
            new(new(w, h - r), new(w, h - r), new(w, h - r + k)),
            new(new(w - r, h), new(w - r + k, h), new(w - r, h)),
            new(new(r, h), new(r, h), new(r - k, h)),
            new(new(0, h - r), new(0, h - r + k), new(0, h - r)),
            new(new(0, r), new(0, r), new(0, r - k)),
        ], true);
    }

    private static AnchorFigure EllipseAnchors(double w, double h)
    {
        var (cx, cy, kx, ky) = (w / 2, h / 2, w / 2 * Kappa, h / 2 * Kappa);
        return new AnchorFigure(
        [
            new(new(cx, 0), new(cx - kx, 0), new(cx + kx, 0)),
            new(new(w, cy), new(w, cy - ky), new(w, cy + ky)),
            new(new(cx, h), new(cx + kx, h), new(cx - kx, h)),
            new(new(0, cy), new(0, cy + ky), new(0, cy - ky)),
        ], true);
    }

    /// <summary>The figures of a path as anchors.</summary>
    public static IReadOnlyList<AnchorFigure> Anchors(PathGeometry path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var figures = new List<AnchorFigure>();
        foreach (var figure in path.Figures)
        {
            var anchors = new List<Anchor> { Anchor.Corner(P(figure.Start)) };
            var segments = figure.Segments.ToList();

            // A closed figure whose last segment returns to the start: that segment is the closing one.
            var closingCurve = figure.Closed && segments.Count > 0 && segments[^1].To == figure.Start ? segments[^1] : null;
            if (closingCurve is not null)
            {
                segments.RemoveAt(segments.Count - 1);
            }

            foreach (var segment in segments)
            {
                if (segment is CubicSegment c)
                {
                    anchors[^1] = anchors[^1] with { Out = P(c.Control1) };
                    anchors.Add(new Anchor(P(c.To), P(c.Control2), P(c.To)));
                }
                else
                {
                    anchors.Add(Anchor.Corner(P(segment.To)));
                }
            }

            if (closingCurve is CubicSegment closing)
            {
                anchors[^1] = anchors[^1] with { Out = P(closing.Control1) };
                anchors[0] = anchors[0] with { In = P(closing.Control2) };
            }

            figures.Add(new AnchorFigure(anchors, figure.Closed));
        }

        return figures;
    }

    /// <summary>A path made of anchor figures: straight lines between anchors without handles, curves otherwise.</summary>
    public static PathGeometry ToPath(IEnumerable<AnchorFigure> figures, FillRule fillRule = FillRule.NonZero)
    {
        ArgumentNullException.ThrowIfNull(figures);
        var result = new List<PathFigure>();
        foreach (var figure in figures.Where(f => f.Anchors.Count > 0))
        {
            var a = figure.Anchors;
            var segments = new List<PathSegment>();
            for (var i = 1; i < a.Count; i++)
            {
                segments.Add(Segment(a[i - 1], a[i]));
            }

            if (figure.Closed && a.Count > 1 && (a[^1].Out != a[^1].At || a[0].In != a[0].At))
            {
                segments.Add(Segment(a[^1], a[0]));
            }

            result.Add(new PathFigure(L(a[0].At), [.. segments], figure.Closed));
        }

        return new PathGeometry([.. result], fillRule);
    }

    /// <summary>
    /// A new path layer through <paramref name="anchors"/>, given on the card. The layer sits at the top-left of
    /// the anchors, so its own points start near zero.
    /// </summary>
    public static PathLayer NewPath(string name, IReadOnlyList<Anchor> anchors, bool closed, Paint? fill, Stroke? stroke)
    {
        ArgumentNullException.ThrowIfNull(anchors);
        var box = RectD.Around(anchors.Select(a => a.At));
        var origin = new PointD(box.X, box.Y);
        var local = anchors.Select(a => a.Map(p => p - origin)).ToList();
        return new PathLayer(LayerId.New(), name, Transform.At(Pt(origin.X), Pt(origin.Y)), 1, true, false, fill, stroke,
            ToPath([new AnchorFigure(local, closed)]));
    }

    /// <summary>
    /// Moves one part of an anchor to <paramref name="to"/>. Moving the point carries its handles along. Moving a
    /// handle of a smooth anchor turns the other handle to stay opposite, keeping its length, unless
    /// <paramref name="independent"/> (Alt in Illustrator) breaks them apart. At a corner whose handles already go their
    /// own ways, only the one moved moves.
    /// </summary>
    public static Template MoveAnchor(Template template, AnchorRef anchor, AnchorPart part, PointD to, bool independent = false) =>
        Edit(template, anchor.Layer, figures =>
        {
            var list = figures[anchor.Figure].Anchors.ToList();
            var a = list[anchor.Index];
            list[anchor.Index] = part switch
            {
                AnchorPart.Point => a.Map(p => p + (to - a.At)),
                AnchorPart.In => a with { In = to, Out = independent || !a.IsSmooth ? a.Out : Opposite(a.At, to, a.Out) },
                _ => a with { Out = to, In = independent || !a.IsSmooth ? a.In : Opposite(a.At, to, a.In) },
            };
            figures[anchor.Figure] = figures[anchor.Figure] with { Anchors = list };
        });

    /// <summary>
    /// Bends segment <paramref name="segment"/> (from anchor <c>segment</c> to the next) so the point at
    /// <paramref name="t"/> (0–1) along it moves by (<paramref name="dx"/>, <paramref name="dy"/>), in the layer's space. The
    /// anchors stay: their handles on this segment move, the nearer one most, and the curve stays smooth through a smooth
    /// anchor unless <paramref name="independent"/>. A straight segment becomes a curve.
    /// </summary>
    public static Template BendSegment(Template template, LayerId layer, int figure, int segment, double t, double dx, double dy, bool independent = false) =>
        Edit(template, layer, figures =>
        {
            var list = figures[figure].Anchors.ToList();
            var next = (segment + 1) % list.Count;
            var (a, b) = (list[segment], list[next]);
            var (p1, p2) = a.Out == a.At && b.In == b.At ? (Lerp(a.At, b.At, 1.0 / 3), Lerp(a.At, b.At, 2.0 / 3)) : (a.Out, b.In);

            // How much of the pull the far handle takes: none near this end, all near the other, evenly in the middle.
            t = Math.Clamp(t, 0.05, 0.95);
            var far = t switch
            {
                <= 1.0 / 6 => 0,
                <= 0.5 => Math.Pow(((6 * t) - 1) / 2, 3) / 2,
                <= 5.0 / 6 => ((1 - Math.Pow(((6 * (1 - t)) - 1) / 2, 3)) / 2) + 0.5,
                _ => 1,
            };

            // Together these move the point at t by exactly (dx, dy): the handles' weights there are 3t(1−t)² and 3t²(1−t).
            var (near, away) = ((1 - far) / (3 * t * (1 - t) * (1 - t)), far / (3 * t * t * (1 - t)));
            p1 = new PointD(p1.X + (dx * near), p1.Y + (dy * near));
            p2 = new PointD(p2.X + (dx * away), p2.Y + (dy * away));
            list[segment] = a with { Out = p1, In = !independent && a.IsSmooth ? Opposite(a.At, p1, a.In) : a.In };
            list[next] = b with { In = p2, Out = !independent && b.IsSmooth ? Opposite(b.At, p2, b.Out) : b.Out };
            figures[figure] = figures[figure] with { Anchors = list };
        });

    /// <summary>Puts a new anchor on segment <paramref name="segment"/> (from anchor <c>segment</c> to the next) at <paramref name="t"/> (0–1), keeping the shape.</summary>
    public static Template AddAnchor(Template template, LayerId layer, int figure, int segment, double t) =>
        Edit(template, layer, figures =>
        {
            var list = figures[figure].Anchors.ToList();
            var (a, b) = (list[segment], list[(segment + 1) % list.Count]);
            Anchor added;
            if (!a.HasHandles && !b.HasHandles)
            {
                added = Anchor.Corner(Lerp(a.At, b.At, t));
            }
            else
            {
                // De Casteljau: split the curve in two at t.
                var (p0, p1, p2, p3) = (a.At, a.Out, b.In, b.At);
                var (q0, q1, q2) = (Lerp(p0, p1, t), Lerp(p1, p2, t), Lerp(p2, p3, t));
                var (r0, r1) = (Lerp(q0, q1, t), Lerp(q1, q2, t));
                added = new Anchor(Lerp(r0, r1, t), r0, r1);
                list[segment] = a with { Out = q0 };
                list[(segment + 1) % list.Count] = b with { In = q2 };
            }

            list.Insert(segment + 1, added);
            figures[figure] = figures[figure] with { Anchors = list };
        });

    /// <summary>
    /// Removes an anchor. A figure left with fewer than two anchors goes; a path left with no figures is deleted.
    /// </summary>
    public static Template DeleteAnchor(Template template, AnchorRef anchor)
    {
        ArgumentNullException.ThrowIfNull(template);
        var layer = Path(template, anchor.Layer);
        var figures = Anchors(layer.Path).ToList();
        var list = figures[anchor.Figure].Anchors.ToList();
        list.RemoveAt(anchor.Index);
        if (list.Count < 2)
        {
            figures.RemoveAt(anchor.Figure);
        }
        else
        {
            figures[anchor.Figure] = figures[anchor.Figure] with { Anchors = list };
        }

        return figures.Count == 0
            ? template.RemoveLayer(anchor.Layer)
            : template.UpdateLayer(anchor.Layer, _ => layer with { Path = ToPath(figures, layer.Path.FillRule) });
    }

    /// <summary>
    /// Deletes several anchors at once. A figure left with fewer than two anchors goes, and a path left with no figures
    /// goes too.
    /// </summary>
    public static Template DeleteAnchors(Template template, IEnumerable<AnchorRef> anchors)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(anchors);
        foreach (var byLayer in anchors.GroupBy(a => a.Layer))
        {
            var layer = Path(template, byLayer.Key);
            var figures = Anchors(layer.Path)
                .Select((figure, f) => figure with { Anchors = [.. figure.Anchors.Where((_, i) => !byLayer.Contains(new AnchorRef(byLayer.Key, f, i)))] })
                .Where(figure => figure.Anchors.Count >= 2)
                .ToList();
            template = figures.Count == 0
                ? template.RemoveLayer(layer.Id)
                : template.UpdateLayer(layer.Id, _ => layer with { Path = ToPath(figures, layer.Path.FillRule) });
        }

        return template;
    }

    /// <summary>Moves anchors of one path, handles and all, through <paramref name="map"/> (in the layer's space).</summary>
    public static Template MapAnchors(Template template, LayerId layer, IEnumerable<AnchorRef> anchors, Func<PointD, PointD> map)
    {
        var refs = anchors.Where(a => a.Layer == layer).ToHashSet();
        return Edit(template, layer, figures =>
        {
            for (var f = 0; f < figures.Count; f++)
            {
                var index = f;
                figures[f] = figures[f] with { Anchors = [.. figures[f].Anchors.Select((a, i) => refs.Contains(new AnchorRef(layer, index, i)) ? a.Map(map) : a)] };
            }
        });
    }

    /// <summary>A figure drawn the other way round: the same shape, its anchors in reverse with their handles swapped.</summary>
    public static AnchorFigure Reverse(AnchorFigure figure)
    {
        ArgumentNullException.ThrowIfNull(figure);
        return figure with { Anchors = [.. figure.Anchors.Reverse().Select(a => new Anchor(a.At, a.Out, a.In))] };
    }

    /// <summary>Puts <paramref name="figure"/> (in the layer's space) in place of figure <paramref name="index"/> of a path.</summary>
    public static Template ReplaceFigure(Template template, LayerId layer, int index, AnchorFigure figure) =>
        Edit(template, layer, figures => figures[index] = figure);

    /// <summary>Takes figure <paramref name="index"/> out of a path; the path goes when it was its last.</summary>
    public static Template RemoveFigure(Template template, LayerId layer, int index)
    {
        ArgumentNullException.ThrowIfNull(template);
        var path = Path(template, layer);
        var figures = Anchors(path.Path).ToList();
        figures.RemoveAt(index);
        return figures.Count == 0
            ? template.RemoveLayer(layer)
            : template.UpdateLayer(layer, _ => path with { Path = ToPath(figures, path.Path.FillRule) });
    }

    /// <summary>
    /// Illustrator's Anchor Point tool: with no <paramref name="handle"/>, the anchor becomes a corner (its handles
    /// go); with one (in the layer's space), it becomes smooth, the handle ahead there and the one behind opposite.
    /// </summary>
    public static Template Convert(Template template, AnchorRef anchor, PointD? handle) =>
        Edit(template, anchor.Layer, figures =>
        {
            var list = figures[anchor.Figure].Anchors.ToList();
            var at = list[anchor.Index].At;
            list[anchor.Index] = handle is { } h ? new Anchor(at, new PointD((2 * at.X) - h.X, (2 * at.Y) - h.Y), h) : Anchor.Corner(at);
            figures[anchor.Figure] = figures[anchor.Figure] with { Anchors = list };
        });

    /// <summary>The anchor at <paramref name="point"/> (in the layer's space), if one is within <paramref name="reach"/>.</summary>
    public static (int Figure, int Index)? AnchorAt(PathGeometry path, PointD point, double reach)
    {
        var figures = Anchors(path);
        for (var f = 0; f < figures.Count; f++)
        {
            for (var i = 0; i < figures[f].Anchors.Count; i++)
            {
                if (Distance(figures[f].Anchors[i].At, point) <= reach)
                {
                    return (f, i);
                }
            }
        }

        return null;
    }

    /// <summary>The segment passing within <paramref name="reach"/> of <paramref name="point"/>, and where along it (0–1).</summary>
    public static (int Figure, int Segment, double T)? SegmentAt(PathGeometry path, PointD point, double reach) => SegmentAt(Anchors(path), point, reach);

    /// <summary>The segment of <paramref name="figures"/> passing within <paramref name="reach"/> of <paramref name="point"/>, in their space.</summary>
    public static (int Figure, int Segment, double T)? SegmentAt(IReadOnlyList<AnchorFigure> figures, PointD point, double reach)
    {
        ArgumentNullException.ThrowIfNull(figures);
        const int Steps = 48;
        (int, int, double)? best = null;
        var bestDistance = reach;
        for (var f = 0; f < figures.Count; f++)
        {
            var a = figures[f].Anchors;
            var count = figures[f].Closed ? a.Count : a.Count - 1;
            for (var s = 0; s < count; s++)
            {
                var (from, to) = (a[s], a[(s + 1) % a.Count]);
                for (var k = 1; k < Steps; k++)
                {
                    var t = (double)k / Steps;
                    var d = Distance(PointOn(from, to, t), point);
                    if (d <= bestDistance)
                    {
                        (best, bestDistance) = ((f, s, t), d);
                    }
                }
            }
        }

        return best;
    }

    /// <summary>The point at <paramref name="t"/> along the segment from one anchor to the next.</summary>
    public static PointD PointOn(Anchor from, Anchor to, double t)
    {
        if (from.Out == from.At && to.In == to.At)
        {
            return Lerp(from.At, to.At, t); // a straight line, evenly along it
        }

        var u = 1 - t;
        var (p0, p1, p2, p3) = (from.At, from.Out, to.In, to.At);
        return new PointD(
            (u * u * u * p0.X) + (3 * u * u * t * p1.X) + (3 * u * t * t * p2.X) + (t * t * t * p3.X),
            (u * u * u * p0.Y) + (3 * u * u * t * p1.Y) + (3 * u * t * t * p2.Y) + (t * t * t * p3.Y));
    }

    /// <summary>The path scaled by (<paramref name="sx"/>, <paramref name="sy"/>) about its own origin.</summary>
    public static PathGeometry Scale(PathGeometry path, double sx, double sy)
    {
        ArgumentNullException.ThrowIfNull(path);
        LengthPoint S(LengthPoint p) => new(Pt(p.X.Points * sx), Pt(p.Y.Points * sy));
        return path with
        {
            Figures = [.. path.Figures.Select(f => f with
            {
                Start = S(f.Start),
                Segments = [.. f.Segments.Select(s => s switch
                {
                    CubicSegment c => new CubicSegment(S(c.Control1), S(c.Control2), S(c.To)),
                    _ => (PathSegment)new LineSegment(S(s.To)),
                })],
            })],
        };
    }

    private static Template Edit(Template template, LayerId id, Action<List<AnchorFigure>> edit)
    {
        ArgumentNullException.ThrowIfNull(template);
        var layer = Path(template, id);
        var figures = Anchors(layer.Path).ToList();
        edit(figures);
        return template.UpdateLayer(id, _ => layer with { Path = ToPath(figures, layer.Path.FillRule) });
    }

    private static PathLayer Path(Template template, LayerId id) =>
        template.FindLayer(id) as PathLayer ?? throw new InvalidOperationException($"Layer {id} isn't a path.");

    private static PathSegment Segment(Anchor from, Anchor to) =>
        from.Out == from.At && to.In == to.At ? new LineSegment(L(to.At)) : new CubicSegment(L(from.Out), L(to.In), L(to.At));

    // The handle opposite `moved` across `at`, as long as `other` was.
    private static PointD Opposite(PointD at, PointD moved, PointD other)
    {
        var length = Distance(at, other);
        var away = at - moved;
        var d = Distance(at, moved);
        return d == 0 ? other : new PointD(at.X + (away.X / d * length), at.Y + (away.Y / d * length));
    }

    private static PointD Lerp(PointD a, PointD b, double t) => new(a.X + ((b.X - a.X) * t), a.Y + ((b.Y - a.Y) * t));

    private static double Distance(PointD a, PointD b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));

    private static PointD P(LengthPoint p) => new(p.X.Points, p.Y.Points);

    private static LengthPoint L(PointD p) => new(Pt(p.X), Pt(p.Y));

    private static Length Pt(double v) => Length.From(v, LengthUnit.Point);
}
