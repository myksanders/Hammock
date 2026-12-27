using System.Numerics;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// The nodes that move a picture's points about: warp, transform and streak blur (ADR 0059). Each takes its input over whatever
/// area it needs (<see cref="EffectRaster.Elsewhere"/>), so nothing is missing at the edge of what is being drawn.
/// </summary>
internal static class Moves
{
    /// <summary>An input's pixels around those being drawn, numbered as they are: (0, 0) is the drawing's first, and others may be negative.</summary>
    internal readonly struct Window
    {
        private readonly Vector4[] _pixels;
        private readonly int _x;
        private readonly int _y;
        private readonly bool _endless;

        private Window(Vector4[] pixels, int x, int y, int width, int height, bool endless) =>
            (_pixels, _x, _y, Width, Height, _endless) = (pixels, x, y, width, height, endless);

        public int Width { get; }

        public int Height { get; }

        public int X => _x;

        public int Y => _y;

        /// <summary>
        /// <paramref name="input"/> over the drawing and <paramref name="across"/> and <paramref name="down"/> pixels more on each side,
        /// as far as there is anything to see. Null when there is nothing at all. With <paramref name="spreads"/> there is as much room
        /// again around what there is to see, for what is worked out in the window itself to spread into.
        /// </summary>
        public static Window? Of(EffectRaster r, Effect input, double across, double down, bool spreads = false)
        {
            // An input without end is taken as far as is reasonable, and its edge goes on past that.
            var most = 2 * Math.Max(r.Width, r.Height);
            var (mx, my) = ((int)Math.Min(Math.Ceiling(across) + 1, most), (int)Math.Min(Math.Ceiling(down) + 1, most));
            var (x0, y0, x1, y1) = (-mx, -my, r.Width + mx, r.Height + my);
            var box = EffectMeasure.Painted(input, r.Boxes);
            if (box is { } b)
            {
                (mx, my) = ((int)Math.Min(Math.Ceiling(across) + 1, 1e6), (int)Math.Min(Math.Ceiling(down) + 1, 1e6));
                var (roomX, roomY) = spreads ? (mx, my) : (1, 1);
                x0 = (int)Math.Max(-mx, Math.Floor((b.X - r.Area.X) * r.ScaleX) - roomX);
                y0 = (int)Math.Max(-my, Math.Floor((b.Y - r.Area.Y) * r.ScaleY) - roomY);
                x1 = (int)Math.Min(r.Width + mx, Math.Ceiling((b.Right - r.Area.X) * r.ScaleX) + roomX);
                y1 = (int)Math.Min(r.Height + my, Math.Ceiling((b.Bottom - r.Area.Y) * r.ScaleY) + roomY);
            }

            if (x1 <= x0 || y1 <= y0)
            {
                return null;
            }

            var area = new RectD(r.Area.X + (x0 / r.ScaleX), r.Area.Y + (y0 / r.ScaleY), (x1 - x0) / r.ScaleX, (y1 - y0) / r.ScaleY);
            using var image = r.Elsewhere(input, area, x1 - x0, y1 - y0);
            return new Window(EffectNodes.ReadBlended(image), x0, y0, x1 - x0, y1 - y0, box is null);
        }

        /// <summary>A picture by its own pixels.</summary>
        public static Window Of(SKImage image, bool endless) => new(EffectNodes.ReadBlended(image), 0, 0, image.Width, image.Height, endless);

        /// <summary>The same place with other pixels.</summary>
        public Window With(Vector4[] pixels) => new(pixels, _x, _y, Width, Height, _endless);

        /// <summary>The picture at a point in pixels, (0.5, 0.5) the middle of the first: blended from the four around it.</summary>
        public Vector4 At(double x, double y)
        {
            var (fx, fy) = (x - 0.5 - _x, y - 0.5 - _y);
            var (x0, y0) = ((int)Math.Floor(fx), (int)Math.Floor(fy));
            var (tx, ty) = ((float)(fx - x0), (float)(fy - y0));
            if (x0 >= 0 && y0 >= 0 && x0 < Width - 1 && y0 < Height - 1)
            {
                var i = (y0 * Width) + x0;
                var above = _pixels[i] + ((_pixels[i + 1] - _pixels[i]) * tx);
                var below = _pixels[i + Width] + ((_pixels[i + Width + 1] - _pixels[i + Width]) * tx);
                return above + ((below - above) * ty);
            }

            return Vector4.Lerp(
                Vector4.Lerp(Edge(x0, y0), Edge(x0 + 1, y0), tx),
                Vector4.Lerp(Edge(x0, y0 + 1), Edge(x0 + 1, y0 + 1), tx), ty);
        }

        private Vector4 Edge(int x, int y) =>
            _endless ? _pixels[(Math.Clamp(y, 0, Height - 1) * Width) + Math.Clamp(x, 0, Width - 1)]
            : x >= 0 && y >= 0 && x < Width && y < Height ? _pixels[(y * Width) + x] : default;
    }

