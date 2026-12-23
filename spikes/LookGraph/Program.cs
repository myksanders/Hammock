using System.Diagnostics;
using System.Globalization;
using System.Text;
using Hammock.Spikes.LookGraph;
using SkiaSharp;

// Phase 5 step 0: can per-card effect graphs keep up on the CPU? See spikes/README.md.
var repo = FindRepo();
var output = Path.Combine(repo, "spikes", "out", "look-graph");
Directory.CreateDirectory(output);
var cards = args.Contains("--quick") ? 60 : 300;
var report = new StringBuilder();
void Line(string text = "")
{
    Console.WriteLine(text);
    report.AppendLine(text);
}

using var look = new Look(Path.Combine(repo, "spikes", "assets", "fonts"));
var inv = CultureInfo.InvariantCulture;
string Ms(double ms) => ms.ToString("0.0", inv) + " ms";

Line("# Look graph spike (Phase 5, step 0)");
Line();
Line($"- Machine: {Environment.ProcessorCount} cores, {RuntimeInformationText()}");
Line($"- Look per card: drop shadow on the name (filter chain), bevel on the frame (lighting), wear from Perlin noise seeded per card, art through an SkSL gradient map fed by an offscreen image.");
Line($"- All drawing on the CPU (Skia raster), as thumbnails and print draw today.");
Line();

