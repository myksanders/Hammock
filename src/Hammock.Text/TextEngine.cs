using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;
using AvaloniaAlignment = Avalonia.Media.TextAlignment;
using AvaloniaLayout = Avalonia.Media.TextFormatting.TextLayout;
using TextAlignment = Hammock.Model.Templates.TextAlignment;
using VerticalAlignment = Hammock.Model.Templates.VerticalAlignment;
using PathFigure = Hammock.Model.Templates.PathFigure;
using PathGeometry = Hammock.Model.Templates.PathGeometry;

namespace Hammock.Text;

/// <summary>
/// Lays text frames out: wraps the words to the frame's width, shrinks them to fit when the style allows (never
/// below its smallest size), flags overset text, and returns the glyphs as outlines. Avalonia's formatter does
/// the shaping, line breaking and bidirectional text; Hammock chooses sizes and places the lines.
/// </summary>
/// <remarks>
/// Needs Avalonia's font manager, which the app (or a test's headless platform) sets up. Results are remembered
/// per text and style, so redrawing a card costs nothing. One frame is laid out at a time: the formatter's
/// caches aren't made to be shared between threads.
/// </remarks>
public sealed class TextEngine
{
    // A size is found to a twentieth of a point: finer than anyone can see in print.
    private const double SizeStep = 0.05;
    private const double Tolerance = 0.01;
    private const int MaxRemembered = 4096;

    private readonly Lock _gate = new();
    private readonly Dictionary<Key, LaidOutText> _laidOut = [];
    private readonly Dictionary<GlyphTypeface, SKTypeface> _skia = new(ReferenceEqualityComparer.Instance);

    public TextEngine(FontLibrary fonts)
    {
        ArgumentNullException.ThrowIfNull(fonts);
        Fonts = fonts;
    }

    public FontLibrary Fonts { get; }

    public LaidOutText Layout(TextOp text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var key = new Key(text.Text, text.Style, text.Width, text.Height);
        lock (_gate)
        {
            if (_laidOut.TryGetValue(key, out var known))
            {
                return known;
            }

            if (_laidOut.Count >= MaxRemembered)
            {
                _laidOut.Clear();
            }

            return _laidOut[key] = LayoutNow(key);
        }
    }

