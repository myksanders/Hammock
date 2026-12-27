using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Imaging;
using Hammock.Model;
using Hammock.Model.Units;
using Hammock.Rendering;

namespace Hammock.App.Drawing;

/// <summary>How a set is exported: where, at what resolution, with or without bleed, and each card's file name.</summary>
internal sealed record ExportOptions(string Folder, double Dpi, bool WithBleed, bool Backs = false)
{
    /// <summary>Whether foil, gloss and height show as they do on screen (ADR 0062), for a picture to show rather than to print.</summary>
    public bool ShowsFinishes { get; init; }
}

/// <summary>
/// What an export did: how many files it wrote, the cards it couldn't draw (their set has no template), and the cards
/// drawn with a placeholder where a picture or art couldn't be read, so nothing is silently blank.
/// </summary>
internal sealed record ExportResult(int Written, IReadOnlyList<Card> NoTemplate, IReadOnlyList<Card> MissingPictures, IReadOnlyList<Card> FontsMissing, IReadOnlyList<Card> UnknownSymbols);

/// <summary>
/// Writes cards as PNG files at print resolution (step 9). Each card is evaluated and its text laid out on the UI
/// thread; its pictures and art are read at the size the resolution needs and it is drawn and written in the
/// background, one card at a time, so a set of hundreds of large cards doesn't hold all of them in memory. Frame
/// graphics the cards share are read once.
/// </summary>
internal static class SetExporter
{
    /// <summary>The longest side a picture is read at, so a huge file at a high resolution can't run out of memory.</summary>
    private const int LargestSide = 16384;

    public static async Task<ExportResult> ExportAsync(
        ProjectViewModel project, IReadOnlyList<Card> cards, IReadOnlyList<string> names, ExportOptions options,
        IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(options);
        Directory.CreateDirectory(options.Folder);
        var assets = new Dictionary<string, (SourceImage? Image, int Side)>(StringComparer.Ordinal);
        var noTemplate = new List<Card>();
        var missing = new List<Card>();
        var fonts = new List<Card>();
        var unknown = new List<Card>();
        var written = 0;
        try
        {
            for (var i = 0; i < cards.Count; i++)
            {
                cancel.ThrowIfCancellationRequested();
                var card = cards[i];
                var drawing = CardEvaluator.Evaluate(project.Document.Current, card, ProjectViewModel.ArtNames);
                if (drawing is null)
                {
                    noTemplate.Add(card);
                    progress?.Report(i + 1);
                    continue;
                }

                // The front, then the back when asked for and the card has one (decision X), beside it as "<name> back".
                var back = options.Backs ? CardEvaluator.EvaluateBack(project.Document.Current, card, ProjectViewModel.ArtNames) : null;
                var sides = back is null
                    ? [(drawing, names[i])]
                    : new[] { (drawing, names[i]), (back, BackName(names[i])) };
                var (fontMissing, unknownSymbols, incomplete) = (false, false, false);
                foreach (var (side, name) in sides)
                {
                    var frames = project.Typesetter.Layout(side);
                    fontMissing |= frames.Any(f => f.Set.FontMissing);
                    unknownSymbols |= frames.Any(f => f.Set.HasUnknownSymbols);
                    var pictures = side.Pictures().Select(p => (p, project.Session.Assets.PathOf(p.Picture.Asset), false))
                        .Concat(side.SymbolPictures().Select(p => (p, project.Session.Assets.PathOf(p.Picture.Asset), true))).ToList();
                    var location = project.LocateArt(card);
                    var art = side.Arts().Select(a => (a, location.Path, location.HasLink)).ToList();
                    var path = Path.Combine(options.Folder, name);
                    incomplete |= await Task.Run(() => Write(side, frames, pictures, art, assets, options, path), cancel);
                }

                written++;

                if (fontMissing)
                {
                    fonts.Add(card);
                }

                if (unknownSymbols)
                {
                    unknown.Add(card);
                }

                if (incomplete)
                {
                    missing.Add(card);
                }

                progress?.Report(i + 1);
            }
        }
        finally
        {
            foreach (var (image, _) in assets.Values)
            {
                image?.Image.Dispose();
            }
        }

        return new ExportResult(written, noTemplate, missing, fonts, unknown);
    }

