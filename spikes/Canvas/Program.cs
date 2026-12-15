using System.Diagnostics;
using Avalonia;
using Hammock.Spikes.TextLayout.Render;
using Hammock.Spikes.TextLayout.Text;

namespace Hammock.Spikes.Canvas;

// Phase 0 canvas spike. Usage:
//   HammockCanvasBenchmark [--render auto|software] [--cores N] [--label "name"] [--exit] [--out dir]
//                          [--cards 300] [--text a|b] [--duration-scale 1] [--csv file]
// Opens a window, pans and zooms 300 live card thumbnails on a fixed script, and writes a report.
internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        var options = BenchOptions.Parse(args);
        RunLog.Start(Path.Combine(options.ResultsDir, "last-run-log.txt"));
        RunLog.Write($"Starting: {string.Join(' ', args)}");
        AppDomain.CurrentDomain.UnhandledException += (_, e) => RunLog.Write($"CRASH: {e.ExceptionObject}");
        if (options.Cores > 0)
        {
            LimitProcessors(options.Cores);
        }

        var assets = Path.Combine(AppContext.BaseDirectory, "assets");
        var fonts = Fonts(Path.Combine(assets, "fonts"));
        var builder = AppBuilder.Configure(() => new BenchApp(options, fonts, assets))
            .UsePlatformDetect()
            .With(RouteA.FontOptions(fonts));
        if (options.GpuCacheMb > 0)
        {
            // Avalonia's default (28 MB) is far too small for a grid of thumbnails on a large screen:
            // images get evicted and re-uploaded to the graphics card every frame.
            builder = builder.With(new SkiaOptions { MaxGpuResourceSizeBytes = options.GpuCacheMb * 1024L * 1024 });
        }

        if (options.Render == RenderMode.Software)
        {
            builder = builder
                .With(new Win32PlatformOptions { RenderingMode = [Win32RenderingMode.Software] })
                .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] })
                .With(new AvaloniaNativePlatformOptions { RenderingMode = [AvaloniaNativeRenderingMode.Software] });
        }

        var code = builder.StartWithClassicDesktopLifetime(args);
        fonts.Dispose();
        RunLog.Write($"Exited with code {code}");
        return code;
    }

    internal static FontLibrary Fonts(string dir) => new(
        new Dictionary<Face, string>
        {
            [Face.Regular] = Path.Combine(dir, "SourceSerif4-Regular.ttf"),
            [Face.Bold] = Path.Combine(dir, "SourceSerif4-Bold.ttf"),
            [Face.Italic] = Path.Combine(dir, "SourceSerif4-Italic.ttf"),
            [Face.BoldItalic] = Path.Combine(dir, "SourceSerif4-BoldItalic.ttf"),
        },
        [Path.Combine(dir, "NotoNaskhArabic-Regular.ttf"), Path.Combine(dir, "NotoSerifJP-Regular.ttf")]);

    // Simulates a smaller machine: the whole app (UI, rendering, workers) may only use the first N
    // logical processors. Not available on macOS.
    private static void LimitProcessors(int cores)
    {
        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux())
        {
            var count = Math.Min(cores, Environment.ProcessorCount);
            Process.GetCurrentProcess().ProcessorAffinity = (nint)((1L << count) - 1);
        }
    }
}
