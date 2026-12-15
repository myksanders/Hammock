using Avalonia;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Media.Fonts;
using Avalonia.Media.TextFormatting;
using AvTextLayout = Avalonia.Media.TextFormatting.TextLayout;
using Hammock.Spikes.TextLayout.Render;
using SkiaSharp;

namespace Hammock.Spikes.TextLayout.Text;

/// <summary>
/// Route A: Avalonia's own text formatter (WPF-style) does itemizing, bidi, shaping, line breaking and
/// font fallback. Hammock supplies the runs (including symbols as custom drawable runs) and converts the
/// resulting lines into its display list, so the PDF path stays identical to Route B.
/// </summary>
public sealed class RouteA : ITextLayoutRoute
{
    private const string CollectionKey = "fonts:hammock";
    private static readonly Lock InitLock = new();
    private static bool _initialized;

    private readonly FontLibrary _fonts;
    private readonly Dictionary<(string Family, int Weight, bool Italic), FontFile> _byFace;
    private readonly Dictionary<TextRunProperties, CharStyle> _styleOf = new(ReferenceEqualityComparer.Instance);
    private readonly string _primaryFamily;

    public RouteA(FontLibrary fonts)
    {
        _fonts = fonts;
        _primaryFamily = fonts.Primary(Face.Regular).Typeface.FamilyName;
        _byFace = fonts.AllFiles.ToDictionary(f => (f.Typeface.FamilyName, f.Typeface.FontStyle.Weight, f.Typeface.FontStyle.Slant != SKFontStyleSlant.Upright));
        EnsureAvalonia(fonts);
    }

    public string Name => "A — Avalonia TextFormatter";

    public TextFrameResult Layout(IReadOnlyList<RichParagraph> paragraphs, TextFrameSpec spec) =>
        FitLoop.Fit(spec, size => LayoutAt(paragraphs, spec, size));

    private (TextFrameResult, bool) LayoutAt(IReadOnlyList<RichParagraph> paragraphs, TextFrameSpec spec, float size)
    {
        var lineHeight = size * spec.Leading;
        var paragraphGap = size * 0.45f;
        var laidOut = new List<(RichParagraph Para, AvTextLayout Layout, float Top)>();
        var y = 0f;
        var lineCount = 0;
        var tooWide = false;
        for (var p = 0; p < paragraphs.Count; p++)
        {
            var layout = BuildLayout(paragraphs[p], spec.Bounds.Width, size, lineHeight);
            if (p > 0)
            {
                y += paragraphGap * (paragraphs[p].RuleAbove ? 2 : 1);
            }

            laidOut.Add((paragraphs[p], layout, y));
            y += (float)layout.Height;
            lineCount += layout.TextLines.Count;
            tooWide |= layout.TextLines.Any(l => l.Width > spec.Bounds.Width + 0.01);
        }

        var contentHeight = y;
        var fits = !tooWide && contentHeight <= spec.Bounds.Height && (!spec.SingleLine || lineCount <= 1);
        var offsetY = spec.CenterVertically && contentHeight < spec.Bounds.Height ? (spec.Bounds.Height - contentHeight) / 2 : 0;

        var ops = new List<DrawOp>();
        foreach (var (para, layout, top) in laidOut)
        {
            var lineTop = spec.Bounds.Top + offsetY + top;
            if (para.RuleAbove)
            {
                var ry = lineTop - paragraphGap;
                ops.Add(new LineOp(new SKPoint(spec.Bounds.MidX - spec.Bounds.Width * 0.3f, ry), new SKPoint(spec.Bounds.MidX + spec.Bounds.Width * 0.3f, ry), new CmykInk(0, 0, 0, 0.45f), 0.4f));
            }

            foreach (var line in layout.TextLines)
            {
                EmitLine(ops, line, spec.Bounds.Left, lineTop);
                lineTop += (float)line.Height;
            }

            layout.Dispose();
        }

        return (new TextFrameResult(ops, size, !fits, lineCount), fits);
    }

    private AvTextLayout BuildLayout(RichParagraph paragraph, float width, float size, float lineHeight)
    {
        var runs = new List<TextRun>();
        GenericTextRunProperties? first = null;
        foreach (var inline in paragraph.Inlines)
        {
            var props = PropertiesFor(inline.Style, size);
            first ??= props;
            runs.Add(inline switch
            {
                TextInline t => new TextCharacters(t.Text, props),
                SymbolInline s => new SymbolRun(s.SymbolId, size, props),
                _ => throw new NotSupportedException(),
            });
        }

        first ??= PropertiesFor(CharStyle.Body, size);
        var rtl = runs.OfType<TextCharacters>().Any(r => r.Text.Span.ContainsAnyInRange('֐', 'ࣿ'));
        var paragraphProps = new GenericTextParagraphProperties(
            rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight,
            paragraph.Align == ParagraphAlign.End ? TextAlignment.End : TextAlignment.Start,
            true,
            false,
            first,
            TextWrapping.Wrap,
            lineHeight,
            0,
            0);
        return new AvTextLayout(new RunSource(runs), paragraphProps, null, width, double.PositiveInfinity);
    }

    private GenericTextRunProperties PropertiesFor(CharStyle style, float size)
    {
        var typeface = new Typeface(
            new FontFamily($"{CollectionKey}#{_primaryFamily}"),
            style.Italic ? FontStyle.Italic : FontStyle.Normal,
            style.Bold ? FontWeight.Bold : FontWeight.Normal);
        var features = new FontFeatureCollection();
        if (style.SmallCaps)
        {
            features.Add(FontFeature.Parse("smcp"));
        }

        var props = new GenericTextRunProperties(typeface, size, fontFeatures: features);
        _styleOf[props] = style;
        return props;
    }

