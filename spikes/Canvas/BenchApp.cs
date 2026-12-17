using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using Hammock.Spikes.TextLayout.Cards;
using Hammock.Spikes.TextLayout.Render;
using Hammock.Spikes.TextLayout.Text;
using SkiaSharp;

namespace Hammock.Spikes.Canvas;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Disposed when the desktop lifetime exits; an Application is never disposed.")]
public sealed class BenchApp(BenchOptions options, FontLibrary fonts, string assets) : Application
{
    private SymbolLibrary? _symbols;
    private ThumbnailCache? _cache;
    private readonly List<SKImage> _art = [];

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime desktop)
        {
            throw new InvalidOperationException("The benchmark is a desktop app.");
        }

        _symbols = new SymbolLibrary(Path.Combine(assets, "symbols"));
        var cards = LoadCards();
        var context = new RuleContext
        {
            CardNames = cards.Select(c => c.Name).ToList(),
            Keywords = ["Concealment", "Overkill", "Scout"],
            SymbolTokens = new Dictionary<string, string> { ["ATK"] = "atk", ["REP"] = "rep", ["DMG"] = "dmg", ["Shield"] = "shield" },
            KnownSymbols = _symbols.Ids,
        };
        for (var i = 0; i < 24; i++)
        {
            _art.Add(StandInArt(i));
        }

        var cores = options.Cores > 0 ? Math.Min(options.Cores, Environment.ProcessorCount) : Environment.ProcessorCount;
        var workers = Math.Clamp(cores / 2, 1, 6); // leave room for the UI and render threads
        Func<ITextLayoutRoute> route = options.Text == "b" ? () => new RouteB(fonts) : () => new RouteA(fonts);
        _ = route(); // set up Route A's fonts on the UI thread before the workers start
        _cache = new ThumbnailCache(cards, _symbols, route, context, c => _art[Math.Abs(c.Number.GetHashCode(StringComparison.Ordinal)) % _art.Count], workers, 768L * 1024 * 1024);

        RunLog.Write($"Thumbnail workers started: {workers}");
        var window = new BenchWindow(options, _cache);
        desktop.MainWindow = window;
        desktop.Exit += (_, e) =>
        {
            e.ApplicationExitCode = window.ExitCode;
            RunLog.Write("Shutting down: stopping thumbnail workers");
            _cache.Dispose();
            _symbols.Dispose();
            _art.ForEach(a => a.Dispose());
            RunLog.Write("Shut down cleanly");
        };
        base.OnFrameworkInitializationCompleted();
    }

    // The sample set (or a CSV given with --csv), repeated with numbered names up to the card count.
    private List<Card> LoadCards()
    {
        var source = CardCsv.Load(options.Csv ?? Path.Combine(assets, "sample-cards.csv"));
        return Enumerable.Range(0, options.Cards)
            .Select(i => source[i % source.Count] with { Number = (i + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), Name = i < source.Count ? source[i].Name : $"{source[i % source.Count].Name} {i / source.Count + 1}" })
            .ToList();
    }

    // Procedural "art" so the thumbnails include images, as real cards do.
    private static SKImage StandInArt(int seed)
    {
        var info = new SKImageInfo(626, 413);
        using var surface = SKSurface.Create(info);
        var canvas = surface.Canvas;
        var hue = seed * 360f / 24;
        using (var sky = new SKPaint())
        {
            sky.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, info.Height),
                [SKColor.FromHsl(hue, 60, 70), SKColor.FromHsl((hue + 40) % 360, 50, 35)], SKShaderTileMode.Clamp);
            canvas.DrawRect(info.Rect, sky);
        }

        var rng = new Random(seed);
        using var shape = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 12; i++)
        {
            shape.Color = SKColor.FromHsl((hue + rng.Next(-60, 60) + 360) % 360, 40, rng.Next(15, 60), (byte)rng.Next(120, 230));
            canvas.DrawCircle(rng.Next(info.Width), rng.Next(info.Height / 3, info.Height), rng.Next(40, 160), shape);
        }

        return surface.Snapshot();
    }
}
