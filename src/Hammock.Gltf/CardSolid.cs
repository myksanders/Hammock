using Hammock.Evaluation;
using Hammock.Model.Units;
using Hammock.Rendering;

namespace Hammock.Gltf;

/// <summary>
/// A card as an object (ADR 0063): a slab with rounded corners, standing upright with its front to +Z, its middle at the origin, in metres. The front and
/// back are strips from the top down, so an edge of one is always across from an edge of the other and the card can be cut up further and bent.
/// </summary>
internal sealed class CardSolid
{
    // How many straight pieces a corner is made of: at three millimetres each is under a third of a millimetre, a hair's bend.
    private const int CornerPieces = 16;

    private const float MetresPerPoint = 0.0254f / 72;

    private CardSolid(Surface front, Surface back, Surface edge) => (Front, Back, Edge) = (front, back, edge);

    /// <summary>
    /// Triangles, wound anticlockwise as seen from outside. Tangents run right on the side's picture and have none for the edge, which has no picture.
    /// Places on the picture run right and down from its top-left corner, a card's width and height being 1.
    /// </summary>
    internal sealed record Surface(float[] Positions, float[] Normals, float[]? Tangents, float[]? Places, ushort[] Triangles);

    public Surface Front { get; }

    public Surface Back { get; }

    public Surface Edge { get; }

    public static CardSolid Of(PhysicalSize size, Length corners, Length thickness)
    {
        var (right, top) = ((float)size.Width.Points * MetresPerPoint / 2, (float)size.Height.Points * MetresPerPoint / 2);
        var (radius, deep) = ((float)CardMaps.Radius(size, corners).Points * MetresPerPoint, (float)thickness.Points * MetresPerPoint / 2);

        // The right half of the outline from the top down, each with the way it faces.
        var half = new List<(float X, float Y, float FacesX, float FacesY)>();
        var pieces = radius > 0 ? CornerPieces : 0;
        for (var i = 0; i <= pieces; i++)
        {
            var (faceX, faceY) = pieces == 0 ? (1, 0) : (MathF.Sin(MathF.PI / 2 * i / pieces), MathF.Cos(MathF.PI / 2 * i / pieces));
            half.Add((right - radius + (radius * (pieces == 0 ? 0 : faceX)), top - radius + (radius * faceY), faceX, faceY));
        }

        half.AddRange([.. half.AsEnumerable().Reverse().Select(p => (p.X, -p.Y, p.FacesX, -p.FacesY))]);
        return new CardSolid(Side(half, right, top, deep, front: true), Side(half, right, top, deep, front: false), Sides(half, right, top, deep, pieces > 0));
    }

    private static Surface Side(List<(float X, float Y, float FacesX, float FacesY)> half, float right, float top, float deep, bool front)
    {
        var (positions, normals, tangents, places, triangles) = (new List<float>(), new List<float>(), new List<float>(), new List<float>(), new List<ushort>());
        var facing = front ? 1 : -1;
        foreach (var (x, y, _, _) in half)
        {
            // Left and right as seen looking at this side.
            foreach (var seen in (float[])[-x, x])
            {
                positions.AddRange([seen * facing, y, deep * facing]);
                normals.AddRange([0, 0, facing]);
                tangents.AddRange([facing, 0, 0, 1]);
                places.AddRange([(seen + right) / (2 * right), (top - y) / (2 * top)]);
            }
        }

        for (var row = 0; row < half.Count - 1; row++)
        {
            var (left, below) = (row * 2, (row + 1) * 2);
            triangles.AddRange([(ushort)left, (ushort)below, (ushort)(below + 1), (ushort)left, (ushort)(below + 1), (ushort)(left + 1)]);
        }

        return new Surface([.. positions], [.. normals], [.. tangents], [.. places], [.. triangles]);
    }

    private static Surface Sides(List<(float X, float Y, float FacesX, float FacesY)> half, float right, float top, float deep, bool round)
    {
        // All the way round, clockwise from the top as seen from the front. Square corners have a point for each side that meets there.
        var outline = round
            ? half.Concat(half.AsEnumerable().Reverse().Select(p => (-p.X, p.Y, -p.FacesX, p.FacesY))).ToList()
            : [(-right, top, 0, 1), (right, top, 0, 1), (right, top, 1, 0), (right, -top, 1, 0), (right, -top, 0, -1), (-right, -top, 0, -1), (-right, -top, -1, 0), (-right, top, -1, 0)];
        var (positions, normals, triangles) = (new List<float>(), new List<float>(), new List<ushort>());
        foreach (var (x, y, faceX, faceY) in outline)
        {
            positions.AddRange([x, y, deep, x, y, -deep]);
            normals.AddRange([faceX, faceY, 0, faceX, faceY, 0]);
        }

        for (var i = 0; i < outline.Count; i++)
        {
            var next = (i + 1) % outline.Count;
            if (outline[i].Item1 == outline[next].Item1 && outline[i].Item2 == outline[next].Item2)
            {
                continue;
            }

            var (here, there) = (i * 2, next * 2);
            triangles.AddRange([(ushort)here, (ushort)there, (ushort)(there + 1), (ushort)here, (ushort)(there + 1), (ushort)(here + 1)]);
        }

        return new Surface([.. positions], [.. normals], null, null, [.. triangles]);
    }
}
