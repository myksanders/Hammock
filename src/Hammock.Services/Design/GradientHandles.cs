using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Services.Design;

/// <summary>A part of a gradient on the canvas that a drag can take.</summary>
public enum GradientPart
{
    /// <summary>Where it starts (a radial gradient's centre).</summary>
    Start,

    /// <summary>Where it ends (on a radial gradient, its radius).</summary>
    End,

    /// <summary>A colour along it.</summary>
    Stop,

    /// <summary>Where two colours are half and half.</summary>
    Midpoint,
}

/// <summary>
/// The Gradient tool's handles for a layer's gradient fill, on the card (canvas batch, step 7, as Illustrator's gradient
/// annotator): the line from start to end (a radial gradient's centre and the end of its radius, along the layer's own
/// across), each colour on it and each midpoint between two.
/// </summary>
public sealed record GradientHandles(LayerId Layer, bool Radial, PointD Start, PointD End, IReadOnlyList<GradientStop> Stops)
{
    /// <summary>A radial gradient's edge on the card, as points around it (an ellipse when the layer is stretched); empty for a linear one.</summary>
    public IReadOnlyList<PointD> Ring { get; init; } = [];

    /// <summary>Midpoints can go this near a colour and no nearer, as in Illustrator.</summary>
    public const double MidpointLimit = 0.13;

    /// <summary>Where each colour sits on the line.</summary>
    public IReadOnlyList<PointD> StopPoints => [.. Stops.Select(s => Along(s.Offset))];

    /// <summary>Where each midpoint sits on the line, between each colour and the next.</summary>
    public IReadOnlyList<PointD> MidpointPoints => [.. Stops.Zip(Stops.Skip(1), (a, b) => Along(a.Offset + ((b.Offset - a.Offset) * a.Midpoint)))];

    /// <summary>The handles of the gradient filling <paramref name="layer"/>, if it is a shape filled with one.</summary>
    public static GradientHandles? Of(Template template, LayerId layer)
    {
        ArgumentNullException.ThrowIfNull(template);
        if (template.FindLayer(layer) is not ShapeLayer shape)
        {
            return null;
        }

        var toCard = LayerGeometry.ToCard(template, layer);
        return shape.Fill switch
        {
            LinearGradient l => new GradientHandles(layer, false, toCard.Apply(Point(l.Start)), toCard.Apply(Point(l.End)), l.Stops),
            RadialGradient r => new GradientHandles(layer, true, toCard.Apply(Point(r.Centre)), toCard.Apply(new PointD(r.Centre.X.Points + r.Radius.Points, r.Centre.Y.Points)), r.Stops)
            {
                Ring = [.. Enumerable.Range(0, RingPoints).Select(i =>
                {
                    var a = i * 2 * Math.PI / RingPoints;
                    return toCard.Apply(new PointD(r.Centre.X.Points + (r.Radius.Points * Math.Cos(a)), r.Centre.Y.Points + (r.Radius.Points * Math.Sin(a))));
                })],
            },
            _ => null,
        };
    }

    /// <summary>The part of the gradient within <paramref name="reach"/> of a point: its ends first, then colours, then midpoints.</summary>
    public (GradientPart Part, int Index)? PartAt(PointD point, double reach)
    {
        if (Distance(End, point) <= reach)
        {
            return (GradientPart.End, 0);
        }

        if (Distance(Start, point) <= reach)
        {
            return (GradientPart.Start, 0);
        }

        var stop = StopPoints.ToList().FindIndex(p => Distance(p, point) <= reach);
        if (stop >= 0)
        {
            return (GradientPart.Stop, stop);
        }

        var middle = MidpointPoints.ToList().FindIndex(p => Distance(p, point) <= reach);
        return middle >= 0 ? (GradientPart.Midpoint, middle) : null;
    }

    /// <summary>How far along the line (0 at the start, 1 at the end) a point lies, square across from it.</summary>
    public double OffsetAt(PointD point)
    {
        var (dx, dy) = (End.X - Start.X, End.Y - Start.Y);
        var length = (dx * dx) + (dy * dy);
        return length == 0 ? 0 : (((point.X - Start.X) * dx) + ((point.Y - Start.Y) * dy)) / length;
    }

