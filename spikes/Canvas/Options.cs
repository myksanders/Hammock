using System.Globalization;

namespace Hammock.Spikes.Canvas;

public enum RenderMode
{
    /// <summary>Whatever the platform prefers: the graphics card on Windows and macOS.</summary>
    Auto,

    /// <summary>No graphics card at all: Skia draws with the processor only.</summary>
    Software,
}

/// <summary>Command-line options. Every run's report repeats them, so results are self-describing.</summary>
public sealed record BenchOptions
{
    public RenderMode Render { get; init; } = RenderMode.Auto;

    /// <summary>Limit the app to this many logical processors (0 = all). Simulates a smaller machine.</summary>
    public int Cores { get; init; }

    public int Cards { get; init; } = 300;

    /// <summary>Text route used to lay out thumbnails: "a" (chosen, ADR 0003) or "b".</summary>
    public string Text { get; init; } = "a";

    /// <summary>Multiplies every phase's duration; CI uses a shorter run.</summary>
    public double Speed { get; init; } = 1;

    /// <summary>Close the window when done (for CI). Otherwise results stay on screen.</summary>
    public bool Exit { get; init; }

    /// <summary>A name for this run, e.g. "integrated graphics", shown in the report and file name.</summary>
    public string Label { get; init; } = "";

    public string? OutDir { get; init; }

    /// <summary>Where reports go: --out, or a "results" folder next to the app.</summary>
    public string ResultsDir => OutDir ?? Path.Combine(AppContext.BaseDirectory, "results");

    public string? Csv { get; init; }

    /// <summary>Graphics-card memory Skia may keep for images, in MB. 0 = Avalonia's default (28 MB).</summary>
    public int GpuCacheMb { get; init; } = 512;

    /// <summary>Window size in screen pixels, e.g. 1920x1080 (a laptop screen). Null = maximised.</summary>
    public (int Width, int Height)? Window { get; init; }

    public static BenchOptions Parse(string[] args)
    {
        string? Arg(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        var inv = CultureInfo.InvariantCulture;
        return new BenchOptions
        {
            Render = Arg("--render")?.ToUpperInvariant() switch
            {
                null or "AUTO" or "GPU" => RenderMode.Auto,
                "SOFTWARE" or "CPU" => RenderMode.Software,
                var other => throw new ArgumentException($"Unknown --render {other}; use auto or software."),
            },
            Cores = int.Parse(Arg("--cores") ?? "0", inv),
            Cards = int.Parse(Arg("--cards") ?? "300", inv),
            Text = Arg("--text") ?? "a",
            Speed = double.Parse(Arg("--duration-scale") ?? "1", inv),
            Exit = args.Contains("--exit"),
            Label = Arg("--label") ?? "",
            OutDir = Arg("--out"),
            Csv = Arg("--csv"),
            GpuCacheMb = int.Parse(Arg("--gpu-cache-mb") ?? "512", inv),
            Window = Arg("--window") is { } w && w.Split('x') is [var ww, var hh] ? (int.Parse(ww, inv), int.Parse(hh, inv)) : null,
        };
    }
}
