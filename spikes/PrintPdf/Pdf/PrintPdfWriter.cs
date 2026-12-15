using System.Globalization;
using System.Text;
using Hammock.Spikes.PrintPdf.Color;
using Hammock.Spikes.TextLayout.Render;
using SkiaSharp;
using static Hammock.Spikes.PrintPdf.Pdf.PdfFile;

namespace Hammock.Spikes.PrintPdf.Pdf;

/// <summary>Physical print settings. In Hammock proper this is an Output Profile.</summary>
public sealed record PrintSettings
{
    public float BleedMm { get; init; } = 3;
    public float SlugMm { get; init; } = 10;
    public float MarkLengthMm { get; init; } = 5;
    public float MarkWeightPt { get; init; } = 0.25f;

    /// <summary>Resolution at which raster effects (glows, shadows) are rendered.</summary>
    public int EffectDpi { get; init; } = 300;
}

/// <summary>
/// Writes display lists as a PDF/X-4 file for commercial print:
/// CMYK output intent (ICC), text converted to outlines, vector symbols, spot inks as separations,
/// raster effects at print resolution with soft masks, bleed/trim boxes and crop marks.
/// </summary>
public sealed class PrintPdfWriter(ColorManager color, SymbolVectors symbols, PrintSettings settings)
{
    private const float Mm = 72f / 25.4f;

    private readonly PdfFile _pdf = new();
    private readonly Dictionary<string, PdfRef> _separations = new(StringComparer.Ordinal);
    private readonly Dictionary<SKImage, PdfRef> _images = new(ReferenceEqualityComparer.Instance);
    private PdfRef? _overprint;

    public void Write(string path, string title, IReadOnlyList<(string Name, DisplayList List)> cards)
    {
        var pagesRef = _pdf.Reserve();
        var pageRefs = cards.Select(c => WritePage(c.Name, c.List, pagesRef)).ToList();
        _pdf.Set(pagesRef, $"<< /Type /Pages /Kids [{string.Join(' ', pageRefs)}] /Count {pageRefs.Count} >>");

        var now = DateTimeOffset.UtcNow;
        var icc = _pdf.AddStream(color.ProfileBytes, "/N 4");
        var intent = _pdf.Add($"<< /Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier {Text(color.OutputConditionIdentifier)} " +
                              $"/RegistryName (http://www.color.org) /Info {Text(color.ProfileName)} /DestOutputProfile {icc} >>");
        var metadata = _pdf.AddStream(Encoding.UTF8.GetBytes(Xmp(title, now)), "/Type /Metadata /Subtype /XML", compress: false);
        var pdfDate = "D:" + now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture) + "+00'00'";
        var info = _pdf.Add($"<< /Title {Text(title)} /Producer (Hammock) /Creator (Hammock print spike) /CreationDate ({pdfDate}) /ModDate ({pdfDate}) /Trapped /False /GTS_PDFXVersion (PDF/X-4) >>");
        var catalog = _pdf.Add($"<< /Type /Catalog /Pages {pagesRef} /Metadata {metadata} /OutputIntents [{intent}] >>");

