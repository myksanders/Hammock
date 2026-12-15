using System.Diagnostics;
using System.Globalization;
using System.Text;
using Hammock.Spikes.TextLayout.Cards;
using Hammock.Spikes.TextLayout.Render;
using Hammock.Spikes.TextLayout.Text;
using SkiaSharp;

// Phase 0 text spike. Usage: dotnet run -- [--route a|b|both] [--csv path]
// Writes PNGs, a PDF, a contact sheet and a report per route to spikes/out/.

var routeArg = ArgValue("--route") ?? "both";
var repo = FindRepoRoot();
var assets = Path.Combine(AppContext.BaseDirectory, "assets");
var privateDir = Path.Combine(repo, "private");
var csv = ArgValue("--csv") ?? (Directory.Exists(privateDir) ? Directory.GetFiles(privateDir, "*.csv").FirstOrDefault() : null)
    ?? Path.Combine(assets, "sample-cards.csv");
var outRoot = Path.Combine(repo, "spikes", "out");

var cards = CardCsv.Load(csv).ToList();
cards.AddRange(LanguageSamples());
Console.WriteLine($"Loaded {cards.Count} cards from {Path.GetFileName(csv)}");

var fontDir = Path.Combine(assets, "fonts");
using var fonts = new FontLibrary(
    new Dictionary<Face, string>
    {
        [Face.Regular] = Path.Combine(fontDir, "SourceSerif4-Regular.ttf"),
        [Face.Bold] = Path.Combine(fontDir, "SourceSerif4-Bold.ttf"),
        [Face.Italic] = Path.Combine(fontDir, "SourceSerif4-Italic.ttf"),
        [Face.BoldItalic] = Path.Combine(fontDir, "SourceSerif4-BoldItalic.ttf"),
    },
    [Path.Combine(fontDir, "NotoNaskhArabic-Regular.ttf"), Path.Combine(fontDir, "NotoSerifJP-Regular.ttf")]);
using var symbols = new SymbolLibrary(Path.Combine(assets, "symbols"));

var routes = new List<ITextLayoutRoute>();
if (routeArg is "b" or "both")
{
    routes.Add(new RouteB(fonts));
}

if (routeArg is "a" or "both")
{
    routes.Add(new RouteA(fonts));
}

foreach (var route in routes)
{
    RunRoute(route);
}

return 0;

void RunRoute(ITextLayoutRoute route)
{
    var dir = Path.Combine(outRoot, "route-" + route.Name[..1].ToLowerInvariant());
    var cardDir = Path.Combine(dir, "cards");
    if (Directory.Exists(dir))
    {
        Directory.Delete(dir, true);
    }

    Directory.CreateDirectory(cardDir);
    var context = new RuleContext
    {
        CardNames = cards.Select(c => c.Name).ToList(),
        Keywords = ["Concealment", "Overkill", "Scout"],
        SymbolTokens = new Dictionary<string, string> { ["ATK"] = "atk", ["REP"] = "rep", ["DMG"] = "dmg", ["Shield"] = "shield" },
        KnownSymbols = symbols.Ids,
    };

    var stopwatch = Stopwatch.StartNew();
    var rendered = cards.Select(c => (Card: c, R: CardTemplate.Render(c, route, context, TextRulePipeline.Default))).ToList();
    var layoutMs = stopwatch.Elapsed.TotalMilliseconds;

    // PNG per card at 300 dpi.
    const float dpi = 300;
    var scale = dpi / 72f;
    for (var i = 0; i < rendered.Count; i++)
    {
        var (card, r) = rendered[i];
        using var bitmap = new SKBitmap((int)Math.Ceiling(r.List.Size.Width * scale), (int)Math.Ceiling(r.List.Size.Height * scale));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            canvas.Scale(scale);
            SkiaRenderer.Draw(canvas, r.List, symbols);
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(Path.Combine(cardDir, $"{i + 1:000}-{Slug(card.Deck)}-{Slug(card.Name)}.png"), data.ToArray());
    }

    // The same display lists, as vector pages in one PDF (fonts embedded, symbols stay vector).
    using (var stream = File.Create(Path.Combine(dir, "cards.pdf")))
    using (var pdf = SKDocument.CreatePdf(stream, new SKDocumentPdfMetadata { Title = "Hammock text spike — " + route.Name, RasterDpi = 300 }))
    {
        foreach (var (_, r) in rendered)
        {
            var page = pdf.BeginPage(r.List.Size.Width, r.List.Size.Height);
            SkiaRenderer.Draw(page, r.List, symbols);
            pdf.EndPage();
        }

        pdf.Close();
    }

    WriteContactSheet(Path.Combine(dir, "contact-sheet.png"), rendered.Select(x => x.R.List).ToList());
    WriteReport(Path.Combine(dir, "report.md"), route, rendered, layoutMs);
    Console.WriteLine($"{route.Name}: {rendered.Count} cards laid out in {layoutMs:0} ms; {rendered.Count(x => x.R.Rules.Overset)} overset -> {dir}");
}

