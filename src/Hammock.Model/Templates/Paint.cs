using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>How an area or a line is coloured: a flat colour or a gradient.</summary>
public abstract record Paint;

/// <summary>One flat colour.</summary>
public sealed record SolidPaint(Colour Colour) : Paint;

/// <summary>A colour at a point along a gradient: <see cref="Offset"/> from 0 (start) to 1 (end).</summary>
public sealed record GradientStop(double Offset, Colour Colour, double Opacity = 1)
{
    /// <summary>Halfway: colours blend evenly to the next stop.</summary>
    public const double EvenMidpoint = 0.5;

    /// <summary>
    /// Where, from this stop to the next, the two colours are half and half, as a fraction of the way (ADR 0037, as
    /// Illustrator's midpoint diamonds): below a half the next colour takes over sooner. Ignored on the last stop.
    /// </summary>
    public double Midpoint { get; init; } = EvenMidpoint;
}

/// <summary>Colours blending along a line from <see cref="Start"/> to <see cref="End"/>, in the layer's own coordinates.</summary>
public sealed record LinearGradient(LengthPoint Start, LengthPoint End, ValueList<GradientStop> Stops) : Paint;

/// <summary>Colours blending outwards from <see cref="Centre"/> to <see cref="Radius"/>, in the layer's own coordinates.</summary>
public sealed record RadialGradient(LengthPoint Centre, Length Radius, ValueList<GradientStop> Stops) : Paint;

public enum LineJoin
{
    Miter,
    Round,
    Bevel,
}

public enum LineCap
{
    Butt,
    Round,
    Square,
}

/// <summary>
/// The outline of a shape. The line is centred on the shape's edge. <see cref="Dashes"/> alternates dash and gap
/// lengths; empty means a solid line.
/// </summary>
public sealed record Stroke(Paint Paint, Length Width, LineJoin Join = LineJoin.Miter, LineCap Cap = LineCap.Butt, ValueList<Length> Dashes = default)
{
    public static Stroke Solid(Colour colour, Length width) => new(new SolidPaint(colour), width);
}
