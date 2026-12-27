using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Shapes made from nothing (<see cref="MadeShape"/>), each drawn clockwise, as <see cref="LookShapes"/> asks of what it copies.</summary>
internal static class MadeShapes
{
    /// <summary>The shape about <paramref name="middle"/>, standing with its top up.</summary>
    public static SKPath Path(MadeShape made, PointD middle)
    {
        var path = new SKPath();
        var (size, half) = ((float)made.Size.Points, (float)made.Size.Points / 2);
        var share = (float)Math.Clamp(made.Inner, 0.01, 1);
        switch (made.Kind)
        {
            case LookMade.Circle:
                path.AddOval(new SKRect(-half, -half, half, half));
                break;
            case LookMade.Rectangle:
                path.AddRect(new SKRect(-half, -half * share, half, half * share));
                break;
            case LookMade.Polygon:
                Around(path, Math.Max(3, made.Sides), half, half);
                break;
            case LookMade.Star:
                Around(path, Math.Max(2, made.Sides), half, half * share);
                break;
            case LookMade.Drop:
            {
                // A round foot, and sides that hollow a little on their way up to the tip.
                var wide = half * share;
                var foot = half - wide;
                var up = foot + half;
                path.MoveTo(0, -half);
                path.CubicTo(wide * 0.18f, -half + (up * 0.34f), wide, foot - Math.Max(up * 0.42f, wide * 0.55f), wide, foot);
                path.ArcTo(new SKRect(-wide, foot - wide, wide, foot + wide), 0, 180, false);
                path.CubicTo(-wide, foot - Math.Max(up * 0.42f, wide * 0.55f), -wide * 0.18f, -half + (up * 0.34f), 0, -half);
                path.Close();
                break;
            }

            case LookMade.Leaf:
            {
                var bulge = half * share * 4 / 3; // where a curve's handles go for it to be as wide as asked
                path.MoveTo(0, -half);
                path.CubicTo(bulge, -half * 0.4f, bulge, half * 0.4f, 0, half);
                path.CubicTo(-bulge, half * 0.4f, -bulge, -half * 0.4f, 0, -half);
                path.Close();
                break;
            }

            case LookMade.Ray:
            {
                var spread = size * (float)ShapeMeasure.RaySpread(made with { Inner = share });
                path.AddPoly([new SKPoint(0, 0), new SKPoint(-spread, -size), new SKPoint(spread, -size)]);
                break;
            }

            default:
                path.Dispose();
                throw new NotSupportedException($"No shape for {made.Kind}.");
        }

        path.Transform(SKMatrix.CreateTranslation((float)middle.X, (float)middle.Y));
        return path;
    }

    /// <summary>The mark of a point (<see cref="MarkShape"/>) for a layer of <paramref name="box"/>.</summary>
    public static SKPath Mark(RectD box)
    {
        var stem = (float)(Math.Max(box.Width, box.Height) * MarkShape.Stem);
        var (dot, half) = (stem * (float)MarkShape.Dot / 2, stem * (float)MarkShape.Line / 2);
        var path = new SKPath();
        path.AddCircle(0, 0, dot);
        path.AddRoundRect(new SKRect(-half, -stem, half, 0), half, half);
        path.Transform(SKMatrix.CreateTranslation((float)box.Centre.X, (float)box.Centre.Y));
        return path;
    }

    // Corners round a circle from the top, with a nearer one between every two when the shape is cut in.
    private static void Around(SKPath path, int sides, float outer, float inner)
    {
        var isCut = inner < outer;
        var corners = isCut ? sides * 2 : sides;
        path.AddPoly([.. Enumerable.Range(0, corners).Select(i =>
        {
            var (angle, radius) = (2 * Math.PI * i / corners, isCut && i % 2 == 1 ? inner : outer);
            return new SKPoint((float)(Math.Sin(angle) * radius), (float)(-Math.Cos(angle) * radius));
        })]);
    }
}
