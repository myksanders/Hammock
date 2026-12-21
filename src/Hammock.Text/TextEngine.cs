using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Utilities;
using Hammock.Evaluation;
using Hammock.Model;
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
        var key = new Key(text.Paragraphs, text.Fit, text.Width, text.Height);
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
        var (width, height) = (key.Width.Points, key.Height.Points);
        var missing = false;
        var paragraphs = key.Paragraphs.Select(p => Prepare(p, ref missing)).ToList();
        if (paragraphs.Count == 0)
        {
            return new LaidOutText([], 1, Overset: false, missing);
        }

        using var full = SetAll(paragraphs, 1, width);
        if (full.Fits(width, height) || key.Fit.ShrinkTo is not { } shrinkTo)
        {
            return Outlines(full, key.Fit, 1, width, height, missing);
        }

        // Shrink: the largest scale at which the text fits, in steps of a twentieth of a point on the first paragraph's
        // size, every paragraph in proportion; the smallest allowed when none fits.
        var first = paragraphs[0].Style.Size.Points;
        var (low, high) = (Steps(first * shrinkTo), Steps(first) - 1);
        var best = (int?)null;
        while (low <= high)
        {
            var mid = (low + high) / 2;
            using var trial = SetAll(paragraphs, mid * SizeStep / first, width);
            if (trial.Fits(width, height))
            {
                best = mid;
                low = mid + 1;
            }
            else
            {
                high = mid - 1;
            }
        }

        var scale = best is { } b ? b * SizeStep / first : shrinkTo;
        using var final = SetAll(paragraphs, scale, width);
        return Outlines(final, key.Fit, scale, width, height, missing);
    }

    /// <summary>A paragraph's words and faces, found once however often it is set while shrinking.</summary>
    private PreparedParagraph Prepare(ParagraphOp paragraph, ref bool missing)
    {
        var style = paragraph.Style;
        var (typeface, faceMissing) = Fonts.Resolve(style.FontFamily, style.Weight, style.Italic);
        missing |= faceMissing;
        var (text, runs) = Runs(paragraph.Content, style, ref missing);
        return new PreparedParagraph(text, runs, typeface, style);
    }

    private static SetParagraphs SetAll(IReadOnlyList<PreparedParagraph> paragraphs, double scale, double width) =>
        new([.. paragraphs.Select(p => (p, Set(p.Text, p.Typeface, p.Style.Size.Points * scale, p.Style, width, p.Runs)))], scale);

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

    private LaidOutText Outlines(SetParagraphs set, TextFit fit, double scale, double width, double height, bool missing)
    {
        // Only whole lines that fit are drawn, top to bottom across the paragraphs; the rest is overset.
        var placed = new List<(PreparedParagraph Paragraph, TextLine Line, double Top)>();
        var dividers = new List<(ParagraphDivider Divider, double Middle)>();
        var used = 0.0;
        var overset = false;
        for (var i = 0; i < set.Layouts.Count && !overset; i++)
        {
            var (paragraph, layout) = set.Layouts[i];
            if (i > 0)
            {
                var gap = set.Gap(i);
                if (paragraph.Style.Divider is { } divider)
                {
                    dividers.Add((divider, used + (gap / 2)));
                }

                used += gap;
            }

            foreach (var line in layout.TextLines)
            {
                if (used + line.Height > height + Tolerance)
                {
                    overset = true;
                    break;
                }

                placed.Add((paragraph, line, used));
                used += line.Height;
            }
        }

        overset |= placed.Any(p => p.Line.Width > width + Tolerance);
        var offset = fit.VerticalAlignment switch
        {
            VerticalAlignment.Middle => Math.Max(0, (height - used) / 2),
            VerticalAlignment.Bottom => Math.Max(0, height - used),
            _ => 0,
        };

        var pieces = new List<InkedOutline>();
        foreach (var (divider, middle) in dividers)
        {
            var top = offset + middle - (divider.Thickness.Points / 2);
            var (left, right) = (divider.Inset.Points, width - divider.Inset.Points);
            if (right > left)
            {
                pieces.Add(new InkedOutline(new PathGeometry([Rectangle(left, top, right, top + divider.Thickness.Points)]), divider.Colour));
            }
        }

        foreach (var group in placed.GroupBy(p => p.Paragraph))
        {
            var figures = new List<PathFigure>();
            foreach (var (paragraph, line, lineTop) in group)
            {
                var baseline = offset + lineTop + line.Baseline;

                // Aligned by the line's width without trailing spaces, as typesetters do: a space at the end of a
                // line doesn't push a right-aligned line in from the edge.
                var x = paragraph.Style.Alignment switch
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
            }

            if (figures.Count > 0)
            {
                pieces.Add(new InkedOutline(new PathGeometry([.. figures]), group.Key.Style.Colour));
            }
        }

        return new LaidOutText([.. pieces], scale, overset, missing);
    }

    private static PathFigure Rectangle(double left, double top, double right, double bottom)
    {
        static LengthPoint At(double x, double y) => new(Length.From(x, LengthUnit.Point), Length.From(y, LengthUnit.Point));
        return new PathFigure(At(left, top), [new LineSegment(At(right, top)), new LineSegment(At(right, bottom)), new LineSegment(At(left, bottom))], Closed: true);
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

    private sealed record Key(ValueList<ParagraphOp> Paragraphs, TextFit Fit, Length Width, Length Height);

    /// <summary>A paragraph ready to set: its words in one string, its emphasised runs and its face.</summary>
    private sealed record PreparedParagraph(string Text, IReadOnlyList<FacedRun> Runs, Typeface Typeface, TextStyle Style);

    /// <summary>The paragraphs set at one scale, top to bottom.</summary>
    private sealed class SetParagraphs(IReadOnlyList<(PreparedParagraph Paragraph, AvaloniaLayout Layout)> layouts, double scale) : IDisposable
    {
        public IReadOnlyList<(PreparedParagraph Paragraph, AvaloniaLayout Layout)> Layouts => layouts;

        /// <summary>The space between paragraph <paramref name="index"/> and the one before: the larger of its space before and their space after.</summary>
        public double Gap(int index) =>
            Math.Max(layouts[index - 1].Paragraph.Style.SpaceAfter.Points, layouts[index].Paragraph.Style.SpaceBefore.Points) * scale;

        public bool Fits(double width, double height)
        {
            var total = layouts.Sum(l => l.Layout.Height) + Enumerable.Range(1, Math.Max(0, layouts.Count - 1)).Sum(Gap);
            return total <= height + Tolerance && layouts.All(l => l.Layout.TextLines.All(line => line.Width <= width + Tolerance));
        }

        public void Dispose()
        {
            foreach (var (_, layout) in layouts)
            {
                layout.Dispose();
            }
        }
    }

    /// <summary>An emphasised run's place in the frame's words, its face, and whether it is struck through.</summary>
    private sealed record FacedRun(int Start, int Length, Typeface Typeface, bool Struck);
}
