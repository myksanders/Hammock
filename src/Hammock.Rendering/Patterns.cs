using System.Numerics;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// The pattern node (ADR 0059): marks in even rows over the card, worked out from where each pixel lies. The share of a cell its
/// mark covers is the thickness, whatever the kind, so a halftone is as dark as what it is made from. Each mark has one
/// thickness, from the tone about its own middle, so dots stay round. Marks finer than the pixels fade to their average.
/// </summary>
internal static class Patterns
{
    // In pixels across a cell: from here down there is only the average, and from here up only the marks.
    private const double Gone = 1.5;
    private const double Whole = 3;

    // The dark line beside a thread where another passes under it, in cells.
    private const double UnderGap = 0.07;

    private const int Shares = 32;

    // A pattern's average grey for each share, which is not the share itself once marks are rounded.
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(LookPattern, bool), float[]> Averages = new();

    private static readonly double Root3 = Math.Sqrt(3);

    public static SKImage Draw(EffectRaster r, PatternEffect p)
    {
        var size = p.Size.Points;
        var a = p.Angle * Math.PI / 180;
        var (cos, sin) = (Math.Cos(a), -Math.Sin(a));
        var tone = p.Tone is { } from ? Tone.Of(r, from, size) : null;
        var average = Averages.GetOrAdd((p.Kind, p.Rounded), key => Averaged(key.Item1, key.Item2));
        var pixel = 1 / (size * r.Scale); // in cells
        var middle = r.Boxes.Outline.Centre;
        var rays = Math.Max(3, Math.Round(2 * Math.PI * EffectMeasure.StreakRadius(r.Boxes.Outline) / size));
        var result = new Vector4[r.Width * r.Height];
        Bands.For(r.Width, r.Height, (top, bottom) =>
        {
            for (var y = top; y < bottom; y++)
            {
                var py = r.Area.Y + ((y + 0.5) / r.ScaleY);
                for (var x = 0; x < r.Width; x++)
                {
                    var px = r.Area.X + ((x + 0.5) / r.ScaleX);
                    double value, wide, here;
                    if (p.Kind == LookPattern.Rays)
                    {
                        var (dx, dy) = (px - middle.X, py - middle.Y);
                        var out_ = Math.Max(Math.Sqrt((dx * dx) + (dy * dy)), 1e-6);
                        var round = Math.Atan2((dx * sin) - (dy * cos), (dx * cos) + (dy * sin)) / (2 * Math.PI) * rays; // anticlockwise, in rays
                        wide = rays / (2 * Math.PI * out_ * r.Scale);

                        // The rays are one more than half a cell on at the angle itself, so one points along it.
                        double Of(double ray)
                        {
                            var at = (ray / rays * 2 * Math.PI) + a;
                            return Share(middle.X + (Math.Cos(at) * out_), middle.Y - (Math.Sin(at) * out_));
                        }

                        var cell = Math.Floor(round + 0.5);
                        here = tone is null ? p.Thickness : Of(cell);
                        value = Band(round + 0.5 - cell, here, tone is null ? here : Of(cell - 1), tone is null ? here : Of(cell + 1), wide, p.Rounded);
                    }
                    else
                    {
                        // Cells, along the angle and across it.
                        var (u, v) = (((px * cos) + (py * sin)) / size, ((py * cos) - (px * sin)) / size);
                        double At(double cu, double cv) => Share(((cu * cos) - (cv * sin)) * size, ((cu * sin) + (cv * cos)) * size);
                        wide = pixel;
                        value = Mark(p.Kind, p.Rounded, u, v, wide, At);
                        here = tone is null ? p.Thickness : Share(px, py);
                    }

                    var keep = Math.Clamp(((1 / wide) - Gone) / (Whole - Gone), 0, 1);
                    if (keep < 1)
                    {
                        var at = Math.Clamp(here, 0, 1) * Shares;
                        var low = Math.Min((int)at, Shares - 1);
                        value = (value * keep) + ((average[low] + ((average[low + 1] - average[low]) * (at - low))) * (1 - keep));
                    }

                    var grey = (float)Math.Clamp(value, 0, 1);
                    result[(y * r.Width) + x] = new Vector4(grey, grey, grey, 1);
                }
            }
        });
        return EffectNodes.WriteBlended(r, result);

        double Share(double x, double y) => tone is null ? p.Thickness : p.Thickness * tone.At((x - r.Area.X) * r.ScaleX, (y - r.Area.Y) * r.ScaleY);
    }

