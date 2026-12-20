using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Text;

/// <summary>Turns a glyph's outline from the font into Hammock path figures, at a place on the frame.</summary>
internal static class GlyphOutline
{
    public static void Append(List<PathFigure> figures, SKPath glyph, double dx, double dy)
    {
        var points = new SKPoint[4];
        using var iterator = glyph.CreateRawIterator();
        LengthPoint? start = null;
        var segments = new List<PathSegment>();
        LengthPoint current = default;

        void Finish(bool closed)
        {
            if (start is { } s && segments.Count > 0)
            {
                figures.Add(new PathFigure(s, [.. segments], closed));
            }

            start = null;
            segments.Clear();
        }

        SKPathVerb verb;
        while ((verb = iterator.Next(points)) != SKPathVerb.Done)
        {
            switch (verb)
            {
                case SKPathVerb.Move:
                    Finish(false);
                    start = current = At(points[0]);
                    break;
                case SKPathVerb.Line:
                    segments.Add(new LineSegment(current = At(points[1])));
                    break;
                case SKPathVerb.Quad:
                case SKPathVerb.Conic:
                    // TrueType curves are quadratic: the same curve as a cubic, exactly (conics are drawn as their quadratic).
                    var (p0, q, p2) = (points[0], points[1], points[2]);
                    segments.Add(new CubicSegment(
                        At(new SKPoint(p0.X + (2f / 3 * (q.X - p0.X)), p0.Y + (2f / 3 * (q.Y - p0.Y)))),
                        At(new SKPoint(p2.X + (2f / 3 * (q.X - p2.X)), p2.Y + (2f / 3 * (q.Y - p2.Y)))),
                        current = At(p2)));
                    break;
                case SKPathVerb.Cubic:
                    segments.Add(new CubicSegment(At(points[1]), At(points[2]), current = At(points[3])));
                    break;
                case SKPathVerb.Close:
                    Finish(true);
                    break;
            }
        }

        Finish(false);

        LengthPoint At(SKPoint p) => new(Length.From(p.X + dx, LengthUnit.Point), Length.From(p.Y + dy, LengthUnit.Point));
    }
}
