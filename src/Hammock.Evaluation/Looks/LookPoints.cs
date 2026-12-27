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
