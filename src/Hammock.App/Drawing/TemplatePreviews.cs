using Avalonia.Media.Imaging;
using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Persistence;
using Hammock.Rendering;
using Hammock.Services.Layouts;
using Hammock.Text;

namespace Hammock.App.Drawing;

/// <summary>
/// Draws what each choice of the New template window would look like (ADR 0056). A starting layout is really fitted to the
/// project, in a copy that is thrown away, and drawn with one of the person's own cards, so the picture is what they would
/// get. Without a card it shows the layout's own sample, or the fields' names. Made for one opening of the window: the
/// layouts' fonts are loaded for as long as it lasts.
/// </summary>
/// <remarks>
/// Cards are evaluated and their text laid out on the UI thread; pictures are read and the card is drawn in the background,
/// one at a time.
/// </remarks>
internal sealed class TemplatePreviews : IAsyncDisposable
{
    /// <summary>How wide a preview is drawn, in pixels: twice its width in the window, for sharp screens.</summary>
    public const int Width = 352;

    private readonly ProjectViewModel _project;
    private readonly CardSet _set;
    private readonly Card? _card;
    private readonly string _pictures = Path.Combine(Path.GetTempPath(), "hammock-previews-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<StartingLayout, string> _folders = [];
    private readonly Dictionary<TemplateStart, int> _latest = [];
    private readonly SemaphoreSlim _one = new(1);
    private readonly CancellationTokenSource _closed = new();
    private readonly List<Task> _work = [];
    private TextEngine? _text;
    private HashSet<StartingLayout> _fontsOf = [];

    public TemplatePreviews(ProjectViewModel project, CardSet set, Card? card)
    {
        _project = project;
        _set = set;
        _card = card;
    }

    /// <summary>Every preview asked for so far has been drawn, or given up on.</summary>
    public Task Finished => Task.WhenAll(_work);

    /// <summary>Draws these choices again, with the fields they are matched with now.</summary>
    public void Draw(IReadOnlyList<TemplateStart> starts)
    {
        LoadFonts(starts);
        foreach (var start in starts)
        {
            if (start.Kind != TemplateStartKind.Empty)
            {
                _work.RemoveAll(t => t.IsCompleted);
                _work.Add(DrawAsync(start));
            }
        }
    }

    // One set of fonts for every layout, beside the project's own; loaded again only when another layout joins.
    private void LoadFonts(IReadOnlyList<TemplateStart> starts)
    {
        var needed = starts.Select(s => s.Layout?.Layout).OfType<StartingLayout>().ToHashSet();
        if (_text is not null && needed.IsSubsetOf(_fontsOf))
        {
            return;
        }

        _fontsOf = [.. _fontsOf, .. needed];
        var fonts = _fontsOf.SelectMany(l => l.Files).Where(f => f.Key.StartsWith(ProjectFormat.FontsFolder + "/", StringComparison.Ordinal)).DistinctBy(f => f.Key);
        var old = _text;
        _text = new TextEngine(new FontLibrary(_project.Session.Fonts.Files(), fonts));
        old?.Fonts.Dispose();
    }

    private async Task DrawAsync(TemplateStart start)
    {
        var turn = _latest[start] = _latest.GetValueOrDefault(start) + 1;
        try
        {
            var (drawing, art, pictureOf) = Prepare(start);
            var frames = drawing.Texts().Select(t => new Typesetting.SetFrame(t, _text!.Layout(t.Text))).ToList();
            await _one.WaitAsync(_closed.Token);
            try
            {
                if (_latest[start] == turn && await Task.Run(() => Render(drawing, frames, art, pictureOf), _closed.Token) is var bitmap)
                {
                    start.Picture = bitmap;
                }
            }
            finally
            {
                _one.Release();
            }
        }
        catch (OperationCanceledException)
        {
            // The window closed.
        }
        catch (Exception e) when (e is InvalidEditException or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            // A layout that can't be drawn is still listed by its name, and creating it says what is wrong.
        }
    }

    private (DisplayList Drawing, string? Art, Func<string, string?> PictureOf) Prepare(TemplateStart start)
    {
        var project = _project.Document.Current;
        if (start.Layout?.Layout is not { } layout)
        {
            var template = project.FindTemplate(start.Id!.Value) ?? throw new InvalidOperationException("The template is gone.");
            var card = _card ?? StandIn(project.Schema, template);
            return (Evaluate(project, template, card), ArtOf(card), _project.Session.Assets.PathOf);
        }

        var fitted = LayoutFit.Fit(project, _set, layout, start.Matches, _project.Session.Templates.FreeName(layout.Name));
        var copy = new Document(project);
        copy.Edit("Preview", t => fitted.AddTo(t));
        var shown = _card ?? fitted.Sample(layout, _set.Id) ?? StandIn(copy.Current.Schema, fitted.Front);
        var folder = FolderOf(layout);
        return (
            Evaluate(copy.Current, fitted.Front, shown),
            ArtOf(shown) ?? (layout.SampleArt is { } sample ? Path.Combine(folder, sample) : null),
            asset => Path.Combine([folder, ProjectFormat.AssetsFolder, .. asset.Split('/')]));
    }

    private static DisplayList Evaluate(Project project, Template template, Card card) =>
        CardEvaluator.Evaluate(project, template, card, ProjectViewModel.ArtNames);

    // The card's own art, when it is there. A layout shows its sample picture otherwise: a card that has no art yet, or one
    // that isn't the person's.
    private string? ArtOf(Card card) => ReferenceEquals(card, _card) ? _project.LocateArt(card).Path : null;

    // A card with something in every field the template reads, for a set that has none: words show what goes where.
    private Card StandIn(Schema schema, Template template) =>
        LayoutUses.Fields(template).Select(schema.Find).OfType<FieldDef>().Aggregate(Card.Create(_set.Id), (card, field) => card.With(field.Id, field.Type switch
        {
            FieldType.Number => new NumberValue(3),
            FieldType.YesNo => new YesNoValue(true),
            FieldType.Choice => field.Choices is [var first, ..] ? new ChoiceValue(first) : null,
            FieldType.MultiChoice => field.Choices is [var first, ..] ? new MultiChoiceValue([first]) : null,
            _ => new TextValue(field.Name),
        }));

    // Where a layout's pictures are unpacked while the window is open. Its names were checked when it was read.
    private string FolderOf(StartingLayout layout)
    {
        if (_folders.TryGetValue(layout, out var folder))
        {
            return folder;
        }

        folder = _folders[layout] = Path.Combine(_pictures, _folders.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
        foreach (var (path, bytes) in layout.Files.Where(f => !f.Key.StartsWith(ProjectFormat.FontsFolder + "/", StringComparison.Ordinal)))
        {
            var file = Path.Combine([folder, .. path.Split('/')]);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllBytes(file, bytes);
        }

        return folder;
    }

    private static Bitmap Render(DisplayList drawing, IReadOnlyList<Typesetting.SetFrame> frames, string? artFile, Func<string, string?> pictureOf)
    {
        var dpi = Width / drawing.Size.Width.Inches;
        var pictures = new Dictionary<string, SourceImage>(StringComparer.Ordinal);
        var art = new Dictionary<CardId, SourceImage>();
        try
        {
            foreach (var placed in drawing.Pictures().Concat(drawing.SymbolPictures()))
            {
                var side = SetExporter.Pixels(placed.Placement, placed.Picture.Width, placed.Picture.Height, dpi);
                if (!pictures.ContainsKey(placed.Picture.Asset) && SetExporter.Read(pictureOf(placed.Picture.Asset), side) is { } picture)
                {
                    pictures[placed.Picture.Asset] = picture;
                }
            }

            foreach (var placed in drawing.Arts())
            {
                if (!art.ContainsKey(placed.Art.Card) && SetExporter.Read(artFile, SetExporter.Pixels(placed.Placement, placed.Art.Width, placed.Art.Height, dpi)) is { } picture)
                {
                    art[placed.Art.Card] = picture;
                }
            }

            using var image = SkiaRenderer.Render(drawing, dpi, withBleed: false, new CardSources(frames, pictures, [], art, []));
            using var data = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            using var stream = data.AsStream();
            return new Bitmap(stream);
        }
        finally
        {
            foreach (var picture in pictures.Values.Concat(art.Values))
            {
                picture.Image.Dispose();
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _closed.CancelAsync();
        await Finished;
        _closed.Dispose();
        _one.Dispose();
        _text?.Fonts.Dispose();
        try
        {
            if (Directory.Exists(_pictures))
            {
                Directory.Delete(_pictures, recursive: true);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A few pictures left in the temporary folder, which the system clears.
        }
    }
}
