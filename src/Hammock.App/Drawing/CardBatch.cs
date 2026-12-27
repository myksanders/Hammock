using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Imaging;
using Hammock.Model;
using Hammock.Model.Units;
using Hammock.Rendering;

namespace Hammock.App.Drawing;

/// <summary>
/// What an export did: how many cards it wrote, the cards it couldn't draw (their set has no template), and the cards
/// drawn with a placeholder where a picture or art couldn't be read, so nothing is silently blank.
/// </summary>
internal sealed record ExportResult(int Written, IReadOnlyList<Card> NoTemplate, IReadOnlyList<Card> MissingPictures, IReadOnlyList<Card> FontsMissing, IReadOnlyList<Card> UnknownSymbols);

/// <summary>
/// Goes through cards one at a time for an export: each card is evaluated and its text laid out on the UI
/// thread; its pictures and art are read at the size the resolution needs and it is drawn and written in the
/// background, so a set of hundreds of large cards doesn't hold all of them in memory. Frame graphics the cards share are read once.
/// </summary>
internal static class CardBatch
{
    /// <summary>The longest side a picture is read at, so a huge file at a high resolution can't run out of memory.</summary>
    private const int LargestSide = 16384;

    /// <summary>One side of a card, laid out and ready to draw.</summary>
    internal sealed class Side
    {
        private readonly Shared _shared;
        private readonly IReadOnlyList<Typesetting.SetFrame> _frames;
        private readonly List<(PlacedPicture Placed, string? Path, bool InText)> _pictures;
        private readonly List<(PlacedArt Placed, string? Path, bool Linked)> _arts;

        public Side(ProjectViewModel project, Card card, DisplayList drawing, bool isBack, Shared shared)
        {
            (Drawing, IsBack, _shared) = (drawing, isBack, shared);
            _frames = project.Typesetter.Layout(drawing);
            _pictures = [.. drawing.Pictures().Select(p => (p, project.Session.Assets.PathOf(p.Picture.Asset), false)),
                .. drawing.SymbolPictures().Select(p => (p, project.Session.Assets.PathOf(p.Picture.Asset), true))];
            var location = project.LocateArt(card);
            _arts = [.. drawing.Arts().Select(a => (a, location.Path, location.HasLink))];
        }

        public DisplayList Drawing { get; }

        public bool IsBack { get; }

        public bool FontMissing => _frames.Any(f => f.Set.FontMissing);

        public bool HasUnknownSymbols => _frames.Any(f => f.Set.HasUnknownSymbols);

        /// <summary>Whether a picture or the art couldn't be read the last time it was drawn, and shows as a placeholder.</summary>
        public bool IsIncomplete { get; private set; }

        /// <summary>Reads the side's pictures and has it drawn from them, in the background; its art is let go afterwards.</summary>
        public void Draw(FinishView finishes, Action<CardSources> draw)
        {
            IsIncomplete = false;
            var found = new Dictionary<string, SourceImage>(StringComparer.Ordinal);
            var missingPictures = new List<PlacedPicture>();
            foreach (var (placed, file, inText) in _pictures)
            {
                if (_shared.Picture(placed.Picture.Asset, file, Pixels(placed.Placement, placed.Picture.Width, placed.Picture.Height, _shared.Dpi)) is { } picture)
                {
                    found[placed.Picture.Asset] = picture;
                    continue;
                }

                // A symbol's picture shows as a placeholder in its line; a picture layer is marked as well.
                if (!inText)
                {
                    missingPictures.Add(placed);
                }

                IsIncomplete = true;
            }

            var art = new Dictionary<CardId, SourceImage>();
            var missingArt = new List<PlacedArt>();
            try
            {
                foreach (var (placed, file, linked) in _arts)
                {
                    if (art.ContainsKey(placed.Art.Card))
                    {
                        continue;
                    }

                    if (Read(file, Pixels(placed.Placement, placed.Art.Width, placed.Art.Height, _shared.Dpi)) is { } image)
                    {
                        art[placed.Art.Card] = image;
                    }
                    else if (linked)
                    {
                        // Linked to art that isn't there or can't be read: marked, as on screen. A card with nothing
                        // linked shows the plain placeholder.
                        missingArt.Add(placed);
                        IsIncomplete = true;
                    }
                }

                draw(new CardSources(_frames, found, missingPictures, art, missingArt) { Finishes = finishes });
            }
            finally
            {
                foreach (var image in art.Values)
                {
                    image.Image.Dispose();
                }
            }
        }
    }

    /// <summary>The pictures cards share, read once, and again only when a card needs one larger than it was read.</summary>
    internal sealed class Shared(double dpi) : IDisposable
    {
        private readonly Dictionary<string, (SourceImage? Image, int Side)> _read = new(StringComparer.Ordinal);

        public double Dpi => dpi;

        public SourceImage? Picture(string asset, string? file, int side)
        {
            if (_read.TryGetValue(asset, out var known) && known.Side >= side)
            {
                return known.Image;
            }

            var read = Read(file, side);
            if (read is null)
            {
                read = known.Image;
            }
            else
            {
                known.Image?.Image.Dispose();
            }

            _read[asset] = (read, side);
            return read;
        }

        public void Dispose()
        {
            foreach (var (image, _) in _read.Values)
            {
                image?.Image.Dispose();
            }
        }
    }

    /// <summary>
    /// Has <paramref name="write"/> draw and write each of <paramref name="cards"/>, given its place in the list, its front and, with
    /// <paramref name="backs"/>, its back if it has one (decision X). It is called in the background, never twice at once.
    /// </summary>
    public static async Task<ExportResult> RunAsync(
        ProjectViewModel project, IReadOnlyList<Card> cards, double dpi, bool backs, Action<int, IReadOnlyList<Side>> write,
        IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(write);
        using var shared = new Shared(dpi);
        var (noTemplate, missing, fonts, unknown, written) = (new List<Card>(), new List<Card>(), new List<Card>(), new List<Card>(), 0);
        for (var i = 0; i < cards.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var card = cards[i];
            var front = CardEvaluator.Evaluate(project.Document.Current, card, ProjectViewModel.ArtNames);
            if (front is null)
            {
                noTemplate.Add(card);
                progress?.Report(i + 1);
                continue;
            }

            List<Side> sides = [new Side(project, card, front, isBack: false, shared)];
            if (backs && CardEvaluator.EvaluateBack(project.Document.Current, card, ProjectViewModel.ArtNames) is { } back)
            {
                sides.Add(new Side(project, card, back, isBack: true, shared));
            }

            var place = i;
            await Task.Run(() => write(place, sides), cancel);
            written++;
            if (sides.Any(s => s.FontMissing))
            {
                fonts.Add(card);
            }

            if (sides.Any(s => s.HasUnknownSymbols))
            {
                unknown.Add(card);
            }

            if (sides.Any(s => s.IsIncomplete))
            {
                missing.Add(card);
            }

            progress?.Report(i + 1);
        }

        return new ExportResult(written, noTemplate, missing, fonts, unknown);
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
