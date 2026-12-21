using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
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
using LineSegment = Hammock.Model.Templates.LineSegment;

namespace Hammock.Text;

/// <summary>
/// Lays text frames out: wraps the words to the frame's width, shrinks them to fit when the style allows (never
/// below its smallest size), flags overset text, and returns the glyphs as outlines. Avalonia's formatter does
/// the shaping, line breaking and bidirectional text; Hammock chooses sizes and places the lines. Runs of
/// emphasis (ADR 0028) are set in their own faces within the frame's lines, and shrink with it.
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
        var key = new Key(text.Content, text.Style, text.Width, text.Height);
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
        var (text, runs) = Runs(key.Content, style, ref missing);
        var size = style.Size.Points;
        using var layout = Set(text, typeface, size, style, width, runs);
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
            using var trial = Set(text, typeface, mid * SizeStep, style, width, runs);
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
        using var final = Set(text, typeface, fitted, style, width, runs);
        return Outlines(final, style, fitted, width, height, missing);
    }

    private static int Steps(double points) => (int)Math.Round(points / SizeStep);

    // Line ends are line ends, whichever computer typed them.
    private static string Normalise(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>
    /// The frame's words in one string, and where each emphasised run lies in it with its face. A face is resolved
    /// as the frame's is; a family that can't be found marks the frame missing.
    /// </summary>
    private (string Text, IReadOnlyList<FacedRun> Runs) Runs(RichText content, TextStyle style, ref bool missing)
    {
        var text = new System.Text.StringBuilder();
        var runs = new List<FacedRun>();
        foreach (var run in content.Runs)
        {
            var words = Normalise(run.Text);
            if (run.Emphasis != Emphasis.None && words.Length > 0)
            {
                var weight = run.Emphasis.HasFlag(Emphasis.Strong) ? StrongWeight(style.Weight) : style.Weight;
                var italic = run.Emphasis.HasFlag(Emphasis.Italic) ? !style.Italic : style.Italic;
                var (face, faceMissing) = Fonts.Resolve(style.FontFamily, weight, italic);
                missing |= faceMissing;
                runs.Add(new FacedRun(text.Length, words.Length, face, run.Emphasis.HasFlag(Emphasis.Strikethrough)));
            }

            text.Append(words);
        }

        return (text.ToString(), runs);
    }

    /// <summary>Strong text is bold, or black when the frame is already bold, so it still stands out.</summary>
    private static int StrongWeight(int weight) => weight >= TextStyle.Bold ? 900 : TextStyle.Bold;

    private static AvaloniaLayout Set(string text, Typeface typeface, double size, TextStyle style, double width, IReadOnlyList<FacedRun> runs) =>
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
            runs.Count == 0 ? null : [.. runs.Select(r => new ValueSpan<TextRunProperties>(r.Start, r.Length, Properties(r, size)))]);

    private static GenericTextRunProperties Properties(FacedRun run, double size) =>
        new(run.Typeface, size, run.Struck ? TextDecorations.Strikethrough : null);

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
                    var from = x;
                    x = Glyphs(figures, shaped.ShapedBuffer, x, baseline);
                    if (shaped.Properties.TextDecorations is { Count: > 0 } decorations
                        && decorations.Any(d => d.Location == TextDecorationLocation.Strikethrough))
                    {
                        Strike(figures, shaped.ShapedBuffer, TrailingSpaces(shaped.Text.Span), from, x, baseline);
                    }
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

    /// <summary>
    /// A line through a run, where its font says strikethrough goes and as thick as it says (a third of the way up
    /// and a twentieth of the size when the font doesn't say). Trailing spaces aren't struck.
    /// </summary>
    private void Strike(List<PathFigure> figures, ShapedBuffer buffer, int trailingSpaces, double from, double to, double baseline)
    {
        var size = buffer.FontRenderingEmSize;
        for (var i = buffer.Length - 1; i >= 0 && i >= buffer.Length - trailingSpaces; i--)
        {
            to -= buffer[i].GlyphAdvance;
        }

        if (to <= from)
        {
            return;
        }

        var (position, thickness) = (-size / 3, size / 20);
        if (Skia(buffer.GlyphTypeface) is { } typeface)
        {
            using var font = new SKFont(typeface, (float)size);
            var metrics = font.Metrics;
            position = metrics.StrikeoutPosition is { } p and not 0 ? p : position;
            thickness = metrics.StrikeoutThickness is { } t and > 0 ? t : thickness;
        }

        LengthPoint At(double px, double py) => new(Length.From(px, LengthUnit.Point), Length.From(py, LengthUnit.Point));
        var top = baseline + position - (thickness / 2);
        figures.Add(new PathFigure(
            At(from, top),
            [new LineSegment(At(to, top)), new LineSegment(At(to, top + thickness)), new LineSegment(At(from, top + thickness))],
            Closed: true));
    }

    // Each space is one glyph, so the run's trailing spaces are its last glyphs.
    private static int TrailingSpaces(ReadOnlySpan<char> text)
    {
        var count = 0;
        for (var i = text.Length - 1; i >= 0 && char.IsWhiteSpace(text[i]); i--)
        {
            count++;
        }

        return count;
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

    private sealed record Key(RichText Content, TextStyle Style, Length Width, Length Height);

    /// <summary>An emphasised run's place in the frame's words, its face, and whether it is struck through.</summary>
    private sealed record FacedRun(int Start, int Length, Typeface Typeface, bool Struck);
}