    /// <summary>
    /// How white the pattern is at (<paramref name="u"/>, <paramref name="v"/>), in cells, for a pixel <paramref name="wide"/> cells across;
    /// <paramref name="share"/> gives the share a mark in the middle of a cell covers.
    /// </summary>
    private static double Mark(LookPattern kind, bool rounded, double u, double v, double wide, Func<double, double, double> share)
    {
        switch (kind)
        {
            case LookPattern.Lines:
            {
                var line = Math.Floor(v);
                return Band(v - line, share(u, line + 0.5), share(u, line - 0.5), share(u, line + 1.5), wide, rounded);
            }

            case LookPattern.Dots:
            {
                // The four dots around a point are all that can reach it, even when they merge.
                var (i, j) = (Math.Floor(u - 0.5), Math.Floor(v - 0.5));
                var best = 0.0;
                for (var n = 0; n < 4; n++)
                {
                    var (cu, cv) = (i + (n & 1) + 0.5, j + (n >> 1) + 0.5);
                    var radius = DotRadius(share(cu, cv));
                    if (radius <= 0)
                    {
                        continue;
                    }

                    var d = Math.Sqrt(((u - cu) * (u - cu)) + ((v - cv) * (v - cv)));
                    var pixels = radius / wide;

                    // A dot smaller than a pixel would come out too large and too strong: as much fainter as it should be.
                    var true_ = pixels < 0.5 ? 3 * pixels * pixels / Math.Pow(pixels + 0.5, 3) : pixels * pixels / ((pixels * pixels) + (1 / 12.0));
                    best = Math.Max(best, rounded ? (d < radius ? Math.Sqrt(1 - (d * d / (radius * radius))) : 0) : Cover(d - radius, wide) * true_);
                }

                return best;
            }

            case LookPattern.Checks:
                return Checks(u, v, wide, share, rounded);
            case LookPattern.Hexagons:
            {
                // The nearest of two rows of middles, one between the other: each cell a hexagon one wide.
                var (ax, ay) = (Wrap(u, 1) - 0.5, Wrap(v, Root3) - (Root3 / 2));
                var (bx, by) = (Wrap(u - 0.5, 1) - 0.5, Wrap(v - (Root3 / 2), Root3) - (Root3 / 2));
                var (x, y) = (ax * ax) + (ay * ay) < (bx * bx) + (by * by) ? (ax, ay) : (bx, by);
                var inner = Math.Sqrt(Math.Clamp(share(u - x, v - y), 0, 1)) / 2;
                var out_ = Math.Max(Math.Abs(x), (Math.Abs(x) / 2) + (Math.Abs(y) * Root3 / 2)); // to the flat side it is nearest, a half at the cell's edge
                return rounded ? Pillow(out_, inner) : Math.Max(Cover(out_ - inner, wide), Cover(1 - out_ - inner, wide) * (inner > 0 ? 1 : 0));
            }

            default:
                return Weave(u, v, wide, share(u, v), rounded);
        }
    }

    // Across a band one cell wide, its middle at a half, with the ones beside it: exactly as much of the pixel as they cover.
    private static double Band(double v, double share, double before, double after, double wide, bool rounded)
    {
        double Lies(double middle, double width) => Math.Max(0, Math.Min(v + (wide / 2), middle + (width / 2)) - Math.Max(v - (wide / 2), middle - (width / 2)));
        if (!rounded)
        {
            return Math.Min(1, (Lies(0.5, share) + Lies(-0.5, before) + Lies(1.5, after)) / wide);
        }

        var off = share <= 0 ? 1 : Math.Abs(v - 0.5) / (share / 2);
        return off < 1 ? Math.Sqrt(1 - (off * off)) : 0;
    }

