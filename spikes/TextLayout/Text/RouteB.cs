using System.Text;
using Avalonia.Media.TextFormatting.Unicode;
using Hammock.Spikes.TextLayout.Render;
using SkiaSharp;
using HB = HarfBuzzSharp;

namespace Hammock.Spikes.TextLayout.Text;

/// <summary>
/// Route B: Hammock's own thin layout layer.
/// Shaping = HarfBuzz. Line-break opportunities = Unicode UAX #14 via Avalonia's public LineBreakEnumerator.
/// Ours: font fallback, inline symbols, greedy line filling, alignment, fitting.
/// Known spike limits: no mixed-direction (bidi) paragraphs, no re-shaping at line edges, no justification.
/// </summary>
public sealed class RouteB(FontLibrary fonts) : ITextLayoutRoute
{
    public string Name => "B — HarfBuzz + Hammock layout";

    private sealed record Glyph(int Cluster, ushort Id, float Advance, float Dx, float Dy, FontFile? Font, float Size, CharStyle Style, string? Symbol);

    private sealed record ShapedParagraph(RichParagraph Source, string BreakText, List<List<Glyph>> Runs, float[] AdvanceAt, bool Rtl);

    public TextFrameResult Layout(IReadOnlyList<RichParagraph> paragraphs, TextFrameSpec spec) =>
        FitLoop.Fit(spec, size => LayoutAt(paragraphs, spec, size));

    private (TextFrameResult, bool) LayoutAt(IReadOnlyList<RichParagraph> paragraphs, TextFrameSpec spec, float size)
    {
        var width = spec.Bounds.Width;
        using var metricsFont = new SKFont(fonts.Primary(Face.Regular).Typeface, size);
        var ascent = -metricsFont.Metrics.Ascent;
        var lineHeight = size * spec.Leading;
        var paragraphGap = size * 0.45f;

        var placed = new List<(ShapedParagraph Para, List<(int Start, int End)> Lines, float Top)>();
        var y = 0f;
        var tooWide = false;
        var totalLines = 0;
        for (var p = 0; p < paragraphs.Count; p++)
        {
            var shaped = Shape(paragraphs[p], size);
            var (lines, overflow) = BreakLines(shaped, width);
            tooWide |= overflow;
            if (p > 0)
            {
                y += paragraphGap * (paragraphs[p].RuleAbove ? 2 : 1);
            }

            placed.Add((shaped, lines, y));
            y += lines.Count * lineHeight;
            totalLines += lines.Count;
        }

        var contentHeight = y - lineHeight + ascent + (-metricsFont.Metrics.Ascent * 0.25f);
        var fits = !tooWide && contentHeight <= spec.Bounds.Height && (!spec.SingleLine || totalLines <= 1);
        var offsetY = spec.CenterVertically && contentHeight < spec.Bounds.Height ? (spec.Bounds.Height - contentHeight) / 2 : 0;

        var ops = new List<DrawOp>();
        foreach (var (para, lines, top) in placed)
        {
            if (para.Source.RuleAbove)
            {
                var ry = spec.Bounds.Top + offsetY + top - paragraphGap;
                var cx = spec.Bounds.MidX;
                ops.Add(new LineOp(new SKPoint(cx - width * 0.3f, ry), new SKPoint(cx + width * 0.3f, ry), new SKColor(0x88, 0x88, 0x88), 0.4f));
            }

            for (var i = 0; i < lines.Count; i++)
            {
                var baseline = spec.Bounds.Top + offsetY + top + ascent + i * lineHeight;
                EmitLine(ops, para, lines[i], spec.Bounds, baseline, size);
            }
        }

        return (new TextFrameResult(ops, size, !fits, totalLines), fits);
    }

