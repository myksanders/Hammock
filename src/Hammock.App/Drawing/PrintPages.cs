using Hammock.App.Typesetting;
using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Printing;
using Hammock.Print.Imposition;
using Hammock.Rendering;

namespace Hammock.App.Drawing;

/// <summary>
/// A print setup applied to the project (step 5): the cards it prints, evaluated once, laid out on sheets, and the
/// pictures each sheet needs. Print Setup's preview and the PDF export both draw from it, so they show the same thing.
/// Belongs to the UI thread, like the typesetter it lays text out with.
/// </summary>
internal sealed class PrintPages : IDisposable
{
    private readonly ProjectViewModel _project;
    private readonly List<Card> _cards = [];
    private readonly List<(DisplayList Front, DisplayList? Back)> _drawings = [];
    private readonly List<(TemplateId Front, TemplateId? Back)> _templates = [];
    private readonly Dictionary<DisplayList, IReadOnlyList<SetFrame>> _frames = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, (SourceImage? Image, int Side)> _pictures = new(StringComparer.Ordinal);

    // Sheets being drawn on other threads: a picture one of them may be drawing is freed only once they are all done.
    private readonly List<SourceImage> _replaced = [];
    private int _lent;
    private bool _disposed;

    public PrintPages(ProjectViewModel project, PrintSetup setup)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(setup);
        _project = project;
        Setup = setup;
        var current = project.Document.Current;
        var evaluated = new Dictionary<CardId, (DisplayList Front, DisplayList? Back)?>();
        var noTemplate = new List<Card>();
        foreach (var card in PrintJob.Cards(current, setup))
        {
            if (!evaluated.TryGetValue(card.Id, out var drawing))
            {
                drawing = CardEvaluator.Evaluate(current, card, ProjectViewModel.ArtNames) is { } front
                    ? (front, CardEvaluator.EvaluateBack(current, card, ProjectViewModel.ArtNames))
                    : null;
                evaluated[card.Id] = drawing;
                if (drawing is null)
                {
                    noTemplate.Add(card);
                }
            }

            if (drawing is { } d)
            {
                _cards.Add(card);
                _drawings.Add(d);
                var front = current.FindSet(card.Set)!.TemplateFor(card)!.Value;
                _templates.Add((front, current.FindTemplate(front)?.Back));
            }
        }