    /// <summary>A card back's file name: the front's, with " back" before the extension ("Goblin.png", "Goblin back.png").</summary>
    public static string BackName(string front) =>
        Path.GetFileNameWithoutExtension(front) + " back" + Path.GetExtension(front);

    // Draws one card and writes it; true when a picture or the art couldn't be read and shows as a placeholder.
    private static bool Write(
        DisplayList drawing, IReadOnlyList<Typesetting.SetFrame> frames, List<(PlacedPicture Placed, string? Path, bool InText)> pictures,
        List<(PlacedArt Placed, string? Path, bool Linked)> arts, Dictionary<string, (SourceImage? Image, int Side)> assets, ExportOptions options, string path)
    {
        var incomplete = false;
        var found = new Dictionary<string, SourceImage>(StringComparer.Ordinal);
        var missingPictures = new List<PlacedPicture>();
        foreach (var (placed, file, inText) in pictures)
        {
            var side = Pixels(placed.Placement, placed.Picture.Width, placed.Picture.Height, options.Dpi);
            var key = placed.Picture.Asset;
            // Read once for every card, and again only when a card needs it larger than it was read.
            if (!assets.TryGetValue(key, out var known) || known.Side < side)
            {
                var image = known.Image;
                var read = Read(file, side);
                if (image is not null)
                {
                    if (read is null)
                    {
                        read = image;
                    }
                    else
                    {
                        image.Image.Dispose();
                    }
                }

                assets[key] = known = (read, side);
            }

            if (known.Image is not { } picture)
            {
                // A symbol's picture shows as a placeholder in its line; a picture layer is marked as well.
                if (!inText)
                {
                    missingPictures.Add(placed);
                }

                incomplete = true;
            }
            else
            {
                found[key] = picture;
            }
        }

        var art = new Dictionary<CardId, SourceImage>();
        var missingArt = new List<PlacedArt>();
        try
        {
            foreach (var (placed, file, linked) in arts)
            {
                if (art.ContainsKey(placed.Art.Card))
                {
                    continue;
                }

                if (Read(file, Pixels(placed.Placement, placed.Art.Width, placed.Art.Height, options.Dpi)) is { } image)
                {
                    art[placed.Art.Card] = image;
                }
                else if (linked)
                {
                    // Linked to art that isn't there or can't be read: marked, as on screen. A card with nothing
                    // linked shows the plain placeholder.
                    missingArt.Add(placed);
                    incomplete = true;
                }
            }

            var sources = new CardSources(frames, found, missingPictures, art, missingArt) { Finishes = options.ShowsFinishes ? FinishView.All : FinishView.InkOnly };
            using var rendered = SkiaRenderer.Render(drawing, options.Dpi, options.WithBleed, sources);
            File.WriteAllBytes(path, PngFiles.Encode(rendered, options.Dpi));
        }
        finally
        {
            foreach (var image in art.Values)
            {
                image.Image.Dispose();
            }
        }

        return incomplete;
    }

    internal static SourceImage? Read(string? file, int side)
    {
        if (file is null || !File.Exists(file))
        {
            return null;
        }

        try
        {
            return PictureFiles.Read(file, side);
        }
        catch (UnreadablePictureException)
        {
            return null;
        }
    }

    // The pixels a box needs on its longer side at the export's resolution.
    internal static int Pixels(Affine placement, Length width, Length height, double dpi)
    {
        var scale = Math.Sqrt(Math.Abs(placement.Determinant));
        var longer = Math.Max(width.Inches, height.Inches) * scale;
        return (int)Math.Clamp(Math.Ceiling(longer * dpi), 1, LargestSide);
    }
}
