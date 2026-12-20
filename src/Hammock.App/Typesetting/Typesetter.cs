using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Rendering;
using Hammock.Services.Projects;
using Hammock.Text;

namespace Hammock.App.Typesetting;

/// <summary>
/// An open project's fonts (its own <c>fonts/</c> folder, then the installed ones) and the engine that sets text in
/// them. Belongs to the UI thread, where Avalonia's text formatter is at home: a card's text is laid out here, and
/// only finished outlines cross to the render thread.
/// </summary>
internal sealed class Typesetter : IDisposable
{
    private readonly ProjectFonts _files;

    public Typesetter(ProjectFonts files)
    {
        ArgumentNullException.ThrowIfNull(files);
        _files = files;
        Engine = new TextEngine(new FontLibrary(files.Files()));
    }

    /// <summary>The fonts changed (one was added): text already laid out may look different now.</summary>
    public event EventHandler? Changed;

    public TextEngine Engine { get; private set; }

    public FontLibrary Fonts => Engine.Fonts;

    /// <summary>Loads the fonts folder again, after a font was added to it.</summary>
    public void Reload()
    {
        var old = Engine.Fonts;
        Engine = new TextEngine(new FontLibrary(_files.Files()));

        // Nothing laid out with the old fonts needs them any more: outlines carry no fonts.
        old.Dispose();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Lays out every text frame <paramref name="drawing"/> will draw.</summary>
    public CardText Prepare(DisplayList drawing)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        return new CardText([.. drawing.Texts().Select(t => new SetFrame(t, Engine.Layout(t.Text)))]);
    }

    public void Dispose() => Engine.Fonts.Dispose();
}

/// <summary>A text frame on the card and how it was set.</summary>
public sealed record SetFrame(PlacedText Frame, LaidOutText Set);

/// <summary>
/// A card's text, laid out ahead of drawing: the renderer's source of text outlines (pictures come in steps 6 and 7),
/// and what the canvas marks as overset or set in a missing font.
/// </summary>
public sealed class CardText : IRenderSources
{
    private readonly Dictionary<TextOp, LaidOutText> _byFrame = [];

    public CardText(IReadOnlyList<SetFrame> frames)
    {
        Frames = frames;
        foreach (var f in frames)
        {
            _byFrame.TryAdd(f.Frame.Text, f.Set);
        }
    }

    public static CardText None { get; } = new([]);

    public IReadOnlyList<SetFrame> Frames { get; }

    // By content, not identity: a frame equal to one laid out here looks the same, whichever list it came from.
    public LaidOutText? Text(TextOp text) => _byFrame.GetValueOrDefault(text);

    public SourceImage? Asset(string asset) => null;

    public SourceImage? Art(CardId card) => null;
}