        NoTemplate = noTemplate;
        Imposed = Imposer.Impose(setup, [.. _drawings.Select((d, i) => ImposedCard.Of(d.Front, d.Back, current.FindSet(_cards[i].Set)!.CardSize))]);
    }

    public PrintSetup Setup { get; }

    /// <summary>The sheets, fronts and backs in printing order.</summary>
    public Imposed Imposed { get; }

    /// <summary>How many cards print (copies counted), leaving out those without a template.</summary>
    public int CardCount => _cards.Count;

    /// <summary>Cards the setup asks for that can't be drawn: their set has no template.</summary>
    public IReadOnlyList<Card> NoTemplate { get; }

    /// <summary>How many sheets of fronts there are (each may have a sheet of backs after it).</summary>
    public int FrontSheets => Imposed.Sheets.Count(s => s.Side == SheetSide.Front);

    /// <summary>The job's <paramref name="index"/>th card as <paramref name="side"/> of the paper shows it.</summary>
    public DisplayList? Drawing(int index, SheetSide side) => side == SheetSide.Front ? _drawings[index].Front : _drawings[index].Back;

    public Card Card(int index) => _cards[index];

    /// <summary>The template the job's <paramref name="index"/>th card is drawn with on <paramref name="side"/>.</summary>
    public TemplateId? Template(int index, SheetSide side) => side == SheetSide.Front ? _templates[index].Front : _templates[index].Back;

    /// <summary>The text frames of <paramref name="list"/>, laid out (once).</summary>
    public IReadOnlyList<SetFrame> FramesOf(DisplayList list) => Frames(list);

    /// <summary>The slug's drawing for <paramref name="sheet"/> with <paramref name="text"/>, or null when it has none.</summary>
    public static DisplayList? Slug(Sheet sheet, string text) => sheet.SlugArea is { } area ? Imposer.SlugDrawing(area, text) : null;

    /// <summary>
    /// What drawing <paramref name="sheet"/> needs: every card's laid-out text, the project's pictures read at
    /// <paramref name="dpi"/> (once for the whole job, at the largest size any card needs) and each card's art. Art is
    /// read for this sheet only: dispose of the result once the sheet is drawn.
    /// </summary>
    public async Task<SheetSources> SourcesAsync(Sheet sheet, double dpi, DisplayList? slug = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        _lent++;
        try
        {
            return await GatherAsync(sheet, dpi, slug, cancel);
        }
        catch
        {
            TakeBack();
            throw;
        }
    }

    // A sheet's sources are finished with: the last one frees the pictures that were waiting for it.
    private void TakeBack()
    {
        _lent--;
        Free();
    }

    private void Free()
    {
        if (_lent > 0)
        {
            return;
        }

        _replaced.ForEach(p => p.Image.Dispose());
        _replaced.Clear();
        if (_disposed)
        {
            foreach (var (image, _) in _pictures.Values)
            {
                image?.Image.Dispose();
            }

            _pictures.Clear();
        }
    }

    private async Task<SheetSources> GatherAsync(Sheet sheet, double dpi, DisplayList? slug, CancellationToken cancel)
    {
        var lists = sheet.Slots.Select(s => Drawing(s.Card, sheet.Side)).OfType<DisplayList>().ToList();
        if (slug is not null)
        {
            lists.Add(slug);
        }

        var frames = lists.SelectMany(Frames).ToList();
        var inText = lists.SelectMany(l => l.SymbolPictures()).Select(p => p.Picture.Asset).ToHashSet(StringComparer.Ordinal);
        await ReadPicturesAsync(lists, dpi, cancel);
        var found = new Dictionary<string, SourceImage>(StringComparer.Ordinal);
        var missingPictures = new List<PlacedPicture>();
        var incomplete = new HashSet<int>();
        var art = new Dictionary<CardId, SourceImage>();
        var missingArt = new List<PlacedArt>();
        foreach (var slot in sheet.Slots)
        {
            if (Drawing(slot.Card, sheet.Side) is not { } list)
            {
                continue;
            }

            foreach (var placed in list.Pictures().Concat(list.SymbolPictures()))
            {
                if (_pictures.GetValueOrDefault(placed.Picture.Asset).Image is { } image)
                {
                    found[placed.Picture.Asset] = image;
                }
                else
                {
                    if (!inText.Contains(placed.Picture.Asset))
                    {
                        missingPictures.Add(placed);
                    }

                    incomplete.Add(slot.Card);
                }
            }

            var card = Card(slot.Card);
            var location = _project.LocateArt(card);
            foreach (var placed in list.Arts())
            {
                if (art.ContainsKey(placed.Art.Card))
                {
                    continue;
                }

                var side = SetExporter.Pixels(placed.Placement, placed.Art.Width, placed.Art.Height, dpi);
                if (await Task.Run(() => SetExporter.Read(location.Path, side), cancel) is { } image)
                {
                    art[placed.Art.Card] = image;
                }
                else if (location.HasLink)
                {
                    missingArt.Add(placed);
                    incomplete.Add(slot.Card);
                }
            }
        }

        var fontsMissing = sheet.Slots.Where(s => Drawing(s.Card, sheet.Side) is { } l && Frames(l).Any(f => f.Set.FontMissing)).Select(s => s.Card);
        var unknown = sheet.Slots.Where(s => Drawing(s.Card, sheet.Side) is { } l && Frames(l).Any(f => f.Set.HasUnknownSymbols)).Select(s => s.Card);
        return new SheetSources(new CardSources(frames, found, missingPictures, art, missingArt), art.Values, TakeBack)
        {
            Incomplete = incomplete,
            FontsMissing = [.. fontsMissing],
            UnknownSymbols = [.. unknown],
        };
    }

    /// <summary>
    /// Reads every picture the whole job needs at <paramref name="dpi"/>, each at the largest size any card needs, so a
    /// PDF embeds each picture once.
    /// </summary>
    public Task ReadAllPicturesAsync(double dpi, CancellationToken cancel = default) =>
        ReadPicturesAsync([.. _drawings.SelectMany(d => d.Back is null ? [d.Front] : new[] { d.Front, d.Back })], dpi, cancel);

    // Pictures the frames share: read once, and again only when a card needs one larger than it was read.
    private async Task ReadPicturesAsync(IReadOnlyList<DisplayList> lists, double dpi, CancellationToken cancel)
    {
        var wanted = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var placed in lists.SelectMany(l => l.Pictures().Concat(l.SymbolPictures())))
        {
            var side = SetExporter.Pixels(placed.Placement, placed.Picture.Width, placed.Picture.Height, dpi);
            wanted[placed.Picture.Asset] = Math.Max(side, wanted.GetValueOrDefault(placed.Picture.Asset));
        }

        foreach (var (asset, side) in wanted)
        {
            if (!_pictures.TryGetValue(asset, out var known) || (known.Image is not null && known.Side < side))
            {
                var path = _project.Session.Assets.PathOf(asset);
                var read = await Task.Run(() => SetExporter.Read(path, side), cancel);
                if (read is null && known.Image is not null)
                {
                    read = known.Image; // keep the smaller copy rather than nothing
                }
                else if (known.Image is { } smaller)
                {
                    _replaced.Add(smaller);
                    Free();
                }

                _pictures[asset] = (read, Math.Max(side, known.Side));
            }
        }
    }

    private IReadOnlyList<SetFrame> Frames(DisplayList list)
    {
        if (!_frames.TryGetValue(list, out var frames))
        {
            _frames[list] = frames = _project.Typesetter.Layout(list);
        }

        return frames;
    }

    /// <summary>Frees the pictures, once every sheet being drawn with them is done.</summary>
    public void Dispose()
    {
        _disposed = true;
        Free();
    }
}

/// <summary>
/// What drawing one sheet needs, and which of its cards (by index in the job) show a placeholder, a missing font or an
/// unknown symbol. Disposing it frees the art read for the sheet and tells <see cref="PrintPages"/>, whose shared
/// pictures live at least until then. Dispose it on the UI thread.
/// </summary>
internal sealed class SheetSources(CardSources sources, IEnumerable<SourceImage> art, Action done) : IDisposable
{
    private bool _disposed;
    private readonly List<SourceImage> _art = [.. art];

    public CardSources Sources { get; } = sources;

    public IReadOnlySet<int> Incomplete { get; init; } = new HashSet<int>();

    public IReadOnlyList<int> FontsMissing { get; init; } = [];

    public IReadOnlyList<int> UnknownSymbols { get; init; } = [];

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        foreach (var image in _art)
        {
            image.Image.Dispose();
        }

        _art.Clear();
        done();
    }
}
