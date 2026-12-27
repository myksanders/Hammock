using Hammock.Model.Units;

namespace Hammock.Evaluation.Looks;

/// <summary>
/// Points flowing through a look (ADR 0061): where copies of something go, in order, each with a place, a turn and a size. Like a
/// <see cref="LookShape"/> it is a description, since only Rendering knows the outlines points may follow; it works them out in the
/// layer's points, so every zoom, the thumbnails and the PDF have the same ones.
/// </summary>
/// <remarks>
/// A point's turn is how far what goes there is turned, in degrees anticlockwise: at 0 it stands as it was drawn. What faces
/// outwards has its top pointing out.
/// </remarks>
public abstract record LookPoints
{
    /// <summary>The most points there are, so a wrong number can't freeze the app. Past it there are the first ones.</summary>
    public const int Most = 2000;
}

/// <summary>No points at all.</summary>
public sealed record NoPoints : LookPoints
{
    public static NoPoints Instance { get; } = new();
}

/// <summary>
/// Points along a shape's outline, evenly, clockwise from the top of each of its pieces; from end to end along a line that is open.
/// There are <paramref name="Count"/>, shared by length between the pieces; or when that is null, one about every
/// <paramref name="Spacing"/>, evened out so no gap is short.
/// </summary>
public sealed record EdgePoints(LookShape Shape, int? Count, Length Spacing) : LookPoints
{
    /// <summary>How far inside the outline they are; outside it when negative.</summary>
    public Length Inset { get; init; }

    /// <summary>Whether each sharp corner has one, with the others spread between them.</summary>
    public bool OnCorners { get; init; }

    /// <summary>Whether they stand upright rather than face out from the shape.</summary>
    public bool Upright { get; init; }

    /// <summary>How far each is moved on towards the next, from 0 to 1.</summary>
    public double Shift { get; init; }
}

/// <summary>
/// Points round a circle about the middle of the layer's own box, going as a clock's hands do from <paramref name="Start"/> degrees
/// (anticlockwise from the right, so 90 is the top) over <paramref name="Sweep"/>: a whole turn evenly, or less from one end of it to the other.
/// </summary>
public sealed record CirclePoints(int Count, Length Radius, double Start, double Sweep, bool Upright) : LookPoints;

/// <summary>
/// Points in rows, from the top left: spread over the layer's own box, each in the middle of its share of it; or, with a distance
/// <paramref name="Apart"/>, that far from each other about the box's middle. <paramref name="IsShifted"/> puts every other row half a step
/// over, as bricks lie.
/// </summary>
public sealed record GridPoints(int Across, int Down, Length? Apart, bool IsShifted) : LookPoints;

/// <summary>
/// Points strewn inside a shape, as far from each other as chance allows and at least <paramref name="Apart"/>; fewer than asked when no more fit.
/// Each is placed among those before it, so asking for more leaves the ones there were.
/// </summary>
public sealed record ScatterPoints(LookShape Shape, int Count, Length Apart, uint Seed) : LookPoints;

/// <summary>Something that goes from one value to another over a set of points.</summary>
public readonly record struct FromTo(double From, double To)
{
    public double At(double part) => From + ((To - From) * part);

    /// <summary>The larger of the two, whichever way they go.</summary>
    public double Most => Math.Max(Math.Abs(From), Math.Abs(To));
}

/// <summary>
/// The points made larger or smaller (<see cref="Size"/>, 1 for as they were), turned further (<see cref="Turn"/>, degrees anticlockwise) and moved
/// (<see cref="Move"/>, points): by chance, each on its own; in order, from the first to the last; or by how light <see cref="By"/> is where
/// each is, from black, or nothing, to white. They move the way they face, or by chance any way.
/// </summary>
public sealed record VariedPoints(LookPoints Points, LookVary How, FromTo Size, FromTo Turn, FromTo Move, uint Seed) : LookPoints
{
    public Effect? By { get; init; }
}

public enum LookVary
{
    ByChance,
    InOrder,
    ByBrightness,
}