    // Where the second part of a warp's picture is taken from, in points: far enough that the two don't move together.
    private const double OtherX = 97.3;
    private const double OtherY = -61.8;

    public static SKImage Warp(EffectRaster r, WarpEffect w)
    {
        var amount = w.Amount.Points * r.Scale;
        if (amount == 0 || w.By is EmptyPicture)
        {
            var same = r.Image(w.Picture);
            return r.Paint(c => c.DrawImage(same, 0, 0));
        }

        if (Window.Of(r, w.Picture, Math.Abs(amount), Math.Abs(amount)) is not { } picture)
        {
            return r.Paint(_ => { });
        }

        var (width, height) = (r.Width, r.Height);
        var first = Light(r.Image(w.By), width, height);
        float[] second = [];
        if (w.Way == LookWarp.BothWays)
        {
            using var other = r.Elsewhere(w.By, r.Area with { X = r.Area.X + OtherX, Y = r.Area.Y + OtherY }, width, height);
            second = Light(other, width, height);
        }

        var a = w.Angle * Math.PI / 180;
        var (ax, ay) = (Math.Cos(a), -Math.Sin(a));
        var result = new Vector4[width * height];
        Bands.For(width, height, (from, to) =>
        {
            for (var y = from; y < to; y++)
            {
                var (above, below) = (Math.Max(0, y - 1) * width, Math.Min(height - 1, y + 1) * width);
                for (var x = 0; x < width; x++)
                {
                    var i = (y * width) + x;
                    double dx, dy;
                    switch (w.Way)
                    {
                        case LookWarp.AlongAngle:
                            (dx, dy) = (first[i] * ax, first[i] * ay);
                            break;
                        case LookWarp.BySlope:
                            // The way a surface as high as the picture is light faces, the amount high at white: how far glass bends what is behind it.
                            var here = y * width;
                            var (left, right) = (Math.Max(0, x - 1), Math.Min(width - 1, x + 1));
                            var sx = ((first[above + right] + (2 * first[here + right]) + first[below + right]) - (first[above + left] + (2 * first[here + left]) + first[below + left])) / 16 * amount;
                            var sy = ((first[below + left] + (2 * first[below + x]) + first[below + right]) - (first[above + left] + (2 * first[above + x]) + first[above + right])) / 16 * amount;
                            var steep = Math.Sqrt((sx * sx) + (sy * sy) + 1);
                            (dx, dy) = (-sx / steep, -sy / steep);
                            break;
                        default:
                            (dx, dy) = (first[i], second[i]);
                            break;
                    }

                    result[i] = picture.At(x + 0.5 - (dx * amount), y + 0.5 - (dy * amount));
                }
            }
        });
        return EffectNodes.WriteBlended(r, result);
    }

    // Brightness from −1 (black) to 1 (white); middle grey and nothing are 0.
    private static float[] Light(SKImage image, int width, int height)
    {
        var pixels = EffectNodes.ReadBlended(image);
        var light = new float[pixels.Length];
        Bands.For(width, height, (from, to) =>
        {
            for (var i = from * width; i < to * width; i++)
            {
                var p = pixels[i];
                light[i] = (2 * ((0.2126f * p.X) + (0.7152f * p.Y) + (0.0722f * p.Z))) - p.W;
            }
        });
        return light;
    }