    private void EmitLine(List<DrawOp> ops, TextLine line, float left, float lineTop)
    {
        var baseline = lineTop + (float)line.Baseline;
        var x = left + (float)line.Start;
        foreach (var run in line.TextRuns)
        {
            switch (run)
            {
                case ShapedTextRun shaped:
                {
                    var buffer = shaped.ShapedBuffer;
                    var font = FontFor(buffer.GlyphTypeface);
                    var style = _styleOf.GetValueOrDefault(shaped.Properties, CharStyle.Body);
                    var glyphs = new ushort[buffer.Length];
                    var positions = new SKPoint[buffer.Length];
                    var runStart = x;
                    for (var i = 0; i < buffer.Length; i++)
                    {
                        var g = buffer[i];
                        glyphs[i] = g.GlyphIndex;
                        positions[i] = new SKPoint(x + (float)g.GlyphOffset.X, baseline + (float)g.GlyphOffset.Y);
                        x += (float)g.GlyphAdvance;
                    }

                    ops.Add(new GlyphRunOp(font, (float)buffer.FontRenderingEmSize, glyphs, positions, RoleStyles.ColorOf(style)));
                    if (style.Role == TextRole.BrokenCardReference)
                    {
                        ops.Add(new WavyUnderlineOp(runStart, x, baseline + 1.4f, RoleStyles.ColorOf(style)));
                    }

                    break;
                }

                case SymbolRun symbol:
                {
                    var h = symbol.EmSize * RoleStyles.SymbolEm;
                    var l = x + symbol.EmSize * RoleStyles.SymbolPadEm;
                    var centerY = baseline - symbol.EmSize * RoleStyles.SymbolCenterAboveBaselineEm;
                    ops.Add(new SymbolOp(symbol.SymbolId, new SKRect(l, centerY - h / 2, l + h, centerY + h / 2)));
                    x += (float)symbol.Size.Width;
                    break;
                }

                case DrawableTextRun drawable:
                    x += (float)drawable.Size.Width;
                    break;
            }
        }
    }

    private FontFile FontFor(GlyphTypeface typeface)
    {
        var italic = typeface.Style != FontStyle.Normal;
        return _byFace.TryGetValue((typeface.FamilyName, (int)typeface.Weight, italic), out var f)
            ? f
            : _byFace.FirstOrDefault(kv => kv.Key.Family == typeface.FamilyName).Value
              ?? throw new InvalidOperationException($"Avalonia chose a font Hammock didn't load: {typeface.FamilyName}");
    }

    /// <summary>
    /// Font settings a host app passes to its AppBuilder, so Route A can share that app's Avalonia
    /// instead of starting its own headless one.
    /// </summary>
    public static FontManagerOptions FontOptions(FontLibrary fonts) => new()
    {
        DefaultFamilyName = $"{CollectionKey}#{fonts.Primary(Face.Regular).Typeface.FamilyName}",
        FontFallbacks = fonts.AllFiles.Skip(4)
            .Select(f => new FontFallback { FontFamily = new FontFamily($"{CollectionKey}#{f.Typeface.FamilyName}") })
            .ToList(),
    };

    private static void EnsureAvalonia(FontLibrary fonts)
    {
        lock (InitLock)
        {
            if (_initialized)
            {
                return;
            }

            // A desktop app has already set Avalonia up (with FontOptions); a command-line tool has not.
            if (Application.Current is null)
            {
                AppBuilder.Configure<Application>()
                    .UseSkia()
                    .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
                    .With(FontOptions(fonts))
                    .SetupWithoutStarting();
            }

            var collection = new FileFontCollection(new Uri(CollectionKey));
            foreach (var file in fonts.AllFiles)
            {
                if (!collection.TryAddGlyphTypeface(new MemoryStream(File.ReadAllBytes(file.Path)), out _))
                {
                    throw new InvalidOperationException($"Avalonia could not load {file.Path}");
                }
            }

            FontManager.Current.AddFontCollection(collection);
            _initialized = true;
        }
    }

    /// <summary>Hammock's font files, registered with Avalonia under one collection key.</summary>
    private sealed class FileFontCollection(Uri key) : FontCollectionBase
    {
        public override Uri Key => key;
    }

    /// <summary>An inline symbol as Avalonia sees it: an object of a given size sitting on the baseline.</summary>
    private sealed class SymbolRun(string symbolId, float emSize, TextRunProperties properties) : DrawableTextRun
    {
        public string SymbolId => symbolId;
        public float EmSize => emSize;
        public override TextRunProperties Properties => properties;
        public override int Length => 1;
        public override Size Size => new(emSize * (RoleStyles.SymbolEm + 2 * RoleStyles.SymbolPadEm), emSize);
        public override double Baseline => emSize * 0.8;

        public override void Draw(DrawingContext drawingContext, Point origin)
        {
            // Never drawn by Avalonia: Hammock converts lines to its own display list.
        }
    }

    /// <summary>Feeds runs to the formatter, slicing a run when formatting resumes mid-run.</summary>
    private sealed class RunSource(IReadOnlyList<TextRun> runs) : ITextSource
    {
        public TextRun GetTextRun(int textSourceIndex)
        {
            var start = 0;
            foreach (var run in runs)
            {
                if (textSourceIndex < start + run.Length)
                {
                    var offset = textSourceIndex - start;
                    return offset == 0 || run is not TextCharacters chars
                        ? run
                        : new TextCharacters(chars.Text[offset..], chars.Properties!);
                }

                start += run.Length;
            }

            return new TextEndOfParagraph();
        }
    }
}
