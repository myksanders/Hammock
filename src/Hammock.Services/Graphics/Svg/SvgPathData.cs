using Hammock.Evaluation;

namespace Hammock.Services.Graphics.Svg;

/// <summary>One step of an outline while it is still in SVG user units: a line (no controls) or a cubic curve.</summary>
internal readonly record struct RawSegment(PointD? Control1, PointD? Control2, PointD To)
{
    public static RawSegment Line(PointD to) => new(null, null, to);

    public static RawSegment Cubic(PointD c1, PointD c2, PointD to) => new(c1, c2, to);

    public RawSegment Map(Affine m) =>
        new(Control1 is { } c1 ? m.Apply(c1) : null, Control2 is { } c2 ? m.Apply(c2) : null, m.Apply(To));
}

/// <summary>One continuous outline in SVG user units.</summary>
internal sealed record RawFigure(PointD Start, IReadOnlyList<RawSegment> Segments, bool Closed)
{
    public RawFigure Map(Affine m) => new(m.Apply(Start), [.. Segments.Select(s => s.Map(m))], Closed);

    public IEnumerable<PointD> Points()
    {
        yield return Start;
        foreach (var s in Segments)
        {
            if (s.Control1 is { } c1)
            {
                yield return c1;
            }

            if (s.Control2 is { } c2)
            {
                yield return c2;
            }

            yield return s.To;
        }
    }
}

/// <summary>
/// Reads the <c>d</c> attribute of an SVG path: every command of SVG 1.1, absolute and relative, with repeated
/// arguments and the compact number forms editors write ("1.5.5", "-.5e2", arc flags run together). Quadratic
/// curves and arcs become cubic curves, which is all a Hammock path holds.
/// </summary>
internal static class SvgPathData
{
    /// <summary>
    /// The figures <paramref name="data"/> describes. Like a browser, a mistake ends the path where it happens and
    /// keeps what came before it.
    /// </summary>
    public static List<RawFigure> Parse(string? data)
    {
        var figures = new List<RawFigure>();
        if (string.IsNullOrWhiteSpace(data))
        {
            return figures;
        }

        var scanner = new NumberScanner(data);
        var current = new PointD(0, 0);
        var start = current;
        List<RawSegment>? segments = null;
        PointD? lastCubicControl = null, lastQuadControl = null;
        var command = '\0';

        void Finish(bool closed)
        {
            if (segments is { Count: > 0 })
            {
                figures.Add(new RawFigure(start, segments, closed));
            }

            segments = null;
        }

        void BeginFigure()
        {
            if (segments is null)
            {
                // Drawing after a close (or without a move) starts a new figure where the last one began.
                start = current;
                segments = [];
            }
        }

        while (true)
        {
            scanner.SkipSeparators();
            if (scanner.AtEnd)
            {
                break;
            }

            if (scanner.PeekCommand() is { } next)
            {
                command = next;
                scanner.Advance();
            }
            else if (command is '\0' or 'Z' or 'z')
            {
                break; // numbers with no command to repeat
            }

            var relative = char.IsLower(command);
            var origin = relative ? current : new PointD(0, 0);
            if (char.ToUpperInvariant(command) is not ('M' or 'Z'))
            {
                BeginFigure();
            }

            PointD? cubicControl = null, quadControl = null;
            try
            {
                switch (char.ToUpperInvariant(command))
                {
                    case 'M':
                        Finish(closed: false);
                        current = origin + scanner.Point();
                        start = current;
                        segments = [];
                        // Further pairs after a move are lines.
                        command = relative ? 'l' : 'L';
                        break;
                    case 'L':
                        current = origin + scanner.Point();
                        segments!.Add(RawSegment.Line(current));
                        break;
                    case 'H':
                        current = new PointD((relative ? current.X : 0) + scanner.Number(), current.Y);
                        segments!.Add(RawSegment.Line(current));
                        break;
                    case 'V':
                        current = new PointD(current.X, (relative ? current.Y : 0) + scanner.Number());
                        segments!.Add(RawSegment.Line(current));
                        break;
                    case 'C':
                    {
                        var c1 = origin + scanner.Point();
                        var c2 = origin + scanner.Point();
                        var to = origin + scanner.Point();
                        segments!.Add(RawSegment.Cubic(c1, c2, to));
                        (current, cubicControl) = (to, c2);
                        break;
                    }

                    case 'S':
                    {
                        var c1 = Reflect(lastCubicControl, current);
                        var c2 = origin + scanner.Point();
                        var to = origin + scanner.Point();
                        segments!.Add(RawSegment.Cubic(c1, c2, to));
                        (current, cubicControl) = (to, c2);
                        break;
                    }

                    case 'Q':
                    {
                        var q = origin + scanner.Point();
                        var to = origin + scanner.Point();
                        segments!.Add(Quadratic(current, q, to));
                        (current, quadControl) = (to, q);
                        break;
                    }

                    case 'T':
                    {
                        var q = Reflect(lastQuadControl, current);
                        var to = origin + scanner.Point();
                        segments!.Add(Quadratic(current, q, to));
                        (current, quadControl) = (to, q);
                        break;
                    }

                    case 'A':
                    {
                        var rx = scanner.Number();
                        var ry = scanner.Number();
                        var turn = scanner.Number();
                        var large = scanner.Flag();
                        var sweep = scanner.Flag();
                        var to = origin + scanner.Point();
                        segments!.AddRange(Arc(current, rx, ry, turn, large, sweep, to));
                        current = to;
                        break;
                    }

                    case 'Z':
                        if (segments is not null)
                        {
                            Finish(closed: true);
                        }

                        current = start;
                        break;
                    default:
                        scanner.End();
                        break;
                }
            }
            catch (FormatException)
            {
                break;
            }

            (lastCubicControl, lastQuadControl) = (cubicControl, quadControl);
        }

        Finish(closed: false);
        return figures;
    }