void WriteContactSheet(string path, IReadOnlyList<DisplayList> lists)
{
    const int columns = 10;
    const float scale = 1.6f; // ~115 dpi thumbnails, drawn from vectors so they stay crisp
    const float gap = 8;
    var cell = new SKSize(CardTemplate.CardSize.Width * scale, CardTemplate.CardSize.Height * scale);
    var rows = (lists.Count + columns - 1) / columns;
    using var bitmap = new SKBitmap((int)(columns * (cell.Width + gap) + gap), (int)(rows * (cell.Height + gap) + gap));
    using var canvas = new SKCanvas(bitmap);
    canvas.Clear(new SKColor(0x2b, 0x2b, 0x2b));
    for (var i = 0; i < lists.Count; i++)
    {
        canvas.Save();
        canvas.Translate(gap + i % columns * (cell.Width + gap), gap + i / columns * (cell.Height + gap));
        canvas.Scale(scale);
        SkiaRenderer.Draw(canvas, lists[i], symbols);
        canvas.Restore();
    }

    using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(path, data.ToArray());
}

void WriteReport(string path, ITextLayoutRoute route, IReadOnlyList<(Card Card, CardTemplate.Rendered R)> rendered, double ms)
{
    var inv = CultureInfo.InvariantCulture;
    var sb = new StringBuilder();
    sb.AppendLine(inv, $"# Text spike report — {route.Name}");
    sb.AppendLine();
    sb.AppendLine(inv, $"- Cards: {rendered.Count}; layout + rules time: {ms:0} ms ({ms / rendered.Count:0.0} ms per card)");
    sb.AppendLine(inv, $"- Rules text fitted at max size (9 pt): {rendered.Count(x => x.R.Rules.FontSize >= 8.99f)}");
    sb.AppendLine(inv, $"- Shrunk to fit: {rendered.Count(x => x.R.Rules.FontSize < 8.99f && !x.R.Rules.Overset)}");
    sb.AppendLine(inv, $"- Overset even at 5.5 pt: {rendered.Count(x => x.R.Rules.Overset)}");
    sb.AppendLine(inv, $"- Names shrunk to fit: {rendered.Count(x => x.R.Name.FontSize < 10.49f)}");
    sb.AppendLine();
    sb.AppendLine("| # | Deck | Card | Rules size | Lines | Problems |");
    sb.AppendLine("|---|---|---|---|---|---|");
    foreach (var (card, r) in rendered)
    {
        var problems = string.Join("<br>", r.Diagnostics.Select(d => $"{d.Severity}: {d.Message}"));
        sb.AppendLine(inv, $"| {card.Number} | {card.Deck} | {card.Name.Trim()} | {r.Rules.FontSize:0.0} pt{(r.Rules.Overset ? " **OVERSET**" : "")} | {r.Rules.LineCount} | {problems} |");
    }

    File.WriteAllText(path, sb.ToString());
}

static IEnumerable<Card> LanguageSamples() =>
[
    new Card("ar", "General", "خطوة الظل", "حركة", "ذاتي", "يختفي الصياد في الظلال. يحصل على +(x) حركة ويبقى مختفيًا لمدة دورتين.", "", "", "", "ar"),
    new Card("ja", "General", "影歩き", "移動", "自分", "ハンターは影に溶け込む。移動力+(x)を得て、2ターンの間、遭遇をスキップする。", "", "", "", "ja"),
];

string? ArgValue(string name)
{
    var i = Array.IndexOf(args, name);
    return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "global.json")))
    {
        dir = dir.Parent;
    }

    return dir?.FullName ?? throw new InvalidOperationException("Run from inside the Hammock repository.");
}

static string Slug(string s)
{
    var sb = new StringBuilder();
    foreach (var c in s.Trim())
    {
        sb.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : '-');
    }

    return sb.ToString().Trim('-');
}