    private ShapedParagraph Shape(RichParagraph paragraph, float size)
    {
        var text = new StringBuilder();
        var breakText = new StringBuilder();
        var runs = new List<List<Glyph>>();

        // Build the paragraph's full text first so HarfBuzz sees surrounding context.
        var spans = new List<(Inline Inline, int Start, int Length)>();
        foreach (var inline in paragraph.Inlines)
        {
            var start = text.Length;
            if (inline is TextInline t)
            {
                text.Append(t.Text);
                breakText.Append(t.Text);
            }
            else
            {
                text.Append('￼');
                breakText.Append('X'); // symbols break like letters: "+(x)" never splits from its "+"
            }

            spans.Add((inline, start, text.Length - start));
        }

        var full = text.ToString();
        var rtl = IsRtl(full);
        foreach (var (inline, start, length) in spans)
        {
            if (inline is SymbolInline s)
            {
                var advance = size * (RoleStyles.SymbolEm + 2 * RoleStyles.SymbolPadEm);
                runs.Add([new Glyph(start, 0, advance, 0, 0, null, size, s.Style, s.SymbolId)]);
                continue;
            }

            foreach (var (fontRunStart, fontRunLength, font) in SplitByFont(full, start, length, RoleStyles.FaceOf(inline.Style)))
            {
                runs.Add(ShapeRun(full, fontRunStart, fontRunLength, font, size, inline.Style, rtl));
            }
        }

        var advanceAt = new float[full.Length + 1];
        foreach (var g in runs.SelectMany(r => r))
        {
            advanceAt[g.Cluster] += g.Advance;
        }

        return new ShapedParagraph(paragraph, breakText.ToString(), runs, advanceAt, rtl);
    }

    private IEnumerable<(int Start, int Length, FontFile Font)> SplitByFont(string text, int start, int length, Face face)
    {
        var runStart = start;
        FontFile? current = null;
        var i = start;
        while (i < start + length)
        {
            var cp = char.ConvertToUtf32(text, i);
            // Spaces, punctuation and symbols stay in the current font run when it can draw them,
            // so a run of Arabic or Japanese isn't chopped up at every space.
            var neutral = !char.IsLetterOrDigit(text, i);
            var font = neutral && current is not null && current.HasGlyph(cp) ? current : fonts.Resolve(face, cp);
            if (current is not null && font != current)
            {
                yield return (runStart, i - runStart, current);
                runStart = i;
            }

            current = font;
            i += char.IsSurrogatePair(text, i) ? 2 : 1;
        }

        if (current is not null)
        {
            yield return (runStart, start + length - runStart, current);
        }
    }

    private static List<Glyph> ShapeRun(string text, int start, int length, FontFile font, float size, CharStyle style, bool rtlParagraph)
    {
        using var buffer = new HB.Buffer();
        buffer.AddUtf16(text, start, length);
        buffer.GuessSegmentProperties();
        // Without a real bidi algorithm, a right-to-left paragraph shapes every run right-to-left.
        // Embedded left-to-right words (Latin names, numbers) would come out wrong: see the spike findings.
        buffer.Direction = rtlParagraph ? HB.Direction.RightToLeft : HB.Direction.LeftToRight;
        HB.Feature[] features = style.SmallCaps ? [new HB.Feature(HB.Tag.Parse("smcp"), 1u, 0u, uint.MaxValue)] : [];
        font.HbFont.Shape(buffer, features);

        var scale = size / font.UnitsPerEm;
        var infos = buffer.GlyphInfos;
        var positions = buffer.GlyphPositions;
        var glyphs = new List<Glyph>(infos.Length);
        for (var i = 0; i < infos.Length; i++)
        {
            glyphs.Add(new Glyph(
                (int)infos[i].Cluster,
                (ushort)infos[i].Codepoint,
                positions[i].XAdvance * scale,
                positions[i].XOffset * scale,
                positions[i].YOffset * scale,
                font,
                size,
                style,
                null));
        }

        return glyphs;
    }