    // The input drawn anew at the size it will have, not its pixels enlarged, so a layer grown to twice its size is as sharp as one
    // drawn that large.
    public static SKImage Transform(EffectRaster r, TransformEffect t)
    {
        var matrix = EffectMeasure.MatrixOf(t, r.Boxes.Outline);
        if (matrix.Invert() is not { } back)
        {
            return r.Paint(_ => { });
        }

        // What of the input shows here.
        var needed = Placed(back, r.Area);
        if (EffectMeasure.Painted(t.Picture, r.Boxes) is { } painted)
        {
            var edge = 1 / r.Scale / Math.Min(t.Across, t.Down);
            var around = new RectD(painted.X - edge, painted.Y - edge, painted.Width + (2 * edge), painted.Height + (2 * edge));
            if (EffectPictures.Intersect(needed, around) is not { } shows)
            {
                return r.Paint(_ => { });
            }

            needed = shows;
        }

        if (t.Turn == 0)
        {
            // Not turned, its pixels can be the very ones drawn: whole pixels of ours, back in the input's space.
            var at = Placed(matrix, needed);
            var (x0, y0) = (Math.Max(0, (int)Math.Floor((at.X - r.Area.X) * r.ScaleX)), Math.Max(0, (int)Math.Floor((at.Y - r.Area.Y) * r.ScaleY)));
            var (x1, y1) = (Math.Min(r.Width, (int)Math.Ceiling((at.Right - r.Area.X) * r.ScaleX)), Math.Min(r.Height, (int)Math.Ceiling((at.Bottom - r.Area.Y) * r.ScaleY)));
            if (x1 <= x0 || y1 <= y0)
            {
                return r.Paint(_ => { });
            }

            var whole = new RectD(r.Area.X + (x0 / r.ScaleX), r.Area.Y + (y0 / r.ScaleY), (x1 - x0) / r.ScaleX, (y1 - y0) / r.ScaleY);
            using var same = r.Elsewhere(t.Picture, Placed(back, whole), x1 - x0, y1 - y0);
            return r.Paint(c =>
            {
                c.Translate(t.MirrorAcross ? x1 : x0, t.MirrorDown ? y1 : y0);
                c.Scale(t.MirrorAcross ? -1 : 1, t.MirrorDown ? -1 : 1);
                c.DrawImage(same, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
            });
        }

        var (wide, tall) = (needed.Width * r.Scale * t.Across, needed.Height * r.Scale * t.Down);
        var less = Math.Min(1, Math.Sqrt(((4.0 * r.Width * r.Height) + 65536) / Math.Max(1, wide * tall)));
        var (width, height) = ((int)Math.Clamp(Math.Ceiling(wide * less), 1, 16384), (int)Math.Clamp(Math.Ceiling(tall * less), 1, 16384));
        using var picture = r.Elsewhere(t.Picture, needed, width, height);
        var place = r.PointsToPixels.PreConcat(LookShapes.Matrix(matrix));
        return r.PaintPixels(c =>
        {
            c.Concat(place);
            c.DrawImage(picture, SKRect.Create((float)needed.X, (float)needed.Y, (float)needed.Width, (float)needed.Height), new SKSamplingOptions(SKCubicResampler.CatmullRom));
        });
    }

    private static RectD Placed(Affine m, RectD r) =>
        RectD.Around([m.Apply(new(r.X, r.Y)), m.Apply(new(r.Right, r.Y)), m.Apply(new(r.X, r.Bottom)), m.Apply(new(r.Right, r.Bottom))]);

    // Averages the picture over a stretch of moves, all of one kind: along a line, about a point, or out from one. The last two, when
    // long, are done in circles and rays instead (Swirls). A long streak would need hundreds of samples a pixel. In rounds it needs a few each: the first averages neighbours, the next averages those
    // averages further apart, and so on.
    public static SKImage Streak(EffectRaster r, StreakBlurEffect s)
    {
        var length = s.Length.Points * r.Scale;
        var outline = r.Boxes.Outline;
        var radius = EffectMeasure.StreakRadius(outline) * r.Scale;
        var (cx, cy) = ((outline.Centre.X - r.Area.X) * r.ScaleX, (outline.Centre.Y - r.Area.Y) * r.ScaleY);
        var share = s.Way switch
        {
            LookStreak.AroundMiddle => Math.Min(length / radius, 2 * Math.PI), // no more than once round
            LookStreak.OutFromMiddle => Math.Min(length / radius, 4),
            _ => length,
        };
        var a = s.Angle * Math.PI / 180;
        var (ax, ay) = (Math.Cos(a), -Math.Sin(a));

        // The furthest a point here is from the middle, and how far a move may take it from here.
        var far = Math.Sqrt(Math.Pow(Math.Max(Math.Abs(cx), Math.Abs(r.Width - cx)), 2) + Math.Pow(Math.Max(Math.Abs(cy), Math.Abs(r.Height - cy)), 2));
        var (across, down, longest) = s.Way switch
        {
            LookStreak.AlongAngle => (Math.Abs(ax) * length / 2, Math.Abs(ay) * length / 2, length),
            LookStreak.AroundMiddle => (far * Math.Min(share / 2, 2), far * Math.Min(share / 2, 2), far * share),
            _ => (far * (Math.Exp(share / 2) - 1), far * (Math.Exp(share / 2) - 1), far * (Math.Exp(share / 2) - Math.Exp(-share / 2))),
        };
        if (longest < 0.5)
        {
            var same = r.Image(s.Picture);
            return r.Paint(c => c.DrawImage(same, 0, 0));
        }

        if (longest > 16 && s.Way != LookStreak.AlongAngle)
        {
            return Swirls.Draw(r, s, new Vector2((float)cx, (float)cy), share / 2);
        }

        if (Window.Of(r, s.Picture, across, down, spreads: true) is not { } window)
        {
            return r.Paint(_ => { });
        }

        var samples = Math.Ceiling(Math.Min(longest, 4096)) + 1;
        var rounds = samples <= 6 ? 1 : samples <= 64 ? 2 : samples <= 512 ? 3 : 4;
        var each = (int)Math.Ceiling(Math.Pow(samples, 1.0 / rounds) - 1e-9);
        var step = share / Math.Pow(each, rounds);
        for (var round = 0; round < rounds; round++, step *= each)
        {
            window = window.With(Averaged(window, [.. Enumerable.Range(0, each).Select(k => Move((k - ((each - 1) / 2.0)) * step))]));
        }

        var result = new Vector4[r.Width * r.Height];
        Bands.For(r.Width, r.Height, (from, to) =>
        {
            for (var y = from; y < to; y++)
            {
                for (var x = 0; x < r.Width; x++)
                {
                    result[(y * r.Width) + x] = window.At(x + 0.5, y + 0.5);
                }
            }
        });
        return EffectNodes.WriteBlended(r, result);

        // One move, as x' = m11·x + m21·y + dx and y' = m12·x + m22·y + dy in the drawing's pixels.
        Affine Move(double by) => s.Way switch
        {
            LookStreak.AlongAngle => Affine.Translation(ax * by, ay * by),
            LookStreak.AroundMiddle => About(Affine.Rotation(by * 180 / Math.PI)),
            _ => About(Affine.Scale(Math.Exp(by), Math.Exp(by))),
        };

        Affine About(Affine m) => Affine.Translation(-cx, -cy).Then(m).Then(Affine.Translation(cx, cy));
    }

    private static Vector4[] Averaged(Window from, Affine[] moves)
    {
        var result = new Vector4[from.Width * from.Height];
        Bands.For(from.Width, from.Height, (top, bottom) =>
        {
            for (var y = top; y < bottom; y++)
            {
                for (var x = 0; x < from.Width; x++)
                {
                    var (px, py) = (x + from.X + 0.5, y + from.Y + 0.5);
                    var sum = Vector4.Zero;
                    foreach (var m in moves)
                    {
                        sum += from.At((m.M11 * px) + (m.M21 * py) + m.Dx, (m.M12 * px) + (m.M22 * py) + m.Dy);
                    }

                    result[(y * from.Width) + x] = sum / moves.Length;
                }
            }
        });
        return result;
    }
}