    /// <summary>
    /// The fill with one part dragged to <paramref name="to"/> on the card: an end moved; a colour slid along the line,
    /// staying between its neighbours; a midpoint slid between its two colours.
    /// </summary>
    public Paint Dragged(Template template, GradientPart part, int index, PointD to)
    {
        ArgumentNullException.ThrowIfNull(template);
        var fill = ((ShapeLayer)template.FindLayer(Layer)!).Fill!;
        var fromCard = LayerGeometry.ToCard(template, Layer).Invert() ?? Affine.Identity;
        var local = fromCard.Apply(to);
        switch (part)
        {
            case GradientPart.Start or GradientPart.End:
                return (fill, part) switch
                {
                    (LinearGradient l, GradientPart.Start) => l with { Start = Point(local) },
                    (LinearGradient l, _) => l with { End = Point(local) },
                    (RadialGradient r, GradientPart.Start) => r with { Centre = Point(local) },
                    (RadialGradient r, _) => r with { Radius = Pt(Math.Max(0.1, Distance(new PointD(r.Centre.X.Points, r.Centre.Y.Points), local))) },
                    _ => fill,
                };
            case GradientPart.Stop:
                var low = index == 0 ? 0 : Stops[index - 1].Offset;
                var high = index == Stops.Count - 1 ? 1 : Stops[index + 1].Offset;
                var offset = Math.Clamp(OffsetAt(to), low, high);
                return WithStops(fill, Stops.Select((s, i) => i == index ? s with { Offset = offset } : s));
            default:
                var (a, b) = (Stops[index].Offset, Stops[index + 1].Offset);
                var midpoint = b == a ? GradientStop.EvenMidpoint : Math.Clamp((OffsetAt(to) - a) / (b - a), MidpointLimit, 1 - MidpointLimit);
                return WithStops(fill, Stops.Select((s, i) => i == index ? s with { Midpoint = midpoint } : s));
        }
    }

    /// <summary>
    /// A new gradient dragged from <paramref name="from"/> to <paramref name="to"/> on the card across a shape: a radial one
    /// stays radial (centre and radius), anything else becomes linear, keeping its colours, or blending from the shape's
    /// colour when it had none.
    /// </summary>
    public static Paint Drawn(Template template, LayerId layer, PointD from, PointD to)
    {
        ArgumentNullException.ThrowIfNull(template);
        var shape = (ShapeLayer)template.FindLayer(layer)!;
        var fromCard = LayerGeometry.ToCard(template, layer).Invert() ?? Affine.Identity;
        var (a, b) = (fromCard.Apply(from), fromCard.Apply(to));
        return shape.Fill switch
        {
            RadialGradient r => r with { Centre = Point(a), Radius = Pt(Math.Max(0.1, Distance(a, b))) },
            LinearGradient l => l with { Start = Point(a), End = Point(b) },
            SolidPaint s => new LinearGradient(Point(a), Point(b), NewStops(s.Colour)),
            _ => new LinearGradient(Point(a), Point(b), NewStops(null)),
        };
    }

    /// <summary>A new gradient's colours: from the shape's colour to black (to white when it is black), so it shows at once.</summary>
    public static ValueList<GradientStop> NewStops(Colour? from)
    {
        var black = new CmykColour(0, 0, 0, 100);
        var start = from ?? new CmykColour(0, 0, 0, 0);
        return [new GradientStop(0, start), new GradientStop(1, start.Equals(black) ? new CmykColour(0, 0, 0, 0) : black)];
    }

    private const int RingPoints = 72;

    private PointD Along(double offset) => new(Start.X + ((End.X - Start.X) * offset), Start.Y + ((End.Y - Start.Y) * offset));

    private static Paint WithStops(Paint fill, IEnumerable<GradientStop> stops) => fill switch
    {
        LinearGradient l => l with { Stops = [.. stops] },
        RadialGradient r => r with { Stops = [.. stops] },
        _ => fill,
    };

    private static PointD Point(LengthPoint p) => new(p.X.Points, p.Y.Points);

    private static LengthPoint Point(PointD p) => new(Pt(p.X), Pt(p.Y));

    private static Length Pt(double points) => Length.From(points, LengthUnit.Point);

    private static double Distance(PointD a, PointD b) => Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
}
