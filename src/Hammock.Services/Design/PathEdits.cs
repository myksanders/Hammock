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

/// <summary>A line or curve of a path layer: the layer, the figure in its path, and the anchor it runs from (to the next).</summary>
public readonly record struct SegmentRef(LayerId Layer, int Figure, int Index);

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
/// are in the path layer's own space unless a method says otherwise. A rectangle or ellipse can be given wherever a path
/// can: the edit makes it a path that looks the same (ADR 0052), so undoing the edit brings the live shape back.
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
            ? new PathLayer(shape.Id, shape.Name, shape.Transform, shape.Opacity, shape.Visible, shape.Locked, shape.Fill, shape.Stroke, ToPath([figure])) { Blend = shape.Blend, Finish = shape.Finish, LetsFinishesThrough = shape.LetsFinishesThrough }
            : null;

    /// <summary>
    /// The figures of a layer whose points can be edited: a path's own, or a rectangle's or ellipse's as the path it would
    /// become, with the same places for the same anchors. Null for any other layer.
    /// </summary>
    public static IReadOnlyList<AnchorFigure>? AnchorsOf(Layer? layer) => layer switch
    {
        PathLayer path => Anchors(path.Path),
        not null when ShapeAnchors(layer) is { } figure => [figure],
        _ => null,
    };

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
            list[anchor.Index] = Move(list[anchor.Index], part, to, independent);
            figures[anchor.Figure] = figures[anchor.Figure] with { Anchors = list };
        });

    /// <summary>One anchor with a part of it moved, as <see cref="MoveAnchor"/> does.</summary>
    public static Anchor Move(Anchor a, AnchorPart part, PointD to, bool independent = false) => part switch
    {
        AnchorPart.Point => a.Map(p => p + (to - a.At)),
        AnchorPart.In => a with { In = to, Out = independent || !a.IsSmooth ? a.Out : Opposite(a.At, to, a.Out) },
        _ => a with { Out = to, In = independent || !a.IsSmooth ? a.In : Opposite(a.At, to, a.In) },
    };

    /// <summary>
    /// Bends segment <paramref name="segment"/> (from anchor <c>segment</c> to the next) so the point at
    /// <paramref name="t"/> (0–1) along it moves by (<paramref name="dx"/>, <paramref name="dy"/>), in the layer's space. The
    /// anchors stay: their handles on this segment move, the nearer one most, and the curve stays smooth through a smooth
    /// anchor unless <paramref name="independent"/>. A straight segment becomes a curve.
    /// </summary>
    public static Template BendSegment(Template template, LayerId layer, int figure, int segment, double t, double dx, double dy, bool independent = false) =>
        Edit(template, layer, figures =>
        {
            var before = figures[figure];
            var bent = Bend(before, segment, t, dx, dy, independent);

            // Where a symmetrical path runs smoothly through its axis, it still does.
            var mirror = Path(template, layer).Mirror;
            figures[figure] = bent with
            {
                Anchors = [.. bent.Anchors.Select((a, i) => PathSymmetry.SeamAt(mirror, before, i) is var (axis, _) && !independent
                    && before.Anchors[i] is { HasHandles: true } was && was.Map(p => PathSymmetry.Square(axis, was.At, p)) == was
                        ? a.Map(p => PathSymmetry.Square(axis, a.At, p))
                        : a)],
            };
        });

    /// <summary>A figure with one segment bent, as <see cref="BendSegment"/> does.</summary>
    public static AnchorFigure Bend(AnchorFigure figure, int segment, double t, double dx, double dy, bool independent = false)
    {
        ArgumentNullException.ThrowIfNull(figure);
        var list = figure.Anchors.ToList();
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
        return figure with { Anchors = list };
    }

    /// <summary>Puts a new anchor on segment <paramref name="segment"/> (from anchor <c>segment</c> to the next) at <paramref name="t"/> (0–1), keeping the shape.</summary>
    public static Template AddAnchor(Template template, LayerId layer, int figure, int segment, double t) =>
        Edit(template, layer, figures => figures[figure] = Add(figures[figure], segment, t));

    /// <summary>A figure with a new anchor on one of its segments, the same shape.</summary>
    public static AnchorFigure Add(AnchorFigure figure, int segment, double t)
    {
        ArgumentNullException.ThrowIfNull(figure);
        var list = figure.Anchors.ToList();
        var (a, b) = (list[segment], list[(segment + 1) % list.Count]);
        Anchor added;
        if (a.Out == a.At && b.In == b.At)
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
        return figure with { Anchors = list };
    }

    /// <summary>
    /// Removes an anchor, joining its neighbours (the pen's −). A figure left with fewer than two anchors goes; a path left
    /// with no figures is deleted.
    /// </summary>
    public static Template DeleteAnchor(Template template, AnchorRef anchor) => DeleteAnchors(template, [anchor]);

    /// <summary>
    /// Removes several anchors at once, joining what is either side of them, so the path stays whole (Remove Points). A
    /// figure left with fewer than two anchors goes, and a path left with no figures goes too. A symmetrical path without the
    /// point on its axis runs straight on to its other side.
    /// </summary>
    public static Template DeleteAnchors(Template template, IEnumerable<AnchorRef> anchors)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(anchors);
        foreach (var byLayer in anchors.GroupBy(a => a.Layer))
        {
            var layer = Path(template, byLayer.Key);
            var figures = Anchors(layer.Path)
                .Select((figure, f) => Left(layer.Mirror, figure, [.. byLayer.Where(a => a.Figure == f).Select(a => a.Index)]))
                .Where(figure => figure.Anchors.Count >= 2)
                .ToList();
            template = figures.Count == 0
                ? template.RemoveLayer(layer.Id)
                : template.UpdateLayer(layer.Id, _ => layer with { Path = ToPath(figures, layer.Path.FillRule) });
        }

        return template;
    }

    // A figure without some of its anchors, still joined to its reflection where it was.
    private static AnchorFigure Left(PathMirror? mirror, AnchorFigure figure, HashSet<int> gone)
    {
        var left = figure with { Anchors = [.. figure.Anchors.Where((_, i) => !gone.Contains(i))] };
        if (left.Anchors.Count == 0)
        {
            return left;
        }

        var last = figure.Anchors.Count - 1;
        if (gone.Contains(last) && PathSymmetry.SeamAt(mirror, figure, last) is var (axis, at))
        {
            left = PathSymmetry.Reseamed(left, false, axis, at);
        }

        return gone.Contains(0) && PathSymmetry.SeamAt(mirror, figure, 0) is var (first, place) ? PathSymmetry.Reseamed(left, true, first, place) : left;
    }

    /// <summary>
    /// Deletes anchors with the lines they join, and lines on their own, as Illustrator's Delete: a closed path opens there,
    /// and an open one falls into pieces. A piece of one anchor goes. The pieces of a path that was one figure become
    /// layers of their own, as <see cref="Cut"/>'s do.
    /// </summary>
    public static Template DeleteParts(Template template, IReadOnlyCollection<AnchorRef> anchors, IReadOnlyCollection<SegmentRef> segments)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(anchors);
        ArgumentNullException.ThrowIfNull(segments);
        foreach (var id in anchors.Select(a => a.Layer).Concat(segments.Select(s => s.Layer)).Distinct().ToList())
        {
            var layer = Path(template, id);
            var figures = Anchors(layer.Path);
            var pieces = figures.SelectMany((figure, f) => Without(
                figure,
                [.. anchors.Where(a => a.Layer == id && a.Figure == f).Select(a => a.Index)],
                [.. segments.Where(s => s.Layer == id && s.Figure == f).Select(s => s.Index)]));
            template = InPieces(template, layer, [.. pieces], figures.Count == 1);
        }

        return template;
    }

    /// <summary>
    /// Cuts paths at anchors (Illustrator's Scissors): a closed path opens there, and an open one comes apart, each side with
    /// an end at the cut. The two sides of a path that was one figure become layers of their own, the second just above, with the
    /// same look, links and rules; a path of several figures, or one that masks a group, keeps its pieces in one layer. An open
    /// path's own ends can't be cut.
    /// </summary>
    public static Template Cut(Template template, IReadOnlyCollection<AnchorRef> anchors)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(anchors);
        foreach (var id in anchors.Select(a => a.Layer).Distinct().ToList())
        {
            var layer = Path(template, id);
            var figures = Anchors(layer.Path);
            var pieces = figures.SelectMany((figure, f) => CutAt(figure, [.. anchors.Where(a => a.Layer == id && a.Figure == f).Select(a => a.Index)])).ToList();
            if (!pieces.SequenceEqual(figures))
            {
                template = InPieces(template, layer, pieces, figures.Count == 1);
            }
        }

        return template;
    }

    // What is left of a figure without some of its anchors and segments: itself when nothing goes, otherwise open runs.
    internal static List<AnchorFigure> Without(AnchorFigure figure, HashSet<int> anchors, HashSet<int> segments)
    {
        var count = figure.Anchors.Count;
        bool Gone(int segment) => segments.Contains(segment) || anchors.Contains(segment) || anchors.Contains((segment + 1) % count);
        var first = Enumerable.Range(0, figure.Closed ? count : count - 1).Where(Gone).Select(s => (int?)s).FirstOrDefault();
        if (first is null)
        {
            return [figure];
        }

        var start = figure.Closed ? first.Value + 1 : 0;
        var pieces = new List<AnchorFigure>();
        var run = new List<Anchor>();
        for (var k = 0; k < count; k++)
        {
            var i = (start + k) % count;
            if (!anchors.Contains(i))
            {
                run.Add(figure.Anchors[i]);
            }

            if (k == count - 1 || Gone(i))
            {
                if (run.Count >= 2)
                {
                    pieces.Add(new AnchorFigure(run, false));
                }

                run = [];
            }
        }

        return pieces;
    }

    private static IReadOnlyList<AnchorFigure> CutAt(AnchorFigure figure, HashSet<int> at)
    {
        var count = figure.Anchors.Count;
        var cuts = at.Where(i => figure.Closed || (i > 0 && i < count - 1)).Order().ToList();
        if (cuts.Count == 0)
        {
            return [figure];
        }

        // A closed figure is walked from its first cut round to it again; an open one from end to end.
        var walk = figure.Closed ? [.. figure.Anchors.Skip(cuts[0]), .. figure.Anchors.Take(cuts[0] + 1)] : figure.Anchors;
        var places = figure.Closed ? [.. cuts.Select(c => c - cuts[0]), count] : (List<int>)[0, .. cuts, count - 1];
        return [.. places.Zip(places.Skip(1), (from, to) => new AnchorFigure([.. walk.Skip(from).Take(to - from + 1)], false))];
    }

    // A layer's path in pieces: in the layer, or (apart) the first in it and each other in a copy just above.
    private static Template InPieces(Template template, PathLayer layer, List<AnchorFigure> pieces, bool apart)
    {
        if (pieces.Count == 0)
        {
            return template.RemoveLayer(layer.Id);
        }

        var masks = template.ParentOf(layer.Id) is GroupLayer { Clips: true } group && group.Layers[0].Id == layer.Id;
        if (!apart || masks || pieces.Count == 1)
        {
            return template.UpdateLayer(layer.Id, _ => layer with { Path = ToPath(pieces, layer.Path.FillRule) });
        }

        template = template.UpdateLayer(layer.Id, _ => layer with { Path = ToPath([pieces[0]], layer.Path.FillRule) });
        foreach (var piece in pieces.Skip(1).Reverse())
        {
            (template, var copies) = LayerPanelEdits.Duplicate(template, [layer.Id], name => name);
            template = template.UpdateLayer(copies[0], l => (PathLayer)l with { Path = ToPath([piece], layer.Path.FillRule) });
        }

        return template;
    }

    /// <summary>
    /// Makes anchors smooth (Illustrator's Convert to Smooth): handles that go their own ways turn into line, keeping their
    /// lengths; a lone handle gets a partner opposite; an anchor with none gets a pair along the line between its
    /// neighbours, a third of the way to each.
    /// </summary>
    public static Template Smooth(Template template, IReadOnlyCollection<AnchorRef> anchors) =>
        EditAnchors(template, anchors, (mirror, figure, i) => PathSymmetry.SeamAt(mirror, figure, i) is var (axis, _) ? SmoothSeam(figure, i, axis) : Smoothed(figure, i));

    // A symmetrical path's point on its axis: smooth when its handle is square to that.
    private static Anchor SmoothSeam(AnchorFigure figure, int index, MirrorAxes axis)
    {
        var a = figure.Anchors[index];
        var ahead = index == 0;
        var next = figure.Anchors[ahead ? 1 : index - 1].At;
        var handle = ahead ? a.Out : a.In;
        var length = handle != a.At ? Distance(a.At, handle) : Distance(a.At, next) / 3;
        var square = Unit(a.At, PathSymmetry.Square(axis, a.At, next));
        var to = new PointD(a.At.X + (square.X * length), a.At.Y + (square.Y * length));
        return ahead ? new Anchor(a.At, a.At, to) : new Anchor(a.At, to, a.At);
    }

    /// <summary>Makes anchors corners: their handles go (Illustrator's Convert to Corner).</summary>
    public static Template Corner(Template template, IReadOnlyCollection<AnchorRef> anchors) =>
        EditAnchors(template, anchors, (_, figure, i) => Anchor.Corner(figure.Anchors[i].At));

    private static Template EditAnchors(Template template, IReadOnlyCollection<AnchorRef> anchors, Func<PathMirror?, AnchorFigure, int, Anchor> edit)
    {
        ArgumentNullException.ThrowIfNull(anchors);
        foreach (var layer in anchors.Select(a => a.Layer).Distinct())
        {
            var mirror = Path(template, layer).Mirror;
            template = Edit(template, layer, figures =>
            {
                for (var f = 0; f < figures.Count; f++)
                {
                    var (index, figure) = (f, figures[f]);
                    figures[f] = figure with { Anchors = [.. figure.Anchors.Select((a, i) => anchors.Contains(new AnchorRef(layer, index, i)) ? edit(mirror, figure, i) : a)] };
                }
            });
        }

        return template;
    }

    private static Anchor Smoothed(AnchorFigure figure, int index)
    {
        var a = figure.Anchors[index];
        if (a.IsSmooth)
        {
            return a;
        }

        var (behind, ahead) = (Distance(a.At, a.In), Distance(a.At, a.Out));
        PointD along;
        if (behind > 0 && ahead > 0)
        {
            along = Unit(a.At, a.Out) - Unit(a.At, a.In);
        }
        else if (behind > 0 || ahead > 0)
        {
            along = ahead > 0 ? Unit(a.At, a.Out) : Unit(a.In, a.At);
            behind = ahead = Math.Max(behind, ahead);
        }
        else
        {
            var count = figure.Anchors.Count;
            var previous = figure.Closed || index > 0 ? figure.Anchors[(index + count - 1) % count].At : a.At;
            var next = figure.Closed || index < count - 1 ? figure.Anchors[(index + 1) % count].At : a.At;
            along = next - previous;
            (behind, ahead) = (Distance(a.At, previous) / 3, Distance(a.At, next) / 3);
        }

        var length = Distance(default, along);
        if (length < 1e-9)
        {
            // Handles or neighbours on one side of it, on the same line: the curve turns round square to them.
            var toward = ahead > 0 && a.Out != a.At ? Unit(a.At, a.Out) : Unit(a.At, figure.Anchors[(index + 1) % figure.Anchors.Count].At);
            (along, length) = (new PointD(-toward.Y, toward.X), 1);
        }

        var (x, y) = (along.X / length, along.Y / length);
        return new Anchor(a.At, new PointD(a.At.X - (x * behind), a.At.Y - (y * behind)), new PointD(a.At.X + (x * ahead), a.At.Y + (y * ahead)));
    }

    private static PointD Unit(PointD from, PointD to)
    {
        var d = Distance(from, to);
        return d == 0 ? default : new PointD((to.X - from.X) / d, (to.Y - from.Y) / d);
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
    /// go); with one (in the layer's space), it becomes smooth, the handle ahead there and the one behind opposite. On a
    /// symmetrical path's axis, smooth is square to it, whichever way the handle is pulled.
    /// </summary>
    public static Template Convert(Template template, AnchorRef anchor, PointD? handle) =>
        Edit(template, anchor.Layer, figures =>
        {
            var list = figures[anchor.Figure].Anchors.ToList();
            var at = list[anchor.Index].At;
            var figure = figures[anchor.Figure];
            if (handle is { } pulled && PathSymmetry.SeamAt(Path(template, anchor.Layer).Mirror, figure, anchor.Index) is var (axis, place))
            {
                var square = PathSymmetry.Square(axis, at, pulled);
                var ahead = anchor.Index == 0;
                var side = PathSymmetry.SideOf(figures, axis, place);
                var toward = axis == MirrorAxes.LeftRight ? new PointD(at.X + (Math.Abs(square.X - at.X) * side), at.Y) : new PointD(at.X, at.Y + (Math.Abs(square.Y - at.Y) * side));
                list[anchor.Index] = ahead ? new Anchor(at, at, toward) : new Anchor(at, toward, at);
                figures[anchor.Figure] = figure with { Anchors = list };
                return;
            }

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

    /// <summary>A path layer's points, and its symmetry, scaled about its own origin.</summary>
    public static PathLayer Scale(PathLayer layer, double sx, double sy)
    {
        ArgumentNullException.ThrowIfNull(layer);
        return layer with
        {
            Path = Scale(layer.Path, sx, sy),
            Mirror = layer.Mirror is { } mirror ? new PathMirror(mirror.X is { } x ? Pt(x.Points * sx) : null, mirror.Y is { } y ? Pt(y.Points * sy) : null) : null,
        };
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
        if (layer.Mirror is { } mirror)
        {
            PathSymmetry.Settle(mirror, Anchors(layer.Path), figures);
        }

        return template.UpdateLayer(id, _ => layer with { Path = ToPath(figures, layer.Path.FillRule) });
    }

    private static PathLayer Path(Template template, LayerId id) =>
        template.FindLayer(id) switch
        {
            PathLayer path => path,
            { } layer when ToPathLayer(layer) is { } path => path,
            _ => throw new InvalidOperationException($"Layer {id} isn't a path."),
        };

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
