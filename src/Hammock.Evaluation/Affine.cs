using Hammock.Model.Templates;

namespace Hammock.Evaluation;

/// <summary>A point in points (1/72 inch), y down.</summary>
public readonly record struct PointD(double X, double Y)
{
    public static PointD operator +(PointD a, PointD b) => new(a.X + b.X, a.Y + b.Y);

    public static PointD operator -(PointD a, PointD b) => new(a.X - b.X, a.Y - b.Y);
}

/// <summary>A rectangle in points.</summary>
public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public PointD Centre => new(X + (Width / 2), Y + (Height / 2));

    public bool IsEmpty => Width <= 0 && Height <= 0;

    public bool Contains(PointD p) => p.X >= X && p.X <= Right && p.Y >= Y && p.Y <= Bottom;

    public bool Intersects(RectD r) => r.X <= Right && r.Right >= X && r.Y <= Bottom && r.Bottom >= Y;

    public RectD Union(RectD r) => FromCorners(Math.Min(X, r.X), Math.Min(Y, r.Y), Math.Max(Right, r.Right), Math.Max(Bottom, r.Bottom));

    public static RectD FromCorners(double left, double top, double right, double bottom) => new(left, top, right - left, bottom - top);

    /// <summary>The smallest rectangle holding all <paramref name="points"/>.</summary>
    public static RectD Around(IEnumerable<PointD> points)
    {
        var list = points.ToList();
        return list.Count == 0
            ? default
            : FromCorners(list.Min(p => p.X), list.Min(p => p.Y), list.Max(p => p.X), list.Max(p => p.Y));
    }
}

/// <summary>
/// A 2-D affine transform in points: x' = M11·x + M21·y + Dx, y' = M12·x + M22·y + Dy. Used to place layers on the
/// card, hit-test them and draw selection handles.
/// </summary>
public readonly record struct Affine(double M11, double M12, double M21, double M22, double Dx, double Dy)
{
    public static Affine Identity { get; } = new(1, 0, 0, 1, 0, 0);

    public static Affine Translation(double x, double y) => new(1, 0, 0, 1, x, y);

    public static Affine Scale(double x, double y) => new(x, 0, 0, y, 0, 0);

    public static Affine Rotation(double degrees)
    {
        var r = degrees * Math.PI / 180;
        var (cos, sin) = (Math.Cos(r), Math.Sin(r));
        return new(cos, sin, -sin, cos, 0, 0);
    }

    /// <summary>A layer's transform: move to (X, Y), then rotate and scale about that point.</summary>
    public static Affine Of(Transform t)
    {
        ArgumentNullException.ThrowIfNull(t);
        return Scale(t.ScaleX, t.ScaleY).Then(Rotation(t.Rotation)).Then(Translation(t.X.Points, t.Y.Points));
    }

    /// <summary>This transform followed by <paramref name="next"/>.</summary>
    public Affine Then(Affine next) => new(
        (M11 * next.M11) + (M12 * next.M21),
        (M11 * next.M12) + (M12 * next.M22),
        (M21 * next.M11) + (M22 * next.M21),
        (M21 * next.M12) + (M22 * next.M22),
        (Dx * next.M11) + (Dy * next.M21) + next.Dx,
        (Dx * next.M12) + (Dy * next.M22) + next.Dy);

    public PointD Apply(PointD p) => new((M11 * p.X) + (M21 * p.Y) + Dx, (M12 * p.X) + (M22 * p.Y) + Dy);

    public double Determinant => (M11 * M22) - (M12 * M21);

    /// <summary>The reverse transform, or null when this one flattens everything onto a line.</summary>
    public Affine? Invert()
    {
        var det = Determinant;
        if (Math.Abs(det) < 1e-12)
        {
            return null;
        }

        return new Affine(
            M22 / det, -M12 / det, -M21 / det, M11 / det,
            ((M21 * Dy) - (M22 * Dx)) / det, ((M12 * Dx) - (M11 * Dy)) / det);
    }
}