    private static (List<(int Start, int End)> Lines, bool Overflow) BreakLines(ShapedParagraph p, float maxWidth)
    {
        float Width(int a, int b)
        {
            while (b > a && char.IsWhiteSpace(p.BreakText[b - 1]))
            {
                b--; // trailing spaces hang outside the box; they never count toward the line width
            }

            var w = 0f;
            for (var i = a; i < b; i++)
            {
                w += p.AdvanceAt[i];
            }

            return w;
        }

        var breaks = new List<LineBreak>();
        var enumerator = new LineBreakEnumerator(p.BreakText.AsSpan());
        while (enumerator.MoveNext(out var lb))
        {
            breaks.Add(lb);
        }

        var lines = new List<(int, int)>();
        var overflow = false;
        var lineStart = 0;
        LineBreak? lastFit = null;
        var k = 0;
        while (k < breaks.Count)
        {
            var b = breaks[k];
            if (Width(lineStart, b.PositionMeasure) <= maxWidth)
            {
                lastFit = b;
                if (b.Required)
                {
                    lines.Add((lineStart, b.PositionMeasure));
                    lineStart = b.PositionWrap;
                    lastFit = null;
                }

                k++;
                continue;
            }

            if (lastFit is { } fit)
            {
                lines.Add((lineStart, fit.PositionMeasure));
                lineStart = fit.PositionWrap;
                lastFit = null;
                continue; // re-test the same break from the new line start
            }

            overflow = true; // a single unbreakable word is wider than the box
            lines.Add((lineStart, b.PositionMeasure));
            lineStart = b.PositionWrap;
            k++;
        }

        if (lastFit is { } tail && lineStart < tail.PositionMeasure)
        {
            lines.Add((lineStart, tail.PositionMeasure));
        }

        return (lines, overflow);
    }

    private static void EmitLine(List<DrawOp> ops, ShapedParagraph p, (int Start, int End) line, SKRect box, float baseline, float size)
    {
        var lineWidth = 0f;
        for (var i = line.Start; i < line.End; i++)
        {
            lineWidth += p.AdvanceAt[i];
        }

        var alignEnd = (p.Source.Align == ParagraphAlign.End) != p.Rtl;
        var x = alignEnd ? box.Right - lineWidth : box.Left;

        IEnumerable<List<Glyph>> visualRuns = p.Rtl ? Enumerable.Reverse(p.Runs) : p.Runs;
        var batch = new List<(Glyph G, float X)>();
        foreach (var run in visualRuns)
        {
            foreach (var g in run)
            {
                if (g.Cluster < line.Start || g.Cluster >= line.End)
                {
                    continue;
                }

                if (g.Symbol is not null)
                {
                    Flush(ops, batch, baseline);
                    var h = size * RoleStyles.SymbolEm;
                    var left = x + size * RoleStyles.SymbolPadEm;
                    var centerY = baseline - size * RoleStyles.SymbolCenterAboveBaselineEm;
                    ops.Add(new SymbolOp(g.Symbol, new SKRect(left, centerY - h / 2, left + h, centerY + h / 2)));
                }
                else
                {
                    if (batch.Count > 0 && (batch[^1].G.Font != g.Font || batch[^1].G.Style != g.Style))
                    {
                        Flush(ops, batch, baseline);
                    }

                    batch.Add((g, x));
                }

                x += g.Advance;
            }
        }

        Flush(ops, batch, baseline);
    }

    private static void Flush(List<DrawOp> ops, List<(Glyph G, float X)> batch, float baseline)
    {
        if (batch.Count == 0)
        {
            return;
        }

        var first = batch[0].G;
        ops.Add(new GlyphRunOp(
            first.Font!,
            first.Size,
            batch.Select(b => b.G.Id).ToArray(),
            batch.Select(b => new SKPoint(b.X + b.G.Dx, baseline - b.G.Dy)).ToArray(),
            RoleStyles.ColorOf(first.Style)));
        if (first.Style.Role == TextRole.BrokenCardReference)
        {
            var end = batch[^1].X + batch[^1].G.Advance;
            ops.Add(new WavyUnderlineOp(batch[0].X, end, baseline + 1.4f, RoleStyles.ColorOf(first.Style)));
        }

        batch.Clear();
    }

    private static bool IsRtl(string text)
    {
        foreach (var c in text)
        {
            if (c is >= '֐' and <= 'ࣿ' or >= 'יִ' and <= '﷿' or >= 'ﹰ' and <= '﻿')
            {
                return true;
            }

            if (char.IsLetter(c))
            {
                return false;
            }
        }

        return false;
    }
}