const float CanvasPpi = 290; // about 1000 px tall, a canvas zoomed to fit on a large display
const float ThumbPpi = 121; // 300 px wide: a 150 px thumbnail on a 2× display
foreach (var (engine, tag, title) in new[] { (Engine.Filters, "filters", "Built-in filters"), (Engine.Sksl, "sksl", "SkSL and a baked noise tile") })
{
look.Engine = engine;
// Warm up: SkSL compiles lazily, fonts load.
using (look.Render(0, 72)) { }

// ---- Canvas: one card at canvas size, a slider moving the shadow's blur ----
 // about 1000 px tall, a canvas zoomed to fit on a large display
var frames = new List<double>();
for (var i = 0; i < 60; i++)
{
    var watch = Stopwatch.StartNew();
    using var frame = look.Render(3, CanvasPpi, Parts.All, 0.5f + (i * 0.08f));
    frames.Add(watch.Elapsed.TotalMilliseconds);
}

using (var canvasFrame = look.Render(3, CanvasPpi)) { Save(canvasFrame, $"canvas-{tag}.png"); }
using (var plain = look.Render(3, CanvasPpi, Parts.Base)) { Save(plain, $"canvas-no-look-{tag}.png"); }
var plainFrames = new List<double>();
for (var i = 0; i < 30; i++)
{
    var watch = Stopwatch.StartNew();
    using var frame = look.Render(3, CanvasPpi, Parts.Base);
    plainFrames.Add(watch.Elapsed.TotalMilliseconds);
}

frames.Sort();
plainFrames.Sort();
Line($"## {title}: canvas (one card, 290 ppi ≈ 730 × 1000 px, redrawn as a slider moves)");
Line($"- With the look: median {Ms(frames[frames.Count / 2])}, slowest {Ms(frames[^1])}");
Line($"- Without: median {Ms(plainFrames[plainFrames.Count / 2])}");
Line($"- Budget for 60 frames a second: 16.7 ms.");
Line();

// ---- Where the time goes, at canvas size ----
Line($"## {title}: where the time goes (one card at 290 ppi, median of 9)");
foreach (var (name, part) in new[] { ("Card with no look (includes the noise-made art)", Parts.Base), ("+ drop shadow only", Parts.Shadow), ("+ bevel only", Parts.Bevel), ("+ wear only", Parts.Wear), ("+ SkSL gradient map only", Parts.GradientMap) })
{
    var times = new List<double>();
    for (var i = 0; i < 9; i++)
    {
        var watch = Stopwatch.StartNew();
        using var frame = look.Render(3, CanvasPpi, part);
        times.Add(watch.Elapsed.TotalMilliseconds);
    }

    times.Sort();
    Line($"- {name}: {Ms(times[4])}");
}

Line();

// ---- Gallery: thumbnails ----
 // 300 px wide: a 150 px thumbnail on a 2× display
var single = Stopwatch.StartNew();
for (var c = 0; c < cards; c++)
{
    using var t = look.Render(c, ThumbPpi);
}

single.Stop();
var parallel = Stopwatch.StartNew();
Parallel.For(0, cards, c =>
{
    using var t = look.Render(c, ThumbPpi);
});
parallel.Stop();
var plainGallery = Stopwatch.StartNew();
for (var c = 0; c < cards; c++)
{
    using var t = look.Render(c, ThumbPpi, Parts.Base);
}

plainGallery.Stop();
Line($"## {title}: gallery ({cards} cards at 121 ppi, 300 × 417 px)");
Line($"- One thread: {Ms(single.Elapsed.TotalMilliseconds)} ({Ms(single.Elapsed.TotalMilliseconds / cards)} a card)");
Line($"- All {Environment.ProcessorCount} cores: {Ms(parallel.Elapsed.TotalMilliseconds)}");
Line($"- Without the look, one thread: {Ms(plainGallery.Elapsed.TotalMilliseconds)}");
ContactSheet(Enumerable.Range(0, 12).ToList(), ThumbPpi, $"gallery-{tag}.png");
Line();

// ---- Print: 300 ppi ----
var printCards = Math.Min(cards, 30);
var before = Process.GetCurrentProcess().PeakWorkingSet64;
var print = Stopwatch.StartNew();
for (var c = 0; c < printCards; c++)
{
    using var p = look.Render(c, 300);
}

print.Stop();
using (var printed = look.Render(3, 300)) { Save(printed, $"print-300ppi-{tag}.png"); }
var parallelPrint = Stopwatch.StartNew();
Parallel.For(0, printCards, c =>
{
    using var p = look.Render(c, 300);
});
parallelPrint.Stop();
Process.GetCurrentProcess().Refresh();
var peak = Process.GetCurrentProcess().PeakWorkingSet64;
Line($"## {title}: print (300 ppi, 744 × 1040 px)");
Line($"- One thread: {Ms(print.Elapsed.TotalMilliseconds / printCards)} a card; {cards} cards ≈ {(print.Elapsed.TotalSeconds / printCards * cards).ToString("0.0", inv)} s");
Line($"- All cores: {cards} cards ≈ {(parallelPrint.Elapsed.TotalSeconds / printCards * cards).ToString("0.0", inv)} s");
Line($"- Peak memory of the whole run: {(peak / 1048576.0).ToString("0", inv)} MB (before print: {(before / 1048576.0).ToString("0", inv)} MB)");
Line();

// ---- Resolution independence: 300 ppi scaled down to 75 ppi, against drawn at 75 ppi ----
Line($"## {title}: resolution independence (300 ppi scaled to 75 ppi, compared with drawn at 75 ppi)");
Line("Mean and worst difference per channel, 0–255. Antialiasing and resampling alone give a few levels.");
Line();
Line("| Part | Mean | Worst | Pixels off by more than 24 |");
Line("|---|---|---|---|");
foreach (var (name, part) in new[] { ("Base card", Parts.Base), ("+ drop shadow", Parts.Shadow), ("+ bevel", Parts.Bevel), ("+ wear", Parts.Wear), ("+ SkSL gradient map", Parts.GradientMap), ("Everything", Parts.All) })
{
    using var high = look.Render(5, 300, part);
    using var low = look.Render(5, 75, part);
    var (mean, worst, off) = Compare(high, low, part == Parts.All ? $"resolution-diff-{tag}.png" : null);
    Line($"| {name} | {mean.ToString("0.00", inv)} | {worst} | {(off * 100).ToString("0.00", inv)}% |");
}

Line();

// ---- Repeatability ----
using (var a = look.Render(7, 100))
using (var b = look.Render(7, 100))
using (var other = look.Render(8, 100, Parts.Wear))
using (var same = look.Render(7, 100, Parts.Wear))
{
    var identical = Bytes(a).AsSpan().SequenceEqual(Bytes(b));
    var (meanSeed, _, _) = Compare(same, other, null, scaleDown: false);
    Line($"## {title}: repeatability");
    Line($"- The same card drawn twice is identical: {(identical ? "yes" : "NO")}");
    Line($"- Two cards' wear differs (mean difference {meanSeed.ToString("0.00", inv)}): {(meanSeed > 0.5 ? "yes" : "NO")}");
}


}

