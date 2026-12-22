using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>Which way an evenly spaced selection runs.</summary>
public enum SpreadAxis
{
    /// <summary>A row, left to right.</summary>
    Across,

    /// <summary>A column, top to bottom.</summary>
    Down,
}

/// <summary>
/// Smart selection (decision T, as Figma's): selected layers evenly spaced in a row or column, in order along it, with
/// their boxes on the card and the gap between each and the next.
/// </summary>
public sealed record Spread(SpreadAxis Axis, IReadOnlyList<LayerId> Layers, IReadOnlyList<RectD> Boxes, double Gap)
{
    // How far gaps may differ and still count as equal: more than a hundredth of a millimetre typed into a box can make
    // of a position, far less than an eye can see.
    private const double Tolerance = 0.06;

    /// <summary>The middle of each gap, where its handle sits: halfway along it, halfway across where its two layers overlap.</summary>
    public IReadOnlyList<PointD> GapHandles => [.. Boxes.Zip(Boxes.Skip(1), (a, b) => Axis == SpreadAxis.Across
        ? new PointD((a.Right + b.X) / 2, (Math.Max(a.Y, b.Y) + Math.Min(a.Bottom, b.Bottom)) / 2)
        : new PointD((Math.Max(a.X, b.X) + Math.Min(a.Right, b.Right)) / 2, (a.Bottom + b.Y) / 2))];

    /// <summary>The gaps as distances, to show on the canvas.</summary>
    public IReadOnlyList<Measure> Gaps => [.. Boxes.Zip(Boxes.Skip(1), (a, b) => Axis == SpreadAxis.Across
        ? new Measure(new PointD(a.Right, Mid(a.Y, a.Bottom, b.Y, b.Bottom)), new PointD(b.X, Mid(a.Y, a.Bottom, b.Y, b.Bottom)))
        : new Measure(new PointD(Mid(a.X, a.Right, b.X, b.Right), a.Bottom), new PointD(Mid(a.X, a.Right, b.X, b.Right), b.Y)))];

    /// <summary>
    /// The selection as an even spread, when it is one: two or more layers, none overlapping along the way they run, with
    /// equal gaps. Layers side by side run across, unless they only line up one above the other.
    /// </summary>
    public static Spread? Find(Template template, IReadOnlyList<LayerId> selection)
    {
        ArgumentNullException.ThrowIfNull(template);
        ArgumentNullException.ThrowIfNull(selection);
        if (selection.Count < 2 || selection.Any(id => template.FindLayer(id) is null))
        {
            return null;
        }

        var boxes = selection.Select(id => (Id: id, Box: LayerGeometry.CardBounds(template, id))).ToList();
        var across = Even(boxes, SpreadAxis.Across);
        var down = Even(boxes, SpreadAxis.Down);
        if (across is not null && down is not null)
        {
            // A diagonal: the way the first two overlap least decides.
            var (a, b) = (across.Boxes[0], across.Boxes[1]);
            return Math.Min(a.Bottom, b.Bottom) - Math.Max(a.Y, b.Y) >= Math.Min(a.Right, b.Right) - Math.Max(a.X, b.X) ? across : down;
        }

        return across ?? down;
    }

    /// <summary>The spread with every gap set to <paramref name="gap"/> (not less than none), the first layer staying put.</summary>
    public Template Respace(Template template, double gap) => Layout(template, Layers, Math.Max(0, gap));

    /// <summary>The spread with the layer at <paramref name="from"/> moved to <paramref name="to"/> in the order, keeping the gap.</summary>
    public Template Reorder(Template template, int from, int to)
    {
        var order = Layers.ToList();
        var moved = order[from];
        order.RemoveAt(from);
        order.Insert(Math.Clamp(to, 0, order.Count), moved);
        return Layout(template, order, Gap);
    }

    /// <summary>Where in the order a layer dragged to <paramref name="point"/> would go: past the middles of the others before it.</summary>
    public int SlotAt(PointD point, int from)
    {
        var along = Axis == SpreadAxis.Across ? point.X : point.Y;
        return Boxes.Where((_, i) => i != from).Count(b => (Axis == SpreadAxis.Across ? b.Centre.X : b.Centre.Y) < along);
    }

    // The layers laid out along the axis in the given order from where the spread starts, each `gap` after the last.
    private Template Layout(Template template, IReadOnlyList<LayerId> order, double gap)
    {
        var boxOf = Layers.Zip(Boxes).ToDictionary(p => p.First, p => p.Second);
        var at = Axis == SpreadAxis.Across ? Boxes[0].X : Boxes[0].Y;
        foreach (var id in order)
        {
            var box = boxOf[id];
            var start = Axis == SpreadAxis.Across ? box.X : box.Y;
            template = Axis == SpreadAxis.Across
                ? TemplateEdits.Move(template, [id], at - start, 0)
                : TemplateEdits.Move(template, [id], 0, at - start);
            at += (Axis == SpreadAxis.Across ? box.Width : box.Height) + gap;
        }

        return template;
    }

    private static Spread? Even(List<(LayerId Id, RectD Box)> boxes, SpreadAxis axis)
    {
        var sorted = boxes.OrderBy(b => axis == SpreadAxis.Across ? b.Box.X : b.Box.Y).ToList();
        var gaps = sorted.Zip(sorted.Skip(1), (a, b) => axis == SpreadAxis.Across ? b.Box.X - a.Box.Right : b.Box.Y - a.Box.Bottom).ToList();
        return gaps.All(g => g >= -Tolerance) && gaps.Max() - gaps.Min() <= Tolerance
            ? new Spread(axis, [.. sorted.Select(b => b.Id)], [.. sorted.Select(b => b.Box)], Math.Max(0, gaps.Average()))
            : null;
    }

    private static double Mid(double a1, double a2, double b1, double b2) => (Math.Max(a1, b1) + Math.Min(a2, b2)) / 2;
}