    private static PointD Reflect(PointD? control, PointD about) =>
        control is { } c ? new PointD((2 * about.X) - c.X, (2 * about.Y) - c.Y) : about;

    private static RawSegment Quadratic(PointD from, PointD q, PointD to) => RawSegment.Cubic(
        new PointD(from.X + (2.0 / 3 * (q.X - from.X)), from.Y + (2.0 / 3 * (q.Y - from.Y))),
        new PointD(to.X + (2.0 / 3 * (q.X - to.X)), to.Y + (2.0 / 3 * (q.Y - to.Y))),
        to);

    /// <summary>An elliptical arc as cubic curves of at most a quarter turn each (SVG 1.1, appendix F.6).</summary>
    internal static IEnumerable<RawSegment> Arc(PointD from, double rx, double ry, double turnDegrees, bool large, bool sweep, PointD to)
    {
        if (from == to)
        {
            yield break;
        }

        (rx, ry) = (Math.Abs(rx), Math.Abs(ry));
        if (rx == 0 || ry == 0)
        {
            yield return RawSegment.Line(to);
            yield break;
        }

        var phi = turnDegrees * Math.PI / 180;
        var (cos, sin) = (Math.Cos(phi), Math.Sin(phi));
        var dx = (from.X - to.X) / 2;
        var dy = (from.Y - to.Y) / 2;
        var x1 = (cos * dx) + (sin * dy);
        var y1 = (-sin * dx) + (cos * dy);

        // Radii too small to reach are scaled up until they just do.
        var lambda = (x1 * x1 / (rx * rx)) + (y1 * y1 / (ry * ry));
        if (lambda > 1)
        {
            var root = Math.Sqrt(lambda);
            (rx, ry) = (rx * root, ry * root);
        }

        var numerator = (rx * rx * ry * ry) - (rx * rx * y1 * y1) - (ry * ry * x1 * x1);
        var denominator = (rx * rx * y1 * y1) + (ry * ry * x1 * x1);
        var factor = Math.Sqrt(Math.Max(0, numerator / denominator)) * (large == sweep ? -1 : 1);
        var cx1 = factor * rx * y1 / ry;
        var cy1 = factor * -ry * x1 / rx;
        var cx = (cos * cx1) - (sin * cy1) + ((from.X + to.X) / 2);
        var cy = (sin * cx1) + (cos * cy1) + ((from.Y + to.Y) / 2);

        var theta1 = Angle(1, 0, (x1 - cx1) / rx, (y1 - cy1) / ry);
        var delta = Angle((x1 - cx1) / rx, (y1 - cy1) / ry, (-x1 - cx1) / rx, (-y1 - cy1) / ry);
        if (!sweep && delta > 0)
        {
            delta -= 2 * Math.PI;
        }
        else if (sweep && delta < 0)
        {
            delta += 2 * Math.PI;
        }

        var pieces = Math.Max(1, (int)Math.Ceiling(Math.Abs(delta) / (Math.PI / 2) - 1e-9));
        var step = delta / pieces;
        var k = 4.0 / 3 * Math.Tan(step / 4);
        PointD On(double t) => new(cx + (rx * Math.Cos(t) * cos) - (ry * Math.Sin(t) * sin), cy + (rx * Math.Cos(t) * sin) + (ry * Math.Sin(t) * cos));
        PointD Tangent(double t) => new((-rx * Math.Sin(t) * cos) - (ry * Math.Cos(t) * sin), (-rx * Math.Sin(t) * sin) + (ry * Math.Cos(t) * cos));

        var a = theta1;
        var p0 = from;
        for (var i = 0; i < pieces; i++)
        {
            var b = a + step;
            var p3 = i == pieces - 1 ? to : On(b);
            var (t0, t1) = (Tangent(a), Tangent(b));
            yield return RawSegment.Cubic(
                new PointD(p0.X + (k * t0.X), p0.Y + (k * t0.Y)),
                new PointD(p3.X - (k * t1.X), p3.Y - (k * t1.Y)),
                p3);
            (a, p0) = (b, p3);
        }
    }