// ---- A per-layer cache: dragging the shadow's slider redraws only the name ----
look.Engine = Engine.Sksl;
using (var below = look.RenderBelowName(3, CanvasPpi))
{
    var cached = new List<double>();
    for (var i = 0; i < 60; i++)
    {
        var watch = Stopwatch.StartNew();
        using var frame = look.RenderFromCache(below, 3, CanvasPpi, 0.5f + (i * 0.08f));
        cached.Add(watch.Elapsed.TotalMilliseconds);
    }

    cached.Sort();
    Line("## With a per-layer cache (SkSL engine): the shadow's slider redraws only the name");
    Line($"- Canvas frame: median {Ms(cached[cached.Count / 2])}, slowest {Ms(cached[^1])}");
    Line();
}

File.WriteAllText(Path.Combine(output, "report.md"), report.ToString());
Console.WriteLine($"\nPictures and report in {output}");

void Save(SKImage image, string name)
{
    using var data = image.Encode(SKEncodedImageFormat.Png, 100);
    File.WriteAllBytes(Path.Combine(output, name), data.ToArray());
}

void ContactSheet(List<int> which, float ppi, string name)
{
    var images = which.Select(c => look.Render(c, ppi)).ToList();
    var w = images[0].Width;
    var h = images[0].Height;
    using var surface = SKSurface.Create(new SKImageInfo((w + 10) * 6 + 10, (h + 10) * 2 + 10));
    surface.Canvas.Clear(new SKColor(40, 40, 44));
    for (var i = 0; i < images.Count; i++)
    {
        surface.Canvas.DrawImage(images[i], 10 + (i % 6 * (w + 10)), 10 + (i / 6 * (h + 10)));
        images[i].Dispose();
    }

    using var sheet = surface.Snapshot();
    Save(sheet, name);
}

(double Mean, int Worst, double Off) Compare(SKImage high, SKImage low, string? diffName, bool scaleDown = true)
{
    // Scaled exactly by the ratio of resolutions (not to the rounded-up pixel size), read back in one known order.
    using var surface = SKSurface.Create(new SKImageInfo(low.Width, low.Height, SKColorType.Rgba8888, SKAlphaType.Premul));
    surface.Canvas.Clear(SKColors.White);
    if (scaleDown)
    {
        surface.Canvas.Scale(75f / 300f);
        surface.Canvas.DrawImage(high, 0, 0, new SKSamplingOptions(SKCubicResampler.Mitchell));
    }
    else
    {
        surface.Canvas.DrawImage(high, 0, 0);
    }

    using var scaled = surface.Snapshot();
    var p = Bytes(scaled);
    var q = Bytes(low);
    long sum = 0;
    var worst = 0;
    var off = 0;
    var diff = diffName is null ? null : new SKBitmap(low.Width, low.Height);
    for (var i = 0; i < Math.Min(p.Length, q.Length); i += 4)
    {
        var d = Math.Max(Math.Abs(p[i] - q[i]), Math.Max(Math.Abs(p[i + 1] - q[i + 1]), Math.Abs(p[i + 2] - q[i + 2])));
        sum += Math.Abs(p[i] - q[i]) + Math.Abs(p[i + 1] - q[i + 1]) + Math.Abs(p[i + 2] - q[i + 2]);
        worst = Math.Max(worst, d);
        if (d > 24)
        {
            off++;
        }

        diff?.SetPixel(i / 4 % low.Width, i / 4 / low.Width, new SKColor((byte)Math.Min(255, d * 4), (byte)Math.Min(255, d * 4), (byte)Math.Min(255, d * 4)));
    }

    if (diff is not null)
    {
        using var image = SKImage.FromBitmap(diff);
        Save(image, diffName!);
        diff.Dispose();
    }

    var count = Math.Min(p.Length, q.Length) / 4;
    return (sum / (3.0 * count), worst, off / (double)count);
}

static byte[] Bytes(SKImage image)
{
    var info = new SKImageInfo(image.Width, image.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
    var bytes = new byte[info.BytesSize];
    unsafe
    {
        fixed (byte* p = bytes)
        {
            if (!image.ReadPixels(info, (IntPtr)p, info.RowBytes, 0, 0))
            {
                throw new InvalidOperationException("Couldn't read the pixels.");
            }
        }
    }

    return bytes;
}

static string RuntimeInformationText() =>
    $"{System.Runtime.InteropServices.RuntimeInformation.OSDescription.Trim()}, {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}";

static string FindRepo()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Hammock.slnx")))
    {
        dir = dir.Parent;
    }

    return dir?.FullName ?? Directory.GetCurrentDirectory();
}
