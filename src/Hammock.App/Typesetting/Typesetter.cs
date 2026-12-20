using Hammock.Evaluation;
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
    public IReadOnlyList<SetFrame> Layout(DisplayList drawing)
    {
        ArgumentNullException.ThrowIfNull(drawing);
        return [.. drawing.Texts().Select(t => new SetFrame(t, Engine.Layout(t.Text)))];
    }

    public void Dispose() => Engine.Fonts.Dispose();
}

/// <summary>A text frame on the card and how it was set.</summary>
public sealed record SetFrame(PlacedText Frame, LaidOutText Set);
