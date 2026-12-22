using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Hammock.Evaluation;
using Hammock.Print.Pdf;
using Hammock.Rendering;
using static Hammock.Print.Pdf.PdfFile;

namespace Hammock.Print;

/// <summary>
/// A print PDF being made, a page at a time (Phase 4, step 1): each card on a page of its own, its bleed around it,
/// with the trim and bleed boxes a print shop reads. Pictures are written once however many cards show them.
/// Sheets of several cards come with imposition (step 4); PDF/X-4 with its output profile with step 2.
/// </summary>
public sealed class PrintDocument
{
    private readonly PdfFile _file = new();
    private readonly PrintObjects _objects;
    private readonly PdfRef _pages;
    private readonly List<PdfRef> _kids = [];
    private readonly string _title;
    private readonly DateTimeOffset _created;

    /// <param name="title">The document's title, as PDF readers show it: the project's name.</param>
    /// <param name="created">When it was made, written into the file (a fixed time makes identical files).</param>
    public PrintDocument(string title, DateTimeOffset created)
    {
        ArgumentNullException.ThrowIfNull(title);
        _title = title;
        _created = created;
        _objects = new PrintObjects(_file);
        _pages = _file.Reserve();
    }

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
        _kids.Add(_file.Add(
            $"<< /Type /Page /Parent {_pages} /MediaBox {Box(0)} /BleedBox {Box(0)} /TrimBox {Box(bleed)} " +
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
        var catalog = _file.Add($"<< /Type /Catalog /Pages {_pages} >>");
        var date = Text(_created.ToUniversalTime().ToString("'D:'yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture));
        var info = _file.Add($"<< /Title {Text(_title)} /Producer {Text(Producer)} /Creator {Text("Hammock")} /CreationDate {date} /ModDate {date} >>");
        var id = SHA256.HashData(Encoding.UTF8.GetBytes($"{_title}|{date}|{_kids.Count}"))[..16];
        _file.Save(output, catalog, info, id);
    }

    private static string Producer =>
        $"Hammock {typeof(PrintDocument).Assembly.GetName().Version?.ToString(3) ?? "0.0.0"}";
}
