using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hammock.ColourManagement;
using Hammock.Evaluation;
using Hammock.Print.Pdf;
using Hammock.Rendering;
using static Hammock.Print.Pdf.PdfFile;

namespace Hammock.Print;

/// <summary>
/// A print PDF being made, a page at a time: each card on a page of its own, its bleed around it, with the trim and
/// bleed boxes a print shop reads. Pictures are written once however many cards show them. With a print profile it is
/// PDF/X-4 in CMYK, the profile embedded as its output intent (ADR 0040); without one, an RGB PDF for home printers.
/// Sheets of several cards come with imposition (Phase 4, step 4).
/// </summary>
public sealed class PrintDocument
{
    private readonly PdfFile _file = new();
    private readonly PrintObjects _objects;
    private readonly PdfRef _pages;
    private readonly List<PdfRef> _kids = [];
    private readonly string _title;
    private readonly DateTimeOffset _created;
    private readonly OutputProfile? _profile;

    /// <param name="title">The document's title, as PDF readers show it: the project's name.</param>
    /// <param name="created">When it was made, written into the file (a fixed time makes identical files).</param>
    /// <param name="profile">The CMYK print profile to print with (decision W), or none for an RGB PDF.</param>
    /// <param name="pictureResolution">The setup's picture resolution, in ppi: what looks' soft parts are drawn at (decision D).</param>
    public PrintDocument(string title, DateTimeOffset created, OutputProfile? profile = null, int pictureResolution = 300)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(pictureResolution);
        ArgumentNullException.ThrowIfNull(title);
        _title = title;
        _created = created;
        _profile = profile;
        _objects = new PrintObjects(_file, new PrintColours(profile), pictureResolution);
        _pages = _file.Reserve();
    }

    /// <summary>Whether the file is PDF/X-4 in CMYK (with a print profile), rather than RGB.</summary>
    public bool IsPdfX => _profile is not null;

    public int PageCount => _kids.Count;

    /// <summary>Adds <paramref name="card"/> on a page of its own, with its bleed.</summary>
    public void AddCard(DisplayList card, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(sources);
        var bleed = card.Bleed.Points;
        var (width, height) = (card.Size.Width.Points + (2 * bleed), card.Size.Height.Points + (2 * bleed));
        var painter = new CardPainter(_objects, sources, new RectD(0, 0, width, height));

        // Cards are drawn from the top-left trim corner, y downwards; PDF pages go up from the bottom-left.
        painter.Content.Concat(new Affine(1, 0, 0, -1, 0, height));
        painter.Content.Concat(Affine.Translation(bleed, bleed));
        painter.Paint(card.Ops);

        var content = _file.AddStream(painter.Content.ToBytes());
        string Box(double inset) => $"[{Num(inset)} {Num(inset)} {Num(width - inset)} {Num(height - inset)}]";
        // In CMYK, transparency blends in CMYK, as the press prints (PDF/X-4 asks for the page's blending space).
        var group = IsPdfX ? "/Group << /S /Transparency /CS /DeviceCMYK >> " : "";
        _kids.Add(_file.Add(
            $"<< /Type /Page /Parent {_pages} /MediaBox {Box(0)} /BleedBox {Box(0)} /TrimBox {Box(bleed)} {group}" +
            $"/Resources {painter.Resources.Dictionary()} /Contents {content} >>"));
    }

    /// <summary>
    /// Adds a sheet of cards laid out by the imposer (step 4): each card drawn by <paramref name="drawing"/> (its index in
    /// the job, to its front or back display list as the sheet's side asks; null leaves its place empty), clipped to its
    /// trim and the bleed that shows, then the crop marks, then <paramref name="slug"/> (from
    /// <see cref="Imposition.Imposer.SlugDrawing"/>) in the sheet's slug area. The trim and bleed boxes go around the cards.
    /// </summary>
    public void AddSheet(Imposition.Sheet sheet, Func<int, DisplayList?> drawing, IRenderSources sources, DisplayList? slug = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(sources);
        var (width, height) = (sheet.Size.Width.Points, sheet.Size.Height.Points);
        var painter = new CardPainter(_objects, sources, new RectD(0, 0, width, height));
        painter.Content.Concat(new Affine(1, 0, 0, -1, 0, height));
        foreach (var slot in sheet.Slots)
        {
            if (drawing(slot.Card) is not { } card)
            {
                continue;
            }

            var shown = slot.Printed;
            painter.Content.Save();
            painter.Content.Rect(shown.X.Points, shown.Y.Points, shown.Width.Points, shown.Height.Points);
            painter.Content.Clip(false);
            painter.Content.Concat(Affine.Translation(slot.Trim.X.Points, slot.Trim.Y.Points));
            painter.Paint(card.Ops);
            painter.Content.Restore();
        }

        if (sheet.Marks.Count > 0)
        {
            // Registration: on every plate in CMYK, so each plate can be lined up and cut; black in RGB.
            painter.Content.Save();
            painter.Content.Op(IsPdfX ? "1 1 1 1 K" : "0 G");
            painter.Content.Op($"{Num(sheet.MarkWeight.Points)} w 0 J");
            foreach (var mark in sheet.Marks)
            {
                painter.Content.Op($"{Num(mark.X1.Points)} {Num(mark.Y1.Points)} m {Num(mark.X2.Points)} {Num(mark.Y2.Points)} l");
            }

            painter.Content.Stroke();
            painter.Content.Restore();
        }

        if (slug is not null && sheet.SlugArea is { } area)
        {
            painter.Content.Save();
            painter.Content.Concat(Affine.Translation(area.X.Points, area.Y.Points));
            painter.Paint(slug.Ops);
            painter.Content.Restore();
        }

        var content = _file.AddStream(painter.Content.ToBytes());
        string Box(Imposition.SheetRect r) => $"[{Num(r.X.Points)} {Num(height - r.Bottom.Points)} {Num(r.Right.Points)} {Num(height - r.Y.Points)}]";
        var group = IsPdfX ? "/Group << /S /Transparency /CS /DeviceCMYK >> " : "";
        _kids.Add(_file.Add(
            $"<< /Type /Page /Parent {_pages} /MediaBox [0 0 {Num(width)} {Num(height)}] /BleedBox {Box(sheet.BleedBox)} /TrimBox {Box(sheet.TrimBox)} {group}" +
            $"/Resources {painter.Resources.Dictionary()} /Contents {content} >>"));
    }

    /// <summary>Writes the finished PDF to <paramref name="output"/>.</summary>
    public void Save(Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        if (_kids.Count == 0)
        {
            throw new InvalidOperationException("A print PDF needs at least one card.");
        }

        _file.Set(_pages, $"<< /Type /Pages /Kids [{string.Join(' ', _kids)}] /Count {_kids.Count} >>");
        var date = Text(_created.ToUniversalTime().ToString("'D:'yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture));
        var id = SHA256.HashData(Encoding.UTF8.GetBytes($"{_title}|{date}|{_kids.Count}|{_profile?.Description}"))[..16];
        PdfRef catalog, info;
        if (_profile is { } profile)
        {
            // PDF/X-4: the profile as the output intent, and the same facts in the Info dictionary and XMP metadata.
            var icc = _file.AddStream(profile.Bytes, "/N 4");
            var name = Text(profile.Description.Length > 0 ? profile.Description : "Custom");
            var intent = _file.Add($"<< /Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier {name} /Info {name} /DestOutputProfile {icc} >>");
            var metadata = _file.AddStream(Encoding.UTF8.GetBytes(Xmp(new Guid(id))), "/Type /Metadata /Subtype /XML", compress: false);
            catalog = _file.Add($"<< /Type /Catalog /Pages {_pages} /Metadata {metadata} /OutputIntents [{intent}] >>");
            info = _file.Add($"<< /Title {Text(_title)} /Producer {Text(Producer)} /Creator {Text("Hammock")} /CreationDate {date} /ModDate {date} /Trapped /False /GTS_PDFXVersion (PDF/X-4) >>");
        }
        else
        {
            catalog = _file.Add($"<< /Type /Catalog /Pages {_pages} >>");
            info = _file.Add($"<< /Title {Text(_title)} /Producer {Text(Producer)} /Creator {Text("Hammock")} /CreationDate {date} /ModDate {date} >>");
        }

        _file.Save(output, catalog, info, id);
    }

    // The XMP metadata PDF/X-4 requires, matching the Info dictionary (from the print spike, which passes Acrobat's
    // PDF/X-4 check).
    private string Xmp(Guid id)
    {
        var date = _created.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);
        var title = System.Security.SecurityElement.Escape(_title);
        return $"""
            <?xpacket begin="\uFEFF" id="W5M0MpCehiHzreSzNTczkc9d"?>
            <x:xmpmeta xmlns:x="adobe:ns:meta/">
             <rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">
              <rdf:Description rdf:about=""
                xmlns:pdfxid="http://www.npes.org/pdfx/ns/id/"
                xmlns:pdf="http://ns.adobe.com/pdf/1.3/"
                xmlns:xmp="http://ns.adobe.com/xap/1.0/"
                xmlns:xmpMM="http://ns.adobe.com/xap/1.0/mm/"
                xmlns:dc="http://purl.org/dc/elements/1.1/">
               <pdfxid:GTS_PDFXVersion>PDF/X-4</pdfxid:GTS_PDFXVersion>
               <pdf:Producer>{Producer}</pdf:Producer>
               <pdf:Trapped>False</pdf:Trapped>
               <xmp:CreatorTool>Hammock</xmp:CreatorTool>
               <xmp:CreateDate>{date}</xmp:CreateDate>
               <xmp:ModifyDate>{date}</xmp:ModifyDate>
               <xmp:MetadataDate>{date}</xmp:MetadataDate>
               <dc:format>application/pdf</dc:format>
               <dc:title><rdf:Alt><rdf:li xml:lang="x-default">{title}</rdf:li></rdf:Alt></dc:title>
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

    private static string Producer =>
        $"Hammock {typeof(PrintDocument).Assembly.GetName().Version?.ToString(3) ?? "0.0.0"}";
}
