using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;

namespace Hammock.Services.Design;

/// <summary>Lines a moving box can snap to: x positions of vertical lines and y positions of horizontal ones, in points on the card.</summary>
public sealed record SnapLines(IReadOnlyList<double> X, IReadOnlyList<double> Y)
{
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
        foreach (var layer in template.Layers.Where(l => l.Visible && !moving.Contains(l.Id)))
        {
            var box = LayerGeometry.CardBounds(template, layer.Id);
            xs.AddRange([box.X, box.Centre.X, box.Right]);
            ys.AddRange([box.Y, box.Centre.Y, box.Bottom]);
        }

        if (guides)
        {
            xs.AddRange(template.Guides.Where(g => g.Axis == GuideAxis.Vertical).Select(g => g.At.Points));
            ys.AddRange(template.Guides.Where(g => g.Axis == GuideAxis.Horizontal).Select(g => g.At.Points));
        }

        return new SnapLines(xs, ys);
    }
}

/// <summary>How far a box moved to snap, and the lines it snapped to (to show as guides).</summary>
public sealed record Snap(double Dx, double Dy, double? LineX, double? LineY)
{
    public static Snap None { get; } = new(0, 0, null, null);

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
