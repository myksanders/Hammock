using System.Numerics;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Rows of colours run over a picture: the gradient and gradient map nodes with more than two or three colours, or running
/// more than once (ADR 0059). Each pixel takes the average of the part of the row it covers, not the colour at its middle, so
/// a run finer than the pixels fades to its average instead of shimmering, and where one run meets the next is a clean edge.
/// </summary>
internal static class Ramps
{
    /// <summary>A row of colours that can be averaged over any stretch at once.</summary>
    internal sealed class Ramp
    {
        private const int Steps = 1024;

        // Colours at each step, and the sum of all before it.
        private readonly Vector4[] _sums = new Vector4[Steps + 1];
        private readonly Vector4 _first;
        private readonly Vector4 _last;
        private readonly double _repeat;
        private readonly double _shift;
        private readonly bool _runs;

        /// <param name="stops">The colours in order of place, with one at 0 and one at 1.</param>
        /// <param name="repeat">How many runs there are over 0 to 1.</param>
        /// <param name="shift">Where in a run 0 is.</param>
        /// <param name="runs">Whether runs follow each other for ever; otherwise the ends' colours go on past them.</param>
        public Ramp(IReadOnlyList<(double Place, SKColor Colour)> stops, double repeat, double shift, bool runs)
        {
            (_repeat, _shift, _runs) = (repeat, shift, runs);
            var colours = stops.Select(s => (s.Place, Colour: new Vector4(s.Colour.Red, s.Colour.Green, s.Colour.Blue, s.Colour.Alpha) / 255)).ToList();
            (_first, _last) = (colours[0].Colour, colours[^1].Colour);
            var at = 0;
            for (var i = 0; i < Steps; i++)
            {
                var place = (i + 0.5) / Steps;
                while (at < colours.Count - 2 && colours[at + 1].Place <= place)
                {
                    at++;
                }

                var (a, b) = (colours[at], colours[at + 1]);
                var span = b.Place - a.Place;
                var colour = span <= 0 ? b.Colour : Vector4.Lerp(a.Colour, b.Colour, (float)Math.Clamp((place - a.Place) / span, 0, 1));
                _sums[i + 1] = _sums[i] + (colour / Steps);
            }
        }

        /// <summary>The average colour from <paramref name="width"/> / 2 before <paramref name="t"/> to as much after it.</summary>
        public Vector4 At(double t, double width)
        {
            var (at, over) = ((t * _repeat) + _shift, Math.Max(width * _repeat, 2.0 / Steps));
            if (_runs)
            {
                at -= Math.Floor(at); // every run is the same: the first keeps the sums small and so exact
            }

            return (Sum(at + (over / 2)) - Sum(at - (over / 2))) / (float)over;
        }

        // The sum of the row from 0 to a place, runs before it included.
        private Vector4 Sum(double to)
        {
            if (!_runs)
            {
                return to <= 0 ? _first * (float)to : to >= 1 ? _sums[Steps] + (_last * (float)(to - 1)) : Within(to);
            }

            var whole = Math.Floor(to);
            return (_sums[Steps] * (float)whole) + Within(to - whole);
        }

        private Vector4 Within(double part)
        {
            var place = part * Steps;
            var step = Math.Min((int)place, Steps - 1);
            return Vector4.Lerp(_sums[step], _sums[step + 1], (float)(place - step));
        }
    }

    // The ends and what is between them, as the screen (or the proof) shows them.
    private static List<(double Place, SKColor Colour)> Row(EffectRaster r, Colour start, ValueList<PlacedColour> between, Colour end) =>
        [(0, EffectNodes.Colour(r, start, 1)), .. between.Select(c => (c.Place, EffectNodes.Colour(r, c.Colour, 1))), (1, EffectNodes.Colour(r, end, 1))];