    private LaidOutText LayoutNow(Key key)
    {
        var style = key.Style;
        var (typeface, missing) = Fonts.Resolve(style.FontFamily, style.Weight, style.Italic);
        var (width, height) = (key.Width.Points, key.Height.Points);
        var text = Normalise(key.Text);
        var size = style.Size.Points;
        using var layout = Set(text, typeface, size, style, width);
        if (Fits(layout, width, height) || style.MinimumSize is not { } minimum || minimum >= style.Size)
        {
            return Outlines(layout, style, size, width, height, missing);
        }

        // Shrink: the largest size, in steps, at which the text fits; the smallest allowed when none does.
        var (low, high) = (Steps(minimum.Points), Steps(size) - 1);
        var best = (int?)null;
        while (low <= high)
        {
            var mid = (low + high) / 2;
            using var trial = Set(text, typeface, mid * SizeStep, style, width);
            if (Fits(trial, width, height))
            {
                best = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        var fitted = best is { } b ? b * SizeStep : minimum.Points;
        using var final = Set(text, typeface, fitted, style, width);
        return Outlines(final, style, fitted, width, height, missing);
    }

    private static int Steps(double points) => (int)Math.Round(points / SizeStep);

    // Line ends are line ends, whichever computer typed them.
    private static string Normalise(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    private static AvaloniaLayout Set(string text, Typeface typeface, double size, TextStyle style, double width) =>
        new(
            text,
            typeface,
            size,
            null,
            // Centred and right-aligned lines are placed by Hammock (see Outlines); justifying is Avalonia's.
            style.Alignment == TextAlignment.Justify ? AvaloniaAlignment.Justify : AvaloniaAlignment.Left,
            TextWrapping.WrapWithOverflow, // a word too long for the line sticks out, so it counts as not fitting
            TextTrimming.None,
            null,
            FlowDirection.LeftToRight,
            width,
            double.PositiveInfinity,
            size * style.Leading,
            0,
            0,
            null,
            null);

    private static bool Fits(AvaloniaLayout layout, double width, double height) =>
        layout.Height <= height + Tolerance && layout.TextLines.All(l => l.Width <= width + Tolerance);

    private LaidOutText Outlines(AvaloniaLayout layout, TextStyle style, double size, double width, double height, bool missing)
    {
        // Only whole lines that fit are drawn; the rest is overset.
        var lines = new List<TextLine>();
        var used = 0.0;
        foreach (var line in layout.TextLines)
        {
            if (used + line.Height > height + Tolerance)
            {
                break;
            }

            lines.Add(line);
            used += line.Height;
        }

        var overset = lines.Count < layout.TextLines.Count || lines.Any(l => l.Width > width + Tolerance);
        var top = style.VerticalAlignment switch
        {
            VerticalAlignment.Middle => Math.Max(0, (height - used) / 2),
            VerticalAlignment.Bottom => Math.Max(0, height - used),
            _ => 0,
        };

        var figures = new List<PathFigure>();
        foreach (var line in lines)
        {
            var baseline = top + line.Baseline;

            // Aligned by the line's width without trailing spaces, as typesetters do: a space at the end of a
            // line doesn't push a right-aligned line in from the edge.
            var x = style.Alignment switch
            {
                TextAlignment.Right => width - line.Width,
                TextAlignment.Centre => (width - line.Width) / 2,
                _ => line.Start,
            };
            foreach (var run in line.TextRuns)
            {
                if (run is ShapedTextRun shaped)
                {
                    x = Glyphs(figures, shaped.ShapedBuffer, x, baseline);
                }
                else if (run is DrawableTextRun drawable)
                {
                    x += drawable.Size.Width;
                }
            }

            top += line.Height;
        }

        return new LaidOutText(new PathGeometry([.. figures]), Length.From(size, LengthUnit.Point), overset, missing);
    }

    private double Glyphs(List<PathFigure> figures, ShapedBuffer buffer, double x, double baseline)
    {
        var typeface = Skia(buffer.GlyphTypeface);
        if (typeface is null)
        {
            // No font file behind this typeface (a test's stand-in fonts): advance without drawing.
            for (var i = 0; i < buffer.Length; i++)
            {
                x += buffer[i].GlyphAdvance;
            }

            return x;
        }

        var simulated = buffer.GlyphTypeface.FontSimulations;
        using var font = new SKFont(typeface, (float)buffer.FontRenderingEmSize)
        {
            Embolden = simulated.HasFlag(FontSimulations.Bold),
            SkewX = simulated.HasFlag(FontSimulations.Oblique) ? -0.2f : 0,
        };
        for (var i = 0; i < buffer.Length; i++)
        {
            var glyph = buffer[i];
            using var path = font.GetGlyphPath(glyph.GlyphIndex);
            if (path is not null && !path.IsEmpty)
            {
                GlyphOutline.Append(figures, path, x + glyph.GlyphOffset.X, baseline + glyph.GlyphOffset.Y);
            }

            x += glyph.GlyphAdvance;
        }

        return x;
    }

    /// <summary>The Skia font for one of Avalonia's, from the same font data, so the outlines are the shaped glyphs.</summary>
    private SKTypeface? Skia(GlyphTypeface typeface)
    {
        if (_skia.TryGetValue(typeface, out var known))
        {
            return known;
        }

        SKTypeface? found = null;
        if (typeface.PlatformTypeface.TryGetStream(out var stream))
        {
            using (stream)
            {
                found = SKTypeface.FromStream(stream);
            }
        }

        if (found is not null)
        {
            _skia[typeface] = found;
        }

        return found;
    }

    private sealed record Key(string Text, TextStyle Style, Length Width, Length Height);
}