    private static double Angle(double ux, double uy, double vx, double vy)
    {
        var angle = Math.Atan2((ux * vy) - (uy * vx), (ux * vx) + (uy * vy));
        return angle;
    }

    /// <summary>Walks path data and point lists, reading numbers in every form SVG allows.</summary>
    internal sealed class NumberScanner(string text)
    {
        private int _at;

        public bool AtEnd => _at >= text.Length;

        public void Advance() => _at++;

        public void End() => _at = text.Length;

        public void SkipSeparators()
        {
            while (_at < text.Length && (char.IsWhiteSpace(text[_at]) || text[_at] == ','))
            {
                _at++;
            }
        }

        public char? PeekCommand()
        {
            if (AtEnd)
            {
                return null;
            }

            var c = text[_at];
            return "MmLlHhVvCcSsQqTtAaZz".Contains(c, StringComparison.Ordinal) ? c : null;
        }

        public PointD Point()
        {
            var x = Number();
            return new PointD(x, Number());
        }

        /// <summary>An arc flag: a lone 0 or 1, which may run straight into the next number.</summary>
        public bool Flag()
        {
            SkipSeparators();
            if (AtEnd || text[_at] is not ('0' or '1'))
            {
                throw new FormatException("Expected an arc flag.");
            }

            return text[_at++] == '1';
        }

        public double Number()
        {
            SkipSeparators();
            var begin = _at;
            if (_at < text.Length && text[_at] is '+' or '-')
            {
                _at++;
            }

            var digits = Digits();
            if (_at < text.Length && text[_at] == '.')
            {
                _at++;
                digits += Digits();
            }

            if (digits == 0)
            {
                _at = begin;
                throw new FormatException("Expected a number.");
            }

            if (_at < text.Length && text[_at] is 'e' or 'E')
            {
                var mark = _at++;
                if (_at < text.Length && text[_at] is '+' or '-')
                {
                    _at++;
                }

                if (Digits() == 0)
                {
                    _at = mark; // an "e" that starts no exponent
                }
            }

            return double.Parse(text.AsSpan(begin, _at - begin), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture);
        }

        public bool TryNumber(out double value)
        {
            try
            {
                value = Number();
                return true;
            }
            catch (FormatException)
            {
                value = 0;
                return false;
            }
        }

        private int Digits()
        {
            var begin = _at;
            while (_at < text.Length && char.IsAsciiDigit(text[_at]))
            {
                _at++;
            }

            return _at - begin;
        }
    }
}
