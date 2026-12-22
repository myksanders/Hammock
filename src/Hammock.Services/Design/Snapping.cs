using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>Lines a moving box can snap to: x positions of vertical lines and y positions of horizontal ones, in points on the card.</summary>
public sealed record SnapLines(IReadOnlyList<double> X, IReadOnlyList<double> Y)
{
    /// <summary>The boxes of the other layers on the card, for spacing and matching sizes.</summary>
    public IReadOnlyList<RectD> Boxes { get; init; } = [];

    /// <summary>
    /// The card's trim, bleed and safe-area edges and its centre lines, plus the edges and centres of every
    /// visible top-level layer not in <paramref name="moving"/>, and the template's ruler guides when they show.
    /// </summary>
    public static SnapLines For(Template template, IReadOnlyCollection<LayerId> moving, bool guides = true)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(moving);
        var (w, h) = (template.Size.Width.Points, template.Size.Height.Points);
        var (bleed, safe) = (template.Bleed.Points, template.SafeMargin.Points);
        List<double> xs = [0, w / 2, w, -bleed, w + bleed, safe, w - safe];
        List<double> ys = [0, h / 2, h, -bleed, h + bleed, safe, h - safe];
        List<RectD> boxes = [];
        foreach (var layer in template.Layers.Where(l => l.Visible && !moving.Contains(l.Id)))
        {
            var box = LayerGeometry.CardBounds(template, layer.Id);
            xs.AddRange([box.X, box.Centre.X, box.Right]);
            ys.AddRange([box.Y, box.Centre.Y, box.Bottom]);
            boxes.Add(box);
        }

        if (guides)
        {
            xs.AddRange(template.Guides.Where(g => g.Axis == GuideAxis.Vertical).Select(g => g.At.Points));
            ys.AddRange(template.Guides.Where(g => g.Axis == GuideAxis.Horizontal).Select(g => g.At.Points));
        }

        return new SnapLines(xs, ys) { Boxes = boxes };
    }
}

/// <summary>A distance to show on the canvas: a level or upright line between two points, with its length.</summary>
public readonly record struct Measure(PointD From, PointD To)
{
    public double Length => Math.Abs(To.X - From.X) + Math.Abs(To.Y - From.Y);
}

/// <summary>
/// How far a box moved to snap, the lines it snapped to (to show as guides), the distances to show, and short lines
/// from a point to the points it lined up with.
/// </summary>
public sealed record Snap(double Dx, double Dy, double? LineX, double? LineY)
{
    public static Snap None { get; } = new(0, 0, null, null);

    /// <summary>Distances to show: gaps to neighbours, equal gaps, matching sizes.</summary>
    public IReadOnlyList<Measure> Measures { get; init; } = [];

    /// <summary>Lines from a point being placed or dragged to the points it lines up with.</summary>
    public IReadOnlyList<Measure> Links { get; init; } = [];

    /// <summary>
    /// Smart snapping for a box being moved (canvas batch, step 5), as Figma's: into equal spacing with its neighbours in a
    /// row or column when that is within <paramref name="distance"/> (spacing between neighbours says more than lining up
    /// with a layer further off), otherwise its edges and centre to the card's lines, guides and other layers; then the
    /// gaps to its nearest neighbours, to show.
    /// </summary>
    public static Snap Moving(RectD box, SnapLines lines, double distance, bool acrossOnly = false, bool downOnly = false)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var edges = Find(box, lines, distance);
        var (sx, spacedX) = Spacing(box, lines.Boxes, distance);
        var (sy, spacedY) = Spacing(Flip(box), [.. lines.Boxes.Select(Flip)], distance);
        spacedY = [.. spacedY.Select(Flip)];

        var (dx, lineX, measuresX) = sx is { } s ? (s, null, spacedX) : (edges.Dx, edges.LineX, (IReadOnlyList<Measure>)[]);
        var (dy, lineY, measuresY) = sy is { } t ? (t, null, spacedY) : (edges.Dy, edges.LineY, (IReadOnlyList<Measure>)[]);
        if (downOnly)
        {
            (dx, lineX, measuresX) = (0, null, []);
        }

        if (acrossOnly)
        {
            (dy, lineY, measuresY) = (0, null, []);
        }