        using var file = File.Create(path);
        _pdf.Save(file, catalog, info, Guid.NewGuid().ToByteArray()); // the file identifier only has to be unique
    }

    private PdfRef WritePage(string name, DisplayList list, PdfRef parent)
    {
        var bleed = settings.BleedMm * Mm;
        var offset = (settings.BleedMm + settings.SlugMm) * Mm; // trim corner position on the sheet
        var w = list.Size.Width;
        var h = list.Size.Height;
        var media = new SKSize(w + 2 * offset, h + 2 * offset);
        var page = new Page(this);
        var c = page.Content;

        // Flip to Hammock's coordinates: origin at the trim's top-left corner, y pointing down, units in points.
        c.Transform(new SKMatrix(1, 0, offset, 0, -1, offset + h, 0, 0, 1));
        CropMarks(page, w, h, bleed);
        SlugLine(page, name, h, bleed);

        c.Save();
        c.Rect(new SKRect(-bleed, -bleed, w + bleed, h + bleed));
        c.Clip();
        foreach (var op in list.Ops)
        {
            Emit(page, op);
        }

        c.Restore();

        var contents = _pdf.AddStream(c.ToBytes());
        string Box(float l, float t) => $"[{Num(l)} {Num(t)} {Num(media.Width - l)} {Num(media.Height - t)}]";
        return _pdf.Add(
            $"<< /Type /Page /Parent {parent} /MediaBox [0 0 {Num(media.Width)} {Num(media.Height)}] " +
            $"/BleedBox {Box(offset - bleed, offset - bleed)} /TrimBox {Box(offset, offset)} " +
            $"/Resources {page.ResourceDictionary()} /Contents {contents} " +
            "/Group << /S /Transparency /CS /DeviceCMYK /I false /K false >> >>");
    }

    private void Emit(Page page, DrawOp op)
    {
        var c = page.Content;
        switch (op)
        {
            case RectOp r:
            {
                using var path = new SKPath();
                path.AddRoundRect(r.Rect, r.Radius, r.Radius);
                if (r.Fill is { } fill)
                {
                    WithInk(page, fill, stroke: false, () => { c.Path(path); c.Fill(); });
                }

                if (r.Stroke is { } stroke)
                {
                    WithInk(page, stroke, stroke: true, () => { c.LineWidth(r.StrokeWidth); c.Path(path); c.Stroke(); });
                }

                break;
            }

            case LineOp l:
                WithInk(page, l.Color, stroke: true, () =>
                {
                    c.LineWidth(l.Width);
                    c.Op($"{Num(l.From.X)} {Num(l.From.Y)} m {Num(l.To.X)} {Num(l.To.Y)} l S");
                });
                break;

            case GlyphRunOp g:
            {
                // Text as outlines: exact glyph shapes from the font, no font embedding needed.
                using var path = GlyphOutlines(g);
                WithInk(page, g.Color, stroke: false, () => { c.Path(path); c.Fill(); });
                break;
            }

            case SymbolOp s:
                EmitSymbol(page, s);
                break;

            case WavyUnderlineOp wavy:
            {
                using var path = SkiaRenderer.WavyPath(wavy);
                WithInk(page, wavy.Color, stroke: true, () => { c.LineWidth(0.45f); c.Path(path); c.Stroke(); });
                break;
            }

            case ImageOp i:
                c.DrawXObject(page.UseXObject(ImageXObject(i.Image)), Placement(i.Rect));
                break;

            case GlowOp glow:
                EmitGlow(page, glow);
                break;

            default:
                throw new NotSupportedException(op.GetType().Name);
        }
    }

    /// <summary>Sets the ink (process CMYK or a spot separation, with overprint for spots), runs the drawing, restores.</summary>
    private void WithInk(Page page, Ink ink, bool stroke, Action draw)
    {
        var c = page.Content;
        c.Save();
        switch (ink)
        {
            case SpotInk spot:
                var cs = page.UseColorSpace(Separation(spot.Name, spot.Alternate));
                c.Op(stroke ? $"{cs} CS {Num(spot.Tint)} SCN" : $"{cs} cs {Num(spot.Tint)} scn");
                if (spot.Overprint)
                {
                    c.Op($"{page.UseExtGState(Overprint())} gs");
                }

                break;
            default:
                var k = color.ToCmyk(ink);
                c.Op($"{Num(k.C)} {Num(k.M)} {Num(k.Y)} {Num(k.K)} {(stroke ? "K" : "k")}");
                if (color.Policy.OverprintPureBlack && k == CmykInk.Black)
                {
                    c.Op($"{page.UseExtGState(Overprint())} gs");
                }

                break;
        }

        draw();
        c.Restore();
    }

    private static SKPath GlyphOutlines(GlyphRunOp g)
    {
        using var font = new SKFont(g.Font.Typeface, g.Size) { Hinting = SKFontHinting.None, Subpixel = true };
        var path = new SKPath();
        for (var i = 0; i < g.Glyphs.Length; i++)
        {
            using var glyph = font.GetGlyphPath(g.Glyphs[i]);
            if (glyph is not null)
            {
                path.AddPath(glyph, g.Positions[i].X, g.Positions[i].Y);
            }
        }

        return path;
    }

    private void EmitSymbol(Page page, SymbolOp s)
    {
        var (shapes, bounds) = symbols.Get(s.SymbolId);
        var c = page.Content;
        c.Save();
        var toRect = SKMatrix.CreateTranslation(s.Rect.Left, s.Rect.Top)
            .PreConcat(SKMatrix.CreateScale(s.Rect.Width / bounds.Width, s.Rect.Height / bounds.Height))
            .PreConcat(SKMatrix.CreateTranslation(-bounds.Left, -bounds.Top));
        c.Transform(toRect);
        foreach (var shape in shapes)
        {
            c.Save();
            c.Transform(shape.Matrix);
            if (shape.Fill is { } fill)
            {
                WithInk(page, fill, stroke: false, () => { c.Path(shape.Path); c.Fill(); });
            }

            if (shape.Stroke is { } stroke)
            {
                WithInk(page, stroke, stroke: true, () =>
                {
                    c.LineWidth(shape.StrokeWidth);
                    c.LineStyle(shape.Cap, shape.Join);
                    c.Path(shape.Path);
                    c.Stroke();
                });
            }

            c.Restore();
        }

        c.Restore();
    }

    /// <summary>
    /// A glow is rasterised at print resolution: its shape becomes a soft mask (alpha) over a solid
    /// CMYK colour. The radius is physical, so it matches the screen preview exactly.
    /// </summary>
    private void EmitGlow(Page page, GlowOp glow)
    {
        var bounds = SKRect.Empty;
        foreach (var op in glow.Content.OfType<GlyphRunOp>())
        {
            using var p = GlyphOutlines(op);
            bounds = bounds.IsEmpty ? p.Bounds : SKRect.Union(bounds, p.Bounds);
        }

        if (bounds.IsEmpty)
        {
            return;
        }

        bounds.Inflate(glow.Radius * 2, glow.Radius * 2);
        var scale = settings.EffectDpi / 72f;
        var width = (int)Math.Ceiling(bounds.Width * scale);
        var height = (int)Math.Ceiling(bounds.Height * scale);
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            canvas.Scale(scale);
            canvas.Translate(-bounds.Left, -bounds.Top);
            using var blur = new SKPaint { ImageFilter = SKImageFilter.CreateBlur(glow.Radius / 2, glow.Radius / 2) };
            canvas.SaveLayer(blur);
            using var solid = new SKPaint { IsAntialias = true, Color = SKColors.White };
            foreach (var op in glow.Content.OfType<GlyphRunOp>())
            {
                using var p = GlyphOutlines(op);
                canvas.DrawPath(p, solid);
            }

            canvas.Restore();
        }

        var alpha = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                alpha[y * width + x] = bitmap.GetPixel(x, y).Alpha;
            }
        }

        var k = color.ToCmyk(glow.Color);
        var pixel = new[] { Byte(k.C), Byte(k.M), Byte(k.Y), Byte(k.K) };
        var solidCmyk = new byte[width * height * 4];
        for (var i = 0; i < solidCmyk.Length; i++)
        {
            solidCmyk[i] = pixel[i % 4];
        }

        var mask = _pdf.AddStream(alpha, $"/Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceGray /BitsPerComponent 8");
        var image = _pdf.AddStream(solidCmyk, $"/Type /XObject /Subtype /Image /Width {width} /Height {height} /ColorSpace /DeviceCMYK /BitsPerComponent 8 /SMask {mask}");
        page.Content.DrawXObject(page.UseXObject(image), Placement(bounds));
    }

    /// <summary>Artwork: sRGB pixels converted to the press CMYK (perceptual), alpha kept as a soft mask.</summary>
    private PdfRef ImageXObject(SKImage image)
    {
        if (_images.TryGetValue(image, out var existing))
        {
            return existing;
        }

        using var bitmap = SKBitmap.FromImage(image);
        var (cmyk, alpha) = color.ImageToCmyk(bitmap);
        var smask = alpha.All(a => a == 255) ? "" :
            $"/SMask {_pdf.AddStream(alpha, $"/Type /XObject /Subtype /Image /Width {bitmap.Width} /Height {bitmap.Height} /ColorSpace /DeviceGray /BitsPerComponent 8")}";
        var r = _pdf.AddStream(cmyk, $"/Type /XObject /Subtype /Image /Width {bitmap.Width} /Height {bitmap.Height} /ColorSpace /DeviceCMYK /BitsPerComponent 8 {smask}");
        _images[image] = r;
        return r;
    }

    /// <summary>Maps an image's unit square onto a rectangle in Hammock's y-down coordinates.</summary>
    private static SKMatrix Placement(SKRect r) => new(r.Width, 0, r.Left, 0, -r.Height, r.Bottom, 0, 0, 1);

    private void CropMarks(Page page, float w, float h, float bleed)
    {
        var length = settings.MarkLengthMm * Mm;
        var c = page.Content;
        var all = page.UseColorSpace(Separation("All", new CmykInk(1, 1, 1, 1)));
        c.Save();
        c.Op($"{all} CS 1 SCN");
        c.LineWidth(settings.MarkWeightPt);
        foreach (var x in new[] { 0f, w })
        {
            foreach (var y in new[] { 0f, h })
            {
                var dx = x == 0 ? -1 : 1;
                var dy = y == 0 ? -1 : 1;
                // Marks start outside the bleed so they never print on the card.
                c.Op($"{Num(x + dx * bleed)} {Num(y)} m {Num(x + dx * (bleed + length))} {Num(y)} l S");
                c.Op($"{Num(x)} {Num(y + dy * bleed)} m {Num(x)} {Num(y + dy * (bleed + length))} l S");
            }
        }

        c.Restore();
    }

    private void SlugLine(Page page, string name, float h, float bleed)
    {
        var text = $"Hammock  ·  {name}  ·  trim 63 × 88 mm  ·  bleed {settings.BleedMm} mm  ·  {color.OutputConditionIdentifier}";
        using var typeface = SKTypeface.Default;
        using var font = new SKFont(typeface, 5.5f);
        var glyphs = font.GetGlyphs(text);
        var widths = font.GetGlyphWidths(glyphs);
        using var path = new SKPath();
        var x = 0f;
        var baseline = h + bleed + settings.MarkLengthMm * Mm + 4;
        for (var i = 0; i < glyphs.Length; i++)
        {
            using var g = font.GetGlyphPath(glyphs[i]);
            if (g is not null)
            {
                path.AddPath(g, x, baseline);
            }

            x += widths[i];
        }

        var all = page.UseColorSpace(Separation("All", new CmykInk(1, 1, 1, 1)));
        page.Content.Save();
        page.Content.Op($"{all} cs 1 scn");
        page.Content.Path(path);
        page.Content.Fill();
        page.Content.Restore();
    }

    private PdfRef Separation(string name, CmykInk alternate)
    {
        if (!_separations.TryGetValue(name, out var r))
        {
            r = _pdf.Add($"[/Separation {PdfFile.Name(name)} /DeviceCMYK << /FunctionType 2 /Domain [0 1] /C0 [0 0 0 0] " +
                         $"/C1 [{Num(alternate.C)} {Num(alternate.M)} {Num(alternate.Y)} {Num(alternate.K)}] /N 1 >>]");
            _separations[name] = r;
        }

        return r;
    }

    private PdfRef Overprint() => _overprint ??= _pdf.Add("<< /Type /ExtGState /OP true /op true /OPM 1 >>");

    private static byte Byte(float v) => (byte)Math.Clamp(MathF.Round(v * 255), 0, 255);

    private static string Xmp(string title, DateTimeOffset now)
    {
        var date = now.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var id = Guid.NewGuid();
        var escapedTitle = System.Security.SecurityElement.Escape(title);
        return $"""
            <?xpacket begin="﻿" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
             <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description rdf:about=""
                xmlns:pdfxid="http://www.npes.org/pdfx/ns/id/"
                xmlns:pdf="http://ns.adobe.com/pdf/1.3/"
                xmlns:xmp="http://ns.adobe.com/xap/1.0/"
                xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/"
                xmlns:dc="http://purl.org/dc/elements/1.1/">
               <pdfxid:GTS_PDFXVersion>PDF/X-4</pdfxid:GTS_PDFXVersion>
               <pdf:Producer>Hammock</pdf:Producer>
               <pdf:Trapped>False</pdf:Trapped>
               <xmp:CreatorTool>Hammock print spike</xmp:CreatorTool>
               <xmp:CreateDate>{date}</xmp:CreateDate>
               <xmp:ModifyDate>{date}</xmp:ModifyDate>
               <xmp:MetadataDate>{date}</xmp:MetadataDate>
               <dc:format>application/pdf</dc:format>
               <dc:title><rdf:Alt><rdf:li xml:lang="x-default">{escapedTitle}</rdf:li></rdf:Alt></dc:title>
               <xmpMM:DocumentID>uuid:{id}</xmpMM:DocumentID>
               <xmpMM:InstanceID>uuid:{id}</xmpMM:InstanceID>
               <xmpMM:RenditionClass>default</xmpMM:RenditionClass>
               <xmpMM:VersionID>1</xmpMM:VersionID>
              </rdf:Description>
             </rdf:RDF>
            </x:xmpmeta>
            <?xpacket end="w"?>
            """;
    }

    /// <summary>Per-page resource names (/CS0, /GS0, /Im0 …).</summary>
    private sealed class Page(PrintPdfWriter owner)
    {
        private readonly Dictionary<PdfRef, string> _colorSpaces = [];
        private readonly Dictionary<PdfRef, string> _extGStates = [];
        private readonly Dictionary<PdfRef, string> _xObjects = [];

        public ContentBuilder Content { get; } = new();

        public string UseColorSpace(PdfRef r) => Use(_colorSpaces, r, "CS");

        public string UseExtGState(PdfRef r) => Use(_extGStates, r, "GS");

        public string UseXObject(PdfRef r) => Use(_xObjects, r, "Im");

        private static string Use(Dictionary<PdfRef, string> map, PdfRef r, string prefix)
        {
            if (!map.TryGetValue(r, out var name))
            {
                name = $"/{prefix}{map.Count}";
                map[r] = name;
            }

            return name;
        }

        public string ResourceDictionary()
        {
            static string Dict(Dictionary<PdfRef, string> map) => "<< " + string.Join(' ', map.Select(kv => $"{kv.Value} {kv.Key}")) + " >>";
            _ = owner;
            return $"<< /ColorSpace {Dict(_colorSpaces)} /ExtGState {Dict(_extGStates)} /XObject {Dict(_xObjects)} >>";
        }
    }
}