    // Squares on every other cell. Past a half they meet, and what is left of the black ones shrinks instead.
    private static double Checks(double u, double v, double wide, Func<double, double, double> share, bool rounded)
    {
        var (i, j) = (Math.Floor(u), Math.Floor(v));
        var (x, y) = (u - i - 0.5, v - j - 0.5);
        var out_ = Math.Max(Math.Abs(x), Math.Abs(y));
        var white = ((long)i + (long)j) % 2 == 0;
        var (si, sj) = Math.Abs(x) > Math.Abs(y) ? (i + Math.Sign(x), j) : (i, j + Math.Sign(y)); // the cell beside it here
        double Half(double part) => Math.Sqrt(Math.Clamp(part, 0, 1) / 2);
        if (white)
        {
            var own = share(i + 0.5, j + 0.5);
            var half = Half(own);
            var beside = Half(1 - share(si + 0.5, sj + 0.5));
            return rounded ? Pillow(out_, Math.Min(half, 0.5))
                : half < 0.5 ? Cover(out_ - half, wide)
                : 1 - (Cover(1 - out_ - beside, wide) * (beside > 0 ? 1 : 0));
        }

        var hole = Half(1 - share(i + 0.5, j + 0.5));
        var next = Half(share(si + 0.5, sj + 0.5));
        return rounded ? 0
            : hole < 0.5 ? 1 - (Cover(out_ - hole, wide) * (hole > 0 ? 1 : 0))
            : Cover(1 - out_ - next, wide) * (next > 0 ? 1 : 0);
    }

    // Threads over and under each other, one each way a cell. Rounded, each is as high as a round thread bending over and under
    // the others; crisp, the one below stops just short of the one above.
    private static double Weave(double u, double v, double wide, double share, bool rounded)
    {
        var width = 1 - Math.Sqrt(1 - Math.Clamp(share, 0, 1)); // of a thread, so that both ways together cover the share
        if (width <= 0)
        {
            return 0;
        }

        var (i, j) = (Math.Floor(u), Math.Floor(v));
        var (x, y) = (u - i - 0.5, v - j - 0.5);
        var over = ((long)i + (long)j) % 2 == 0 ? 1 : -1; // the thread running along v is above here
        var (alongV, alongU) = (Cover(Math.Abs(x) - (width / 2), wide), Cover(Math.Abs(y) - (width / 2), wide));
        if (!rounded)
        {
            var (top, below, off) = over > 0 ? (alongV, alongU, Math.Abs(x)) : (alongU, alongV, Math.Abs(y));
            return Math.Max(top, below * (1 - Cover(off - (width / 2) - UnderGap, wide)));
        }

        double High(double off, double cover, double bend)
        {
            var part = Math.Min(1, off / (width / 2));
            return cover * ((0.5 * Math.Sqrt(1 - (part * part))) + 0.25 + (0.25 * bend));
        }

        return Math.Max(High(Math.Abs(x), alongV, over * Math.Cos(Math.PI * y)), High(Math.Abs(y), alongU, -over * Math.Cos(Math.PI * x)));
    }

    private static double Cover(double outside, double wide) => Math.Clamp(0.5 - (outside / wide), 0, 1);

    // A flat mark swelling towards its middle.
    private static double Pillow(double out_, double half)
    {
        var inside = half <= 0 ? 0 : Math.Clamp(1 - (out_ / half), 0, 1);
        return Math.Sqrt(inside * (2 - inside));
    }

    private static double Wrap(double value, double by) => value - (Math.Floor(value / by) * by);

    // The radius, in cells, of dots that cover a share of the whole: past where they meet, less the parts that overlap.
    private static readonly double[] Radii = MakeRadii();

    private static double DotRadius(double share)
    {
        if (share <= 0)
        {
            return 0;
        }

        if (share < Math.PI / 4)
        {
            return Math.Sqrt(share / Math.PI);
        }

        var at = Math.Min(1, share) * (Radii.Length - 1);
        var low = Math.Min((int)at, Radii.Length - 2);
        return Radii[low] + ((Radii[low + 1] - Radii[low]) * (at - low));
    }

    private static double[] MakeRadii()
    {
        static double Area(double r) => r <= 0.5 ? Math.PI * r * r : (Math.PI * r * r) - (4 * ((r * r * Math.Acos(0.5 / r)) - (0.5 * Math.Sqrt((r * r) - 0.25))));
        var radii = new double[1025];
        for (var i = 0; i < radii.Length; i++)
        {
            var (low, high) = (0.0, Math.Sqrt(0.5));
            for (var n = 0; n < 40; n++)
            {
                var r = (low + high) / 2;
                (low, high) = Area(r) < i / 1024.0 ? (r, high) : (low, r);
            }

            radii[i] = high;
        }

        return radii;
    }

