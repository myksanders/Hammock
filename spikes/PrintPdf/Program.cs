using System.Text;
using Hammock.Spikes.PrintPdf.Color;
using Hammock.Spikes.PrintPdf.Pdf;
using Hammock.Spikes.TextLayout.Cards;
using Hammock.Spikes.TextLayout.Render;
using Hammock.Spikes.TextLayout.Text;
using SkiaSharp;

// Phase 0 print spike. Usage: dotnet run -- [--csv path] [--profile file.icc] [--condition FOGRA39]
// Writes spikes/out/print/: cards-print.pdf (PDF/X-4), single-card.pdf, proof-comparison.png.

var repo = FindRepoRoot();
var assets = Path.Combine(AppContext.BaseDirectory, "assets");
var privateDir = Path.Combine(repo, "private");
var csv = Arg("--csv") ?? (Directory.Exists(privateDir) ? Directory.GetFiles(privateDir, "*.csv").FirstOrDefault() : null)
    ?? Path.Combine(assets, "sample-cards.csv");
var profile = Arg("--profile") ?? "/usr/share/color/icc/colord/FOGRA39L_coated.icc";
var condition = Arg("--condition") ?? "FOGRA39";
var outDir = Path.Combine(repo, "spikes", "out", "print");
Directory.CreateDirectory(outDir);

var all = CardCsv.Load(csv);
// A spread of real cards: keyword + placeholders, symbols, a cross-reference, long flavour text.
int[] pickRows = [1, 4, 20, 24, 45, 64, 68, 87, 95];
var picks = pickRows.Where(i => i < all.Count).Select(i => all[i]).ToList();
if (picks.Count == 0)
{
    picks = all.Take(9).ToList();
}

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
using var symbolPictures = new SymbolLibrary(Path.Combine(assets, "symbols"));
using var symbolVectors = new SymbolVectors(Path.Combine(assets, "symbols"));
using var color = new ColorManager(profile, condition);
var route = new RouteA(fonts);
var context = new RuleContext
{
    CardNames = all.Select(c => c.Name).ToList(),
    Keywords = ["Concealment", "Overkill", "Scout"],
    SymbolTokens = new Dictionary<string, string> { ["ATK"] = "atk", ["REP"] = "rep", ["DMG"] = "dmg" },
    KnownSymbols = symbolPictures.Ids,
};

var art = new Dictionary<string, SKImage>();
SKImage ArtFor(Card card)
{
    if (!art.TryGetValue(card.Deck, out var image))
    {
        image = StandInArt.Create(card.Deck.GetHashCode(StringComparison.Ordinal));
        art[card.Deck] = image;
    }

    return image;
}

var options = new CardRenderOptions { BleedMm = 3, Art = ArtFor, Finishes = true };
var rendered = picks.Select(c => (Name: c.Name.Trim(), List: CardTemplate.Render(c, route, context, TextRulePipeline.Default, options).List)).ToList();

var settings = new PrintSettings();
new PrintPdfWriter(color, symbolVectors, settings).Write(Path.Combine(outDir, "cards-print.pdf"), "Hammock print spike", rendered);
new PrintPdfWriter(color, symbolVectors, settings).Write(Path.Combine(outDir, "single-card.pdf"), "Hammock print spike — single card", [rendered[0]]);
WriteProofComparison(Path.Combine(outDir, "proof-comparison.png"), picks[0]);
Console.WriteLine($"Wrote {rendered.Count} print-ready cards ({condition}) to {outDir}");
return 0;

// Left: plain RGB screen preview. Right: soft proof — what the press will actually print.
void WriteProofComparison(string path, Card card)
{
    var screen = CardTemplate.Render(card, route, context, TextRulePipeline.Default, options with { Finishes = true }).List;
    var proofArt = new Dictionary<SKImage, SKImage>();
    var proof = CardTemplate.Render(card, route, context, TextRulePipeline.Default,
        options with { Art = c => { var a = ArtFor(c); return proofArt.TryGetValue(a, out var p) ? p : proofArt[a] = color.ProofImage(a); } }).List;

    const float scale = 300 / 72f;
    var bleed = options.BleedMm * CardTemplate.MmToPt;
    var cell = new SKSize((screen.Size.Width + 2 * bleed) * scale, (screen.Size.Height + 2 * bleed) * scale);
    const int gap = 60;
    using var bitmap = new SKBitmap((int)(cell.Width * 2 + gap * 3), (int)(cell.Height + gap * 2));
    using var canvas = new SKCanvas(bitmap);
    canvas.Clear(new SKColor(0x30, 0x30, 0x30));
    foreach (var (list, i, inks) in new[] { (screen, 0, (IInkConverter)NaiveInkConverter.Instance), (proof, 1, color) })
    {
        canvas.Save();
        canvas.Translate(gap + i * (cell.Width + gap), gap);
        canvas.Scale(scale);
        canvas.Translate(bleed, bleed);
        SkiaRenderer.Draw(canvas, list, symbolPictures, inks);
        using var trim = new SKPaint { Style = SKPaintStyle.Stroke, Color = SKColors.Cyan, StrokeWidth = 0.4f, IsAntialias = true };
        canvas.DrawRect(0, 0, list.Size.Width, list.Size.Height, trim);
        canvas.Restore();
    }

    using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(path, data.ToArray());
}

string? Arg(string name)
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

/// <summary>
/// Generated stand-in artwork, 53 × 35 mm at 300 dpi, with deliberately extreme sRGB colours
/// (electric blue, neon green, hot orange) that a CMYK press cannot reproduce — to exercise gamut mapping.
/// </summary>
internal static class StandInArt
{
    public static SKImage Create(int seed)
    {
        const int width = 626, height = 413;
        var hueShift = Math.Abs(seed % 360);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
        var canvas = surface.Canvas;
        using var sky = new SKPaint
        {
            Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, height),
                [SKColor.FromHsv(hueShift, 100, 100), new SKColor(0, 80, 255), new SKColor(0, 255, 120)], [0, 0.55f, 1], SKShaderTileMode.Clamp),
        };
        canvas.DrawRect(0, 0, width, height, sky);
        using var sun = new SKPaint { IsAntialias = true, Shader = SKShader.CreateRadialGradient(new SKPoint(width * 0.72f, height * 0.35f), 90, [new SKColor(255, 140, 0), new SKColor(255, 0, 90, 0)], SKShaderTileMode.Clamp) };
        canvas.DrawCircle(width * 0.72f, height * 0.35f, 90, sun);
        using var ground = new SKPaint { IsAntialias = true, Color = new SKColor(20, 18, 40) };
        using var hills = new SKPath();
        hills.MoveTo(0, height * 0.8f);
        for (var x = 0; x <= width; x += 40)
        {
            hills.LineTo(x, height * (0.7f + 0.08f * MathF.Sin(x / 55f + seed % 97)));
        }

        hills.LineTo(width, height);
        hills.LineTo(0, height);
        hills.Close();
        canvas.DrawPath(hills, ground);
        return surface.Snapshot();
    }
}
