using Avalonia.Media.Imaging;
using Hammock.App.ViewModels;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Persistence;
using Hammock.Rendering;
using Hammock.Services.Editing;
using Hammock.Services.Layouts;
using Hammock.Text;

namespace Hammock.App.Drawing;

/// <summary>
/// What previews are drawn from: an open project, or one still being made in the New project window.
/// </summary>
/// <param name="Project">The project as it is now.</param>
/// <param name="Set">The set the template is for.</param>
/// <param name="Card">The person's card to show; null when there is none.</param>
/// <param name="PictureOf">Where a placed picture of the project's is.</param>
/// <param name="ArtOf">Where a card's own art is; null when it has none.</param>
internal sealed record PreviewSource(Func<Project> Project, SetId Set, Func<Card?> Card, Func<string, string?> PictureOf, Func<Card, string?> ArtOf)
{
    /// <summary>The project's font files, full paths.</summary>
    public IReadOnlyList<string> FontFiles { get; init; } = [];

    /// <summary>Fonts of the project's that aren't files yet: a name and the content.</summary>
    public IReadOnlyList<KeyValuePair<string, byte[]>> Fonts { get; init; } = [];
}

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
    private readonly PreviewSource _source;
    private readonly int _width;
    private readonly string _pictures = Path.Combine(Path.GetTempPath(), "hammock-previews-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<StartingLayout, string> _folders = [];
    private readonly Dictionary<object, int> _latest = [];
    private readonly SemaphoreSlim _one = new(1);
    private readonly CancellationTokenSource _closed = new();
    private readonly List<Task> _work = [];
    private TextEngine? _text;
    private HashSet<StartingLayout> _fontsOf = [];

    /// <param name="source">What to draw from.</param>
    /// <param name="width">How wide a preview is drawn, in pixels: twice its width in the window, for sharp screens.</param>
    public TemplatePreviews(PreviewSource source, int width)
    {
        _source = source;
        _width = width;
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
                Add(start, () => Prepare(start), _width, picture => start.Picture = picture);
            }
        }
    }

    /// <summary>
    /// Draws a template as it is in <paramref name="project"/>, on a card of it or a stand-in, <paramref name="width"/> pixels
    /// wide. Asked again for the same <paramref name="key"/>, only the last is shown.
    /// </summary>
    public void Draw(object key, Project project, Template template, Card? card, int width, Action<Bitmap> show)
    {
        LoadFonts([]);
        Add(key, () => (Evaluate(project, template, card ?? StandIn(project.Schema, template)), card is null ? null : _source.ArtOf(card), _source.PictureOf), width, show);
    }

    private void Add(object key, Func<(DisplayList Drawing, string? Art, Func<string, string?> PictureOf)> prepare, int width, Action<Bitmap> show)
    {
        _work.RemoveAll(t => t.IsCompleted);
        _work.Add(DrawAsync(key, prepare, width, show));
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
        _text = new TextEngine(new FontLibrary(_source.FontFiles, _source.Fonts.Concat(fonts).DistinctBy(f => Path.GetFileName(f.Key))));
        old?.Fonts.Dispose();
    }

    private async Task DrawAsync(object key, Func<(DisplayList Drawing, string? Art, Func<string, string?> PictureOf)> prepare, int width, Action<Bitmap> show)
    {
        var turn = _latest[key] = _latest.GetValueOrDefault(key) + 1;
        try
        {
            var (drawing, art, pictureOf) = prepare();
            var frames = drawing.Texts().Select(t => new Typesetting.SetFrame(t, _text!.Layout(t.Text))).ToList();
            await _one.WaitAsync(_closed.Token);
            try
            {
                if (_latest[key] == turn && await Task.Run(() => Render(drawing, frames, art, pictureOf, width), _closed.Token) is var bitmap)
                {
                    show(bitmap);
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
        var project = _source.Project();
        var own = _source.Card();
        if (start.Layout?.Layout is not { } layout)
        {
            var template = project.FindTemplate(start.Id!.Value) ?? throw new InvalidOperationException("The template is gone.");
            var card = own ?? StandIn(project.Schema, template);
            return (Evaluate(project, template, card), own is null ? null : _source.ArtOf(own), _source.PictureOf);
        }

        var copy = new Document(project);
        var fitted = LayoutFit.Fit(project, project.FindSet(_source.Set)!, layout, start.Matches, new TemplateCommands(copy).FreeName(layout.Name));
        copy.Edit("Preview", t => fitted.AddTo(t));
        var shown = own ?? fitted.Sample(layout, _source.Set) ?? StandIn(copy.Current.Schema, fitted.Front);
        var folder = FolderOf(layout);
        return (
            Evaluate(copy.Current, fitted.Front, shown),
            (own is null ? null : _source.ArtOf(own)) ?? (layout.SampleArt is { } sample ? Path.Combine(folder, sample) : null),
            asset => Path.Combine([folder, ProjectFormat.AssetsFolder, .. asset.Split('/')]));
    }

    private static DisplayList Evaluate(Project project, Template template, Card card) =>
        CardEvaluator.Evaluate(project, template, card, ProjectViewModel.ArtNames);

    // A card with something in every field the template reads, for a set that has none: words show what goes where.
    private Card StandIn(Schema schema, Template template) =>
        LayoutUses.Fields(template).Select(schema.Find).OfType<FieldDef>().Aggregate(Card.Create(_source.Set), (card, field) => card.With(field.Id, field.Type switch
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

    private static Bitmap Render(DisplayList drawing, IReadOnlyList<Typesetting.SetFrame> frames, string? artFile, Func<string, string?> pictureOf, int width)
    {
        var dpi = width / drawing.Size.Width.Inches;
        var pictures = new Dictionary<string, SourceImage>(StringComparer.Ordinal);
        var art = new Dictionary<CardId, SourceImage>();
        try
        {
            foreach (var placed in drawing.Pictures().Concat(drawing.SymbolPictures()))
            {
                var side = CardBatch.Pixels(placed.Placement, placed.Picture.Width, placed.Picture.Height, dpi);
                if (!pictures.ContainsKey(placed.Picture.Asset) && CardBatch.Read(pictureOf(placed.Picture.Asset), side) is { } picture)
                {
                    pictures[placed.Picture.Asset] = picture;
                }
            }

            foreach (var placed in drawing.Arts())
            {
                if (!art.ContainsKey(placed.Art.Card) && CardBatch.Read(artFile, CardBatch.Pixels(placed.Placement, placed.Art.Width, placed.Art.Height, dpi)) is { } picture)
                {
                    art[placed.Art.Card] = picture;
                }
            }

            using var image = SkiaRenderer.Render(drawing, dpi, withBleed: false, new CardSources(frames, pictures, [], art, []) { Finishes = FinishView.All });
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
