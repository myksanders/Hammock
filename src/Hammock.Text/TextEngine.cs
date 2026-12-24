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

    // Marks the words of an unknown {Name} through Avalonia's formatter, which keeps a run's brush when it splits it.
    private static readonly IImmutableSolidColorBrush Flagged = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Colors.OrangeRed);

    // The object replacement character: one place in the text for each symbol.
    private const string SymbolText = "\uFFFC";

    /// <summary>
    /// The colour a <c>{Name}</c> no symbol has is shown in (ADR 0030), so it is seen on the card and in print, and
    /// fixed before it goes out.
    /// </summary>
    public static Colour FlaggedColour { get; } = new RgbColour(232, 89, 12);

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
        var inks = new Dictionary<Colour, IImmutableSolidColorBrush>();
        var pieces = Pieces(paragraph.Content, style, typeface, inks, ref missing);
        var colours = new Dictionary<IBrush, Colour>(ReferenceEqualityComparer.Instance);
        foreach (var (colour, ink) in inks)
        {
            colours[ink] = colour;
        }

        return new PreparedParagraph(pieces, typeface, style, XHeight(typeface), colours, paragraph.Continues, paragraph.Bulleted);
    }

    /// <summary>The height of the face's lowercase letters, as a fraction of its size: where centred symbols sit.</summary>
    private double XHeight(Typeface typeface)
    {
        if (FontManager.Current.TryGetGlyphTypeface(typeface, out var glyphs) && Skia(glyphs) is { } skia)
        {
            using var font = new SKFont(skia, 100);
            if (font.Metrics.XHeight is var x and > 0)
            {
                return x / 100;
            }
        }

        return 0.5;
    }

    private static SetParagraphs SetAll(IReadOnlyList<PreparedParagraph> paragraphs, double scale, double width) =>
        new([.. paragraphs.Select(p => SetOne(p, scale, width))], scale);

    /// <summary>
    /// A paragraph set at a scale. A bullet's lines start in by the indent, the bullet hanging before them on the first
    /// line: the style's indent, or just past the bullet and a space (decision S, ADR 0035).
    /// </summary>
    private static SetParagraph SetOne(PreparedParagraph paragraph, double scale, double width)
    {
        var size = paragraph.Style.Size.Points * scale;
        if (!paragraph.Bulleted)
        {
            return new SetParagraph(paragraph, Set(paragraph, size, width), null, 0);
        }

        var mark = paragraph with { Pieces = [new Piece(paragraph.Style.Bullet + " ", paragraph.Typeface, Struck: false, Flagged: false, Symbol: null)] };
        var bullet = Set(mark, size, double.PositiveInfinity);
        var indent = paragraph.Style.BulletIndent is { } set ? set.Points * scale : bullet.TextLines[0].WidthIncludingTrailingWhitespace;
        return new SetParagraph(paragraph, Set(paragraph, size, Math.Max(width - indent, 1)), bullet, indent);
    }

    private static int Steps(double points) => (int)Math.Round(points / SizeStep);

    // Line ends are line ends, whichever computer typed them.
    private static string Normalise(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');

    /// <summary>
    /// A paragraph's runs as pieces to set: words in their face (a face is resolved as the paragraph's is; a family that
    /// can't be found marks the frame missing), symbols, and unknown <c>{Name}</c>s, flagged. A run's character style
    /// (a keyword's or a reminder's, ADR 0031) changes the face and colour first, and emphasis applies on top of it.
    /// Words in another colour get a brush of their own in <paramref name="inks"/>, one per colour.
    /// </summary>
    private List<Piece> Pieces(RichText content, TextStyle style, Typeface paragraphFace, Dictionary<Colour, IImmutableSolidColorBrush> inks, ref bool missing)
    {
        var pieces = new List<Piece>();
        foreach (var run in content.Runs)
        {
            var colour = run.Style?.Colour is { } own && !Equals(own, style.Colour) ? own : null;
            if (run.Symbol is { } symbol)
            {
                pieces.Add(new Piece(SymbolText, paragraphFace, Struck: false, Flagged: false, symbol, null, colour));
                continue;
            }

            var words = Normalise(run.Text);
            if (words.Length == 0)
            {
                continue;
            }

            var (family, baseWeight, baseItalic) = (run.Style?.FontFamily ?? style.FontFamily, run.Style?.Weight ?? style.Weight, run.Style?.Italic ?? style.Italic);
            var face = paragraphFace;
            var emphasised = run.Emphasis is not Emphasis.None and not Emphasis.Strikethrough;
            if (emphasised || family != style.FontFamily || baseWeight != style.Weight || baseItalic != style.Italic)
            {
                var weight = run.Emphasis.HasFlag(Emphasis.Strong) ? StrongWeight(baseWeight) : baseWeight;
                var italic = run.Emphasis.HasFlag(Emphasis.Italic) ? !baseItalic : baseItalic;
                (face, var faceMissing) = Fonts.Resolve(family, weight, italic);
                missing |= faceMissing;
            }

            IImmutableSolidColorBrush? ink = null;
            if (colour is not null && !inks.TryGetValue(colour, out ink))
            {
                // Any brush will do: Hammock only tells the colours apart by their brush, and draws them itself.
                ink = inks[colour] = new Avalonia.Media.Immutable.ImmutableSolidColorBrush(Color.FromUInt32(0xFF000000u | (uint)inks.Count));
            }

            pieces.Add(new Piece(words, face, run.Emphasis.HasFlag(Emphasis.Strikethrough), run.Unknown, Symbol: null, ink, colour));
        }

        return pieces;
    }

    /// <summary>Strong text is bold, or black when the frame is already bold, so it still stands out.</summary>
    private static int StrongWeight(int weight) => weight >= TextStyle.Bold ? 900 : TextStyle.Bold;

    private static AvaloniaLayout Set(PreparedParagraph paragraph, double size, double width)
    {
        var style = paragraph.Style;
        var plain = new GenericTextRunProperties(paragraph.Typeface, size);
        var properties = new GenericTextParagraphProperties(
            FlowDirection.LeftToRight,
            // Centred and right-aligned lines are placed by Hammock (see Outlines); justifying is Avalonia's.
            style.Alignment == TextAlignment.Justify ? AvaloniaAlignment.Justify : AvaloniaAlignment.Left,
            firstLineInParagraph: true,
            alwaysCollapsible: false,
            plain,
            TextWrapping.WrapWithOverflow, // a word too long for the line sticks out, so it counts as not fitting
            size * style.Leading,
            indent: 0,
            letterSpacing: 0);
        var source = new Source([.. paragraph.Pieces.Select(p => p.Symbol is { } symbol
            ? (Avalonia.Media.TextFormatting.TextRun)new SymbolRun(symbol, size, paragraph.XHeight, p.Colour)
            : new TextCharacters(p.Text, Properties(p, size)))]);
        return new AvaloniaLayout(source, properties, TextTrimming.None, width, double.PositiveInfinity, 0);
    }

    private static GenericTextRunProperties Properties(Piece piece, double size) =>
        new(piece.Typeface, size, piece.Struck ? TextDecorations.Strikethrough : null, piece.Flagged ? Flagged : piece.Ink);

    private LaidOutText Outlines(SetParagraphs set, TextFit fit, double scale, double width, double height, bool missing)
    {
        // Only whole lines that fit are drawn, top to bottom across the paragraphs; the rest is overset.
        var placed = new List<(PreparedParagraph Paragraph, TextLine Line, double Top, double Indent)>();
        var dividers = new List<(ParagraphDivider Divider, double Middle)>();
        var starts = new List<double>();
        var used = 0.0;
        var overset = false;
        var bullets = new List<(SetParagraph Paragraph, double Top)>();
        for (var i = 0; i < set.Layouts.Count && !overset; i++)
        {
            var current = set.Layouts[i];
            var (paragraph, layout) = (current.Paragraph, current.Layout);
            if (i > 0)
            {
                var gap = set.Gap(i);
                if (paragraph.Style.Divider is { } divider && !paragraph.Continues)
                {
                    dividers.Add((divider, used + (gap / 2)));
                }

                used += gap;
            }

            // The tops of the frame's paragraphs, not of each paragraph of a field's value: a click finds the field.
            if (!paragraph.Continues)
            {
                starts.Add(used);
            }

            var first = true;
            foreach (var line in layout.TextLines)
            {
                if (used + line.Height > height + Tolerance)
                {
                    overset = true;
                    break;
                }

                if (first && current.Bullet is not null)
                {
                    bullets.Add((current, used));
                }

                placed.Add((paragraph, line, used, current.Indent));
                used += line.Height;
                first = false;
            }
        }

        overset |= placed.Any(p => p.Line.Width > width - p.Indent + Tolerance);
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
                pieces.Add(new InkedOutline(new PathGeometry([Rectangle(left, top, right, top + divider.Thickness.Points)]), divider.Colour) { IsRule = true });
            }
        }

        var symbols = new List<PlacedSymbol>();
        var unknown = false;
        foreach (var group in placed.GroupBy(p => p.Paragraph))
        {
            var figures = new List<PathFigure>();
            var flagged = new List<PathFigure>();
            var coloured = new Dictionary<Colour, List<PathFigure>>();
            foreach (var (paragraph, line, lineTop, indent) in group)
            {
                var baseline = offset + lineTop + line.Baseline;

                // Aligned by the line's width without trailing spaces, as typesetters do: a space at the end of a
                // line doesn't push a right-aligned line in from the edge. A bullet's lines align in what the indent leaves.
                var x = indent + paragraph.Style.Alignment switch
                {
                    TextAlignment.Right => width - indent - line.Width,
                    TextAlignment.Centre => (width - indent - line.Width) / 2,
                    _ => line.Start,
                };
                foreach (var run in line.TextRuns)
                {
                    if (run is ShapedTextRun shaped)
                    {
                        var brush = shaped.Properties.ForegroundBrush;
                        var ink = ReferenceEquals(brush, Flagged) ? flagged
                            : brush is not null && paragraph.Colours.TryGetValue(brush, out var colour)
                                ? coloured.TryGetValue(colour, out var list) ? list : coloured[colour] = []
                                : figures;
                        var from = x;
                        x = Glyphs(ink, shaped.ShapedBuffer, x, baseline);
                        if (shaped.Properties.TextDecorations is { Count: > 0 } decorations
                            && decorations.Any(d => d.Location == TextDecorationLocation.Strikethrough))
                        {
                            Strike(ink, shaped.ShapedBuffer, TrailingSpaces(shaped.Text.Span), from, x, baseline);
                        }
                    }
                    else if (run is SymbolRun symbol)
                    {
                        var box = symbol.Size;
                        symbols.Add(new PlacedSymbol(symbol.Symbol, Pt(x), Pt(baseline - symbol.Baseline), Pt(box.Width), Pt(box.Height), symbol.Colour ?? paragraph.Style.Colour));
                        x += box.Width;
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

            foreach (var (colour, list) in coloured)
            {
                pieces.Add(new InkedOutline(new PathGeometry([.. list]), colour));
            }

            if (flagged.Count > 0)
            {
                unknown = true;
                pieces.Add(new InkedOutline(new PathGeometry([.. flagged]), FlaggedColour));
            }
        }

        // Each bullet on its paragraph's first line, at the frame's edge, in the paragraph's colour.
        foreach (var (bulleted, top) in bullets)
        {
            var figures = new List<PathFigure>();
            var line = bulleted.Bullet!.TextLines[0];
            var first = bulleted.Layout.TextLines[0];
            var x = 0.0;
            foreach (var run in line.TextRuns.OfType<ShapedTextRun>())
            {
                x = Glyphs(figures, run.ShapedBuffer, x, offset + top + first.Baseline);
            }

            if (figures.Count > 0)
            {
                pieces.Add(new InkedOutline(new PathGeometry([.. figures]), bulleted.Paragraph.Style.Colour));
            }
        }

        return new LaidOutText([.. pieces], scale, overset, missing)
        {
            Symbols = [.. symbols],
            HasUnknownSymbols = unknown,
            ParagraphTops = [.. starts.Select(s => Pt(offset + s))],
        };
    }

    private static Length Pt(double points) => Length.From(points, LengthUnit.Point);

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
    /// <remarks><see cref="Colours"/> tells, from a piece's brush, the colour of words not in the paragraph's colour.</remarks>
    private sealed record PreparedParagraph(
        IReadOnlyList<Piece> Pieces, Typeface Typeface, TextStyle Style, double XHeight, IReadOnlyDictionary<IBrush, Colour> Colours, bool Continues, bool Bulleted);

    /// <summary>A paragraph set at one scale: its lines, and a bullet's mark and how far its lines start in.</summary>
    private sealed record SetParagraph(PreparedParagraph Paragraph, AvaloniaLayout Layout, AvaloniaLayout? Bullet, double Indent);

    /// <summary>The paragraphs set at one scale, top to bottom.</summary>
    private sealed class SetParagraphs(IReadOnlyList<SetParagraph> layouts, double scale) : IDisposable
    {
        public IReadOnlyList<SetParagraph> Layouts => layouts;

        /// <summary>
        /// The space between paragraph <paramref name="index"/> and the one before: the style's space between paragraphs
        /// when it carries on the same field's value, otherwise the larger of its space before and their space after.
        /// </summary>
        public double Gap(int index) => layouts[index].Paragraph is { Continues: true } next
            ? next.Style.SpaceBetween.Points * scale
            : Math.Max(layouts[index - 1].Paragraph.Style.SpaceAfter.Points, layouts[index].Paragraph.Style.SpaceBefore.Points) * scale;

        public bool Fits(double width, double height)
        {
            var total = layouts.Sum(l => l.Layout.Height) + Enumerable.Range(1, Math.Max(0, layouts.Count - 1)).Sum(Gap);
            return total <= height + Tolerance && layouts.All(l => l.Layout.TextLines.All(line => line.Width <= width - l.Indent + Tolerance));
        }

        public void Dispose()
        {
            foreach (var layout in layouts)
            {
                layout.Layout.Dispose();
                layout.Bullet?.Dispose();
            }
        }
    }

    /// <summary>
    /// A piece of a paragraph: words in a face, struck through or flagged (an unknown <c>{Name}</c>), or a symbol (whose
    /// text is one object character, as the formatter counts it).
    /// </summary>
    /// <remarks>Words in another colour than the paragraph's (a keyword's, say) have it in <see cref="Colour"/>, marked by <see cref="Ink"/>.</remarks>
    private sealed record Piece(string Text, Typeface Typeface, bool Struck, bool Flagged, InlineSymbol? Symbol, IImmutableSolidColorBrush? Ink = null, Colour? Colour = null);

    /// <summary>A paragraph's pieces for Avalonia's formatter, which asks for the run at each place in turn.</summary>
    private sealed class Source(IReadOnlyList<Avalonia.Media.TextFormatting.TextRun> runs) : ITextSource
    {
        private readonly int[] _starts = Starts(runs);

        public Avalonia.Media.TextFormatting.TextRun? GetTextRun(int textSourceIndex)
        {
            for (var i = 0; i < runs.Count; i++)
            {
                var (start, run) = (_starts[i], runs[i]);
                if (textSourceIndex < start || textSourceIndex >= start + run.Length)
                {
                    continue;
                }

                // The formatter may ask from the middle of words it split between lines.
                return textSourceIndex == start || run is not TextCharacters words
                    ? run
                    : new TextCharacters(words.Text[(textSourceIndex - start)..], words.Properties!);
            }

            return new TextEndOfParagraph();
        }

        private static int[] Starts(IReadOnlyList<Avalonia.Media.TextFormatting.TextRun> runs)
        {
            var starts = new int[runs.Count];
            for (int i = 0, at = 0; i < runs.Count; at += runs[i].Length, i++)
            {
                starts[i] = at;
            }

            return starts;
        }
    }

    /// <summary>
    /// A symbol in a line: as wide as its proportions make it at its height in this text, standing on the baseline or
    /// centred on the lowercase letters' middle. Hammock draws it (see <see cref="Outlines"/>), not Avalonia.
    /// </summary>
    private sealed class SymbolRun(InlineSymbol symbol, double size, double xHeight, Colour? colour) : DrawableTextRun
    {
        public InlineSymbol Symbol => symbol;

        /// <summary>The colour of the words it is among, when not the paragraph's: what a tinted symbol takes.</summary>
        public Colour? Colour => colour;

        public override Avalonia.Size Size => new(Height * symbol.Aspect, Height);

        public override double Baseline => symbol.Placement == SymbolPlacement.Centred ? (Height / 2) + (xHeight * size / 2) : Height;

        private double Height => size * symbol.Scale;

        public override void Draw(DrawingContext drawingContext, Avalonia.Point origin)
        {
        }
    }
}