        // Where the box ends up, the gaps to its nearest neighbours that aren't already shown as equal spacing.
        var placed = box with { X = box.X + dx, Y = box.Y + dy };
        var gapsX = measuresX.Count > 0 ? measuresX : Neighbours(placed, lines.Boxes);
        var gapsY = measuresY.Count > 0 ? measuresY : [.. Neighbours(Flip(placed), [.. lines.Boxes.Select(Flip)]).Select(Flip)];
        return new Snap(dx, dy, lineX, lineY) { Measures = [.. gapsX, .. gapsY] };
    }

    /// <summary>
    /// Smart snapping for a box being resized by the sides that move: each moving side to the card's lines, guides and
    /// other layers' edges, or the box to another layer's width or height, whichever is nearer within
    /// <paramref name="distance"/>. Returns the box snapped, and what to show.
    /// </summary>
    public static (RectD Box, Snap Shown) Resizing(RectD box, bool left, bool top, bool right, bool bottom, SnapLines lines, double distance)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var (l, r, lineX, sameWidth) = Side(box.X, box.Right, left, right, lines.X, [.. lines.Boxes.Select(b => (b.X, b.Width, b.Y))], distance);
        var (t, b, lineY, sameHeight) = Side(box.Y, box.Bottom, top, bottom, lines.Y, [.. lines.Boxes.Select(o => (o.Y, o.Height, o.X))], distance);
        var snapped = RectD.FromCorners(l, t, r, b);
        List<Measure> measures = [];
        if (sameWidth is { } w)
        {
            // The width, over the box and over the layer it matches.
            measures.Add(new Measure(new PointD(snapped.X, snapped.Y - 4), new PointD(snapped.Right, snapped.Y - 4)));
            measures.Add(new Measure(new PointD(w.Start, w.Across - 4), new PointD(w.Start + w.Size, w.Across - 4)));
        }

        if (sameHeight is { } h)
        {
            measures.Add(new Measure(new PointD(snapped.X - 4, snapped.Y), new PointD(snapped.X - 4, snapped.Bottom)));
            measures.Add(new Measure(new PointD(h.Across - 4, h.Start), new PointD(h.Across - 4, h.Start + h.Size)));
        }

        return (snapped, new Snap(0, 0, lineX, lineY) { Measures = measures });
    }

    /// <summary>
    /// A point being placed or dragged, lined up across and down with <paramref name="points"/> (other anchors) or the
    /// card's lines and guides within <paramref name="distance"/>, each way on its own, as Illustrator's smart guides.
    /// </summary>
    public static (PointD Point, Snap Shown) Point(PointD point, IEnumerable<PointD> points, SnapLines lines, double distance)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(lines);
        var others = points.ToList();
        var (x, fromX, lineX) = Line(point.X, others.Select(p => (p.X, p)), lines.X, distance);
        var (y, fromY, lineY) = Line(point.Y, others.Select(p => (p.Y, p)), lines.Y, distance);
        var snapped = new PointD(x, y);
        List<Measure> links = [];
        if (fromX is { } px)
        {
            links.Add(new Measure(px, snapped));
        }

        if (fromY is { } py)
        {
            links.Add(new Measure(py, snapped));
        }

        return (snapped, new Snap(x - point.X, y - point.Y, lineX, lineY) { Links = links });
    }

    // One coordinate lined up with the nearest point's or line's within reach: points first when as near, since a
    // line from a point says more than a line across the canvas.
    private static (double Value, PointD? From, double? Line) Line(double value, IEnumerable<(double At, PointD Point)> points, IReadOnlyList<double> lines, double distance)
    {
        var best = points.Where(p => Math.Abs(p.At - value) <= distance).OrderBy(p => Math.Abs(p.At - value)).Select(p => ((double, PointD)?)p).FirstOrDefault();
        var line = lines.Where(l => Math.Abs(l - value) <= distance).OrderBy(l => Math.Abs(l - value)).Select(l => (double?)l).FirstOrDefault();
        if (best is { } p && (line is null || Math.Abs(p.Item1 - value) <= Math.Abs(line.Value - value)))
        {
            return (p.Item1, p.Item2, null);
        }

        return line is { } l ? (l, null, l) : (value, null, null);
    }

    // One axis of a resize: the moving sides to a line, or the size to another box's, whichever is nearer.
    private static (double Start, double End, double? Line, (double Start, double Size, double Across)? Same) Side(
        double start, double end, bool movesStart, bool movesEnd, IReadOnlyList<double> lines, IReadOnlyList<(double Start, double Size, double Across)> boxes, double distance)
    {
        if (!movesStart && !movesEnd)
        {
            return (start, end, null, null);
        }

        var moving = movesEnd ? end : start;
        var line = lines.Where(l => Math.Abs(l - moving) <= distance).OrderBy(l => Math.Abs(l - moving)).Select(l => (double?)l).FirstOrDefault();
        var size = end - start;
        var same = movesStart && movesEnd
            ? null
            : boxes.Where(b => Math.Abs(b.Size - size) <= distance).OrderBy(b => Math.Abs(b.Size - size)).Select(b => ((double, double, double)?)b).FirstOrDefault();
        var lineShift = line is { } l ? Math.Abs(l - moving) : double.PositiveInfinity;
        var sameShift = same is { } s ? Math.Abs(s.Item2 - size) : double.PositiveInfinity;
        if (sameShift < lineShift && same is { } match)
        {
            return movesEnd ? (start, start + match.Item2, null, match) : (end - match.Item2, end, null, match);
        }

        if (line is { } to)
        {
            // Both sides move (from the centre): they move together.
            var shift = to - moving;
            return (movesStart ? start + (movesEnd ? -shift : shift) : start, movesEnd ? end + shift : end, to, null);
        }

        return (start, end, null, null);
    }

    // Equal spacing across: the shift that centres the box between its neighbours in its row, or puts it a gap already
    // used in the row away from one of them, within reach; and the gaps to show.
    private static (double? Shift, IReadOnlyList<Measure> Gaps) Spacing(RectD box, IReadOnlyList<RectD> boxes, double distance)
    {
        var row = boxes.Where(o => o.Y < box.Bottom && o.Bottom > box.Y).OrderBy(o => o.X).ToList();
        var left = row.Where(o => o.Centre.X < box.Centre.X && o.Right <= box.X + distance).OrderByDescending(o => o.Right).Select(o => (RectD?)o).FirstOrDefault();
        var right = row.Where(o => o.Centre.X > box.Centre.X && o.X >= box.Right - distance).OrderBy(o => o.X).Select(o => (RectD?)o).FirstOrDefault();

        // The gaps between neighbours already in the row.
        var pairs = row.Select(a => (A: a, B: row.Where(b => b.X >= a.Right).OrderBy(b => b.X).Select(b => (RectD?)b).FirstOrDefault()))
            .Where(p => p.B is not null)
            .Select(p => (p.A, B: p.B!.Value, Gap: p.B!.Value.X - p.A.Right))
            .ToList();

        List<(double X, IReadOnlyList<Measure> Gaps)> candidates = [];
        if (left is { } l && right is { } r && r.X - l.Right >= box.Width)
        {
            var x = (l.Right + r.X - box.Width) / 2;
            candidates.Add((x, [Gap(l, box with { X = x }), Gap(box with { X = x }, r)]));
        }

        foreach (var (a, b, gap) in pairs)
        {
            if (left is { } after && after != a) // after b carries the row on; after a would sit on b
            {
                var x = after.Right + gap;
                candidates.Add((x, [Gap(a, b), Gap(after, box with { X = x })]));
            }

            if (right is { } before && before != b)
            {
                var x = before.X - gap - box.Width;
                candidates.Add((x, [Gap(a, b), Gap(box with { X = x }, before)]));
            }
        }

        var best = candidates.Where(c => Math.Abs(c.X - box.X) <= distance).OrderBy(c => Math.Abs(c.X - box.X)).Select(c => ((double, IReadOnlyList<Measure>)?)c).FirstOrDefault();
        return best is { } found ? (found.Item1 - box.X, found.Item2) : (null, []);
    }

    // The gaps from a box to its nearest neighbour on the left and on the right in its row.
    private static IReadOnlyList<Measure> Neighbours(RectD box, IReadOnlyList<RectD> boxes)
    {
        var row = boxes.Where(o => o.Y < box.Bottom && o.Bottom > box.Y).ToList();
        var left = row.Where(o => o.Right <= box.X).OrderByDescending(o => o.Right).Select(o => (RectD?)o).FirstOrDefault();
        var right = row.Where(o => o.X >= box.Right).OrderBy(o => o.X).Select(o => (RectD?)o).FirstOrDefault();
        return [.. new[] { left is { } l ? Gap(l, box) : (Measure?)null, right is { } r ? Gap(box, r) : null }.OfType<Measure>().Where(m => m.Length > 0.01)];
    }

    // The level gap between a box and one to its right, halfway down where the two overlap.
    private static Measure Gap(RectD a, RectD b)
    {
        var y = (Math.Max(a.Y, b.Y) + Math.Min(a.Bottom, b.Bottom)) / 2;
        return new Measure(new PointD(a.Right, y), new PointD(b.X, y));
    }

    private static RectD Flip(RectD r) => new(r.Y, r.X, r.Height, r.Width);

    private static Measure Flip(Measure m) => new(new PointD(m.From.Y, m.From.X), new PointD(m.To.Y, m.To.X));

    /// <summary>
    /// The nudge that brings the nearest edge or centre of <paramref name="box"/> onto a line within
    /// <paramref name="distance"/> points, separately across and down.
    /// </summary>
    public static Snap Find(RectD box, SnapLines lines, double distance)
    {
        ArgumentNullException.ThrowIfNull(lines);
        var (dx, lineX) = Nearest([box.X, box.Centre.X, box.Right], lines.X, distance);
        var (dy, lineY) = Nearest([box.Y, box.Centre.Y, box.Bottom], lines.Y, distance);
        return new Snap(dx, dy, lineX, lineY);
    }

    private static (double Shift, double? Line) Nearest(double[] edges, IReadOnlyList<double> lines, double distance)
    {
        var (best, line) = (double.PositiveInfinity, (double?)null);
        foreach (var edge in edges)
        {
            foreach (var target in lines)
            {
                var shift = target - edge;
                if (Math.Abs(shift) <= distance && Math.Abs(shift) < Math.Abs(best))
                {
                    (best, line) = (shift, target);
                }
            }
        }

        return line is null ? (0, null) : (best, line);
    }
}
