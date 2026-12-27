using Hammock.App.ViewModels;
using Hammock.Model;
using Hammock.Rendering;

namespace Hammock.App.Drawing;

/// <summary>How a set is exported: where, at what resolution, with or without bleed, and each card's file name.</summary>
internal sealed record ExportOptions(string Folder, double Dpi, bool WithBleed, bool Backs = false)
{
    /// <summary>Whether foil, gloss and height show as they do on screen (ADR 0062), for a picture to show rather than to print.</summary>
    public bool ShowsFinishes { get; init; }
}

/// <summary>Writes cards as PNG files at print resolution (step 9).</summary>
internal static class SetExporter
{
    public static Task<ExportResult> ExportAsync(
        ProjectViewModel project, IReadOnlyList<Card> cards, IReadOnlyList<string> names, ExportOptions options,
        IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(options);
        Directory.CreateDirectory(options.Folder);
        var finishes = options.ShowsFinishes ? FinishView.All : FinishView.InkOnly;
        return CardBatch.RunAsync(project, cards, options.Dpi, options.Backs, (i, sides) =>
        {
            foreach (var side in sides)
            {
                // The back lies beside the front, as "<name> back".
                var path = Path.Combine(options.Folder, side.IsBack ? BackName(names[i]) : names[i]);
                side.Draw(finishes, sources =>
                {
                    using var rendered = SkiaRenderer.Render(side.Drawing, options.Dpi, options.WithBleed, sources);
                    File.WriteAllBytes(path, PngFiles.Encode(rendered, options.Dpi));
                });
            }
        }, progress, cancel);
    }

    /// <summary>A card back's file name: the front's, with " back" before the extension ("Goblin.png", "Goblin back.png").</summary>
    public static string BackName(string front) =>
        Path.GetFileNameWithoutExtension(front) + " back" + Path.GetExtension(front);
}
