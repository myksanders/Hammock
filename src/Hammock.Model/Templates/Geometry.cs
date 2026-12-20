using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>A point on a card, in physical units. X grows to the right, Y downwards, from the top-left corner.</summary>
public readonly record struct LengthPoint(Length X, Length Y)
{
    public static LengthPoint Origin { get; }

    public static LengthPoint Mm(decimal x, decimal y) => new(Length.Millimetre(x), Length.Millimetre(y));

    public override string ToString() => $"({X}, {Y})";
}

/// <summary>
/// Where a layer sits: moved by (<see cref="X"/>, <see cref="Y"/>), turned by <see cref="Rotation"/> degrees
/// clockwise, and scaled. Scaling and rotation happen around the layer's own origin (its top-left corner),
/// then it is moved. A group's transform applies to all its children.
/// </summary>
public sealed record Transform(Length X, Length Y, double Rotation = 0, double ScaleX = 1, double ScaleY = 1)
{
    public static Transform Identity { get; } = new(Length.Zero, Length.Zero);

    public static Transform At(Length x, Length y) => new(x, y);

    public bool IsValid =>
        double.IsFinite(Rotation) && double.IsFinite(ScaleX) && double.IsFinite(ScaleY) && ScaleX != 0 && ScaleY != 0;
}

/// <summary>One step of a path's outline.</summary>
public abstract record PathSegment(LengthPoint To);

/// <summary>A straight line to <see cref="PathSegment.To"/>.</summary>
public sealed record LineSegment(LengthPoint To) : PathSegment(To);

/// <summary>A Bézier curve to <see cref="PathSegment.To"/>, shaped by two control points (the pen tool's handles).</summary>
public sealed record CubicSegment(LengthPoint Control1, LengthPoint Control2, LengthPoint To) : PathSegment(To);

/// <summary>One continuous outline: from <see cref="Start"/> through the segments, closed back to the start or left open.</summary>
public sealed record PathFigure(LengthPoint Start, ValueList<PathSegment> Segments, bool Closed);

public enum FillRule
{
    /// <summary>Overlapping parts of a path are filled unless they wind in opposite directions (the usual rule).</summary>
    NonZero,

    /// <summary>Overlapping parts alternate between filled and empty: a shape inside a shape makes a hole.</summary>
    EvenOdd,
}

/// <summary>A drawn outline made of one or more figures, as the pen tool makes it.</summary>
public sealed record PathGeometry(ValueList<PathFigure> Figures, FillRule FillRule = FillRule.NonZero)
{
    public static PathGeometry Empty { get; } = new([]);
}
