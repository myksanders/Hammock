using Hammock.Evaluation;
using Hammock.Model.Templates;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Outlines as Skia paths, in points: the screen and print draw the same shapes.</summary>
public static class Outlines
{
    public static SKPath ToPath(Outline outline)
    {
        var path = new SKPath();
        switch (outline)
        {
            case RectangleOutline r:
                var rect = SKRect.Create((float)r.Width.Points, (float)r.Height.Points);
                var radius = (float)Math.Min(r.CornerRadius.Points, Math.Min(rect.Width, rect.Height) / 2);
                if (radius > 0)
                {
                    path.AddRoundRect(rect, radius, radius);
                }
                else
                {
                    path.AddRect(rect);
                }

                break;
            case EllipseOutline e:
                path.AddOval(SKRect.Create((float)e.Width.Points, (float)e.Height.Points));
                break;
            case PathOutline p:
                AddPath(path, p.Path);
                break;
            default:
                path.Dispose();
                throw new NotSupportedException($"No path for {outline.GetType().Name}.");
        }

        return path;
    }

    private static void AddPath(SKPath path, PathGeometry geometry)
    {
        path.FillType = geometry.FillRule == FillRule.EvenOdd ? SKPathFillType.EvenOdd : SKPathFillType.Winding;
        foreach (var figure in geometry.Figures)
        {
            path.MoveTo(Point(figure.Start));
            foreach (var segment in figure.Segments)
            {
                switch (segment)
                {
                    case LineSegment l:
                        path.LineTo(Point(l.To));
                        break;
                    case CubicSegment c:
                        path.CubicTo(Point(c.Control1), Point(c.Control2), Point(c.To));
                        break;
                    default:
                        throw new NotSupportedException($"No path for {segment.GetType().Name}.");
                }
            }

            if (figure.Closed)
            {
                path.Close();
            }
        }
    }

    public static SKPoint Point(LengthPoint p) => new((float)p.X.Points, (float)p.Y.Points);
}