    public static SKImage Map(EffectRaster r, GradientMapEffect m)
    {
        var grey = EffectNodes.ReadBlended(r.Image(m.Picture));
        var (width, height) = (r.Width, r.Height);
        var row = m.Between.IsEmpty ? Row(r, m.Shadows, [new PlacedColour(0.5, m.Midtones)], m.Highlights) : Row(r, m.Shadows, m.Between, m.Highlights);
        var ramp = new Ramp(row, m.Repeat, m.Shift, runs: m.Repeat != 1 || m.Shift != 0);
        var light = new float[grey.Length];
        Bands.For(width, height, (from, to) =>
        {
            for (var i = from * width; i < to * width; i++)
            {
                var p = grey[i];
                light[i] = p.W > 1e-4f ? Math.Clamp(((0.2126f * p.X) + (0.7152f * p.Y) + (0.0722f * p.Z)) / p.W, 0, 1) : -1;
            }
        });

        var result = new Vector4[grey.Length];
        Bands.For(width, height, (from, to) =>
        {
            for (var y = from; y < to; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var i = (y * width) + x;
                    var here = light[i];
                    if (here < 0)
                    {
                        continue;
                    }

                    // How much brightness one pixel spans, from the pixels around it; one with nothing in it says nothing.
                    var across = Slope(here, x > 0 ? light[i - 1] : -1, x < width - 1 ? light[i + 1] : -1);
                    var down = Slope(here, y > 0 ? light[i - width] : -1, y < height - 1 ? light[i + width] : -1);
                    var c = ramp.At(here, Math.Sqrt((across * across) + (down * down)));
                    var cover = c.W * grey[i].W;
                    result[i] = new Vector4(c.X * cover, c.Y * cover, c.Z * cover, cover);
                }
            }
        });

        return EffectNodes.WriteBlended(r, result);

        static double Slope(float here, float before, float after) =>
            before < 0 ? (after < 0 ? 0 : after - here) : after < 0 ? here - before : (after - before) / 2;
    }

    public static SKImage Draw(EffectRaster r, GradientEffect g)
    {
        var box = r.Boxes.Outline;
        var (cx, cy) = (box.Centre.X, box.Centre.Y);
        var a = g.Angle * Math.PI / 180;
        var (dx, dy) = (Math.Cos(a), -Math.Sin(a));
        var around = g.Style == LookGradient.Around;
        var ramp = new Ramp(Row(r, g.Start, g.Between, g.End), g.Repeat, g.Shift, runs: around || g.Repeat != 1 || g.Shift != 0);
        var (hw, hh) = (Math.Max(box.Width, 0.01) / 2, Math.Max(box.Height, 0.01) / 2);

        // Half a linear run's length, or how far out a radial or diamond one ends: at the box's corners.
        var reach = g.Style switch
        {
            LookGradient.Radial => Math.Sqrt((hw * hw) + (hh * hh)),
            LookGradient.Diamond => Math.Max(Math.Abs((hw * dx) + (hh * dy)) + Math.Abs((hw * dy) - (hh * dx)), Math.Abs((hw * dx) - (hh * dy)) + Math.Abs((hw * dy) + (hh * dx))),
            _ => (Math.Abs(dx) * hw) + (Math.Abs(dy) * hh),
        };
        var pixel = 1 / r.Scale;
        var result = new Vector4[r.Width * r.Height];
        Bands.For(r.Width, r.Height, (from, to) =>
        {
            for (var y = from; y < to; y++)
            {
                var py = r.Area.Y + ((y + 0.5) / r.ScaleY) - cy;
                for (var x = 0; x < r.Width; x++)
                {
                    var px = r.Area.X + ((x + 0.5) / r.ScaleX) - cx;
                    var (along, beside) = ((px * dx) + (py * dy), (px * dy) - (py * dx));
                    var (t, width) = g.Style switch
                    {
                        LookGradient.Linear => ((along / reach / 2) + 0.5, pixel / reach / 2),
                        LookGradient.Radial => (Math.Sqrt((px * px) + (py * py)) / reach, pixel / reach),
                        LookGradient.Diamond => ((Math.Abs(along) + Math.Abs(beside)) / reach, pixel * 1.2 / reach),
                        _ => (Math.Atan2(beside, along) / (2 * Math.PI), Math.Min(1, pixel / (2 * Math.PI * Math.Max(Math.Sqrt((px * px) + (py * py)), 1e-9)))),
                    };
                    var c = ramp.At(t, width);
                    result[(y * r.Width) + x] = new Vector4(c.X * c.W, c.Y * c.W, c.Z * c.W, c.W);
                }
            }
        });
        return EffectNodes.WriteBlended(r, result);
    }
}