    private static float[] Averaged(LookPattern kind, bool rounded)
    {
        const int Fine = 48;
        var flat = kind == LookPattern.Rays ? LookPattern.Lines : kind;
        var (across, down) = flat switch { LookPattern.Hexagons => (1, Root3), LookPattern.Checks or LookPattern.Weave => (2, 2), _ => (1.0, 1.0) };
        return
        [
            .. Enumerable.Range(0, Shares + 1).Select(s =>
            {
                var sum = 0.0;
                for (var i = 0; i < Fine * Fine; i++)
                {
                    sum += Mark(flat, rounded, ((i % Fine) + 0.5) / Fine * across, ((i / Fine) + 0.5) / Fine * down, 2.0 / Fine, (_, _) => s / (double)Shares);
                }

                return (float)(sum / (Fine * Fine));
            }),
        ];
    }

    /// <summary>How light a picture is, averaged over about a cell, so a mark's thickness is that of all it stands for.</summary>
    private sealed class Tone
    {
        private readonly float[] _light;
        private readonly int _margin;
        private readonly int _width;
        private readonly int _height;

        private Tone(float[] light, int margin, int width, int height) => (_light, _margin, _width, _height) = (light, margin, width, height);

        public static Tone Of(EffectRaster r, Effect tone, double size)
        {
            // Marks just past the edge show here too, and each averages half a cell around it.
            var margin = (int)Math.Min(Math.Ceiling(size * r.Scale * 1.6) + 1, 2048);
            var (width, height) = (r.Width + (2 * margin), r.Height + (2 * margin));
            var area = new RectD(r.Area.X - (margin / r.ScaleX), r.Area.Y - (margin / r.ScaleY), width / r.ScaleX, height / r.ScaleY);
            using var image = r.Elsewhere(tone, area, width, height);
            var pixels = EffectNodes.ReadBlended(image);
            var light = new float[pixels.Length];
            Bands.For(width, height, (from, to) =>
            {
                for (var i = from * width; i < to * width; i++)
                {
                    light[i] = Math.Clamp((0.2126f * pixels[i].X) + (0.7152f * pixels[i].Y) + (0.0722f * pixels[i].Z), 0, 1);
                }
            });
            var reach = (int)Math.Round(size * r.Scale * 0.35);
            return new Tone(reach < 1 ? light : Averaged(Averaged(light, width, height, reach, 1, width), height, width, reach, width, 1), margin, width, height);
        }

        // Each value averaged with those up to reach either side of it, along lines whose values lie step apart.
        private static float[] Averaged(float[] values, int length, int lines, int reach, int step, int next)
        {
            var result = new float[values.Length];
            Bands.For(length, lines, (from, to) =>
            {
                for (var line = from; line < to; line++)
                {
                    var start = line * next;
                    var sum = 0.0;
                    for (var k = -reach; k <= reach; k++)
                    {
                        sum += values[start + (Math.Clamp(k, 0, length - 1) * step)];
                    }

                    for (var i = 0; i < length; i++)
                    {
                        result[start + (i * step)] = (float)(sum / ((2 * reach) + 1));
                        sum += values[start + (Math.Min(length - 1, i + reach + 1) * step)] - values[start + (Math.Max(0, i - reach) * step)];
                    }
                }
            });
            return result;
        }

        /// <summary>The tone at a point in the drawing's pixels.</summary>
        public double At(double x, double y)
        {
            var (fx, fy) = (Math.Clamp(x + _margin - 0.5, 0, _width - 1.001), Math.Clamp(y + _margin - 0.5, 0, _height - 1.001));
            var (x0, y0) = ((int)fx, (int)fy);
            var (tx, ty) = (fx - x0, fy - y0);
            var i = (y0 * _width) + x0;
            var above = _light[i] + ((_light[i + 1] - _light[i]) * tx);
            var below = _light[i + _width] + ((_light[i + _width + 1] - _light[i + _width]) * tx);
            return above + ((below - above) * ty);
        }
    }
}
