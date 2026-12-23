using Hammock.App.Typesetting;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Rendering;

namespace Hammock.App.Drawing;

/// <summary>
/// Everything a card needs to be drawn, gathered ahead of drawing on the UI thread: its text laid out and its
/// pictures decoded. The renderer reads it on the render thread, so it never changes once made. It also tells the
/// canvas what to mark: text that doesn't fit or lacks its font, and pictures and card art that can't be found.
/// </summary>
public sealed class CardSources : IRenderSources
{
    private readonly Dictionary<TextOp, LaidOutText> _byFrame = [];
    private readonly Dictionary<string, SourceImage> _pictures;
    private readonly Dictionary<CardId, SourceImage> _art;

    public CardSources(IReadOnlyList<SetFrame> frames, IReadOnlyDictionary<string, SourceImage> pictures, IReadOnlyList<PlacedPicture> missing)
        : this(frames, pictures, missing, new Dictionary<CardId, SourceImage>(), [])
    {
    }

    public CardSources(
        IReadOnlyList<SetFrame> frames,
        IReadOnlyDictionary<string, SourceImage> pictures,
        IReadOnlyList<PlacedPicture> missing,
        IReadOnlyDictionary<CardId, SourceImage> art,
        IReadOnlyList<PlacedArt> missingArt)
    {
        ArgumentNullException.ThrowIfNull(art);
        ArgumentNullException.ThrowIfNull(missingArt);
        _art = new Dictionary<CardId, SourceImage>(art);
        MissingArt = missingArt;
        ArgumentNullException.ThrowIfNull(frames);
        ArgumentNullException.ThrowIfNull(pictures);
        Frames = frames;
        foreach (var f in frames)
        {
            _byFrame.TryAdd(f.Frame.Text, f.Set);
        }

        _pictures = new Dictionary<string, SourceImage>(pictures, StringComparer.Ordinal);
        MissingPictures = missing;
    }

    /// <summary>These sources, showing colours and pictures as <paramref name="proof"/>'s profile prints them.</summary>
    public CardSources(CardSources plain, ScreenProof proof)
    {
        ArgumentNullException.ThrowIfNull(plain);
        ArgumentNullException.ThrowIfNull(proof);
        _byFrame = plain._byFrame;
        _pictures = plain._pictures;
        _art = plain._art;
        Frames = plain.Frames;
        MissingPictures = plain.MissingPictures;
        MissingArt = plain.MissingArt;
        Looks = plain.Looks;
        _proof = proof;
    }

    /// <summary>Drawn looks kept between redraws, shared by every drawing of the project (ADR 0047).</summary>
    public LookPictures? Looks { get; init; }

    private readonly ScreenProof? _proof;

    public IColourProof? Proof => _proof;

    public static CardSources None { get; } = new([], new Dictionary<string, SourceImage>(), []);

    public IReadOnlyList<SetFrame> Frames { get; }

    /// <summary>Pictures on the card whose file is gone or can't be read: drawn as placeholders and marked.</summary>
    public IReadOnlyList<PlacedPicture> MissingPictures { get; }

    /// <summary>Art frames whose card's art can't be found: drawn as placeholders and marked.</summary>
    public IReadOnlyList<PlacedArt> MissingArt { get; }

    // By content, not identity: a frame equal to one laid out here looks the same, whichever list it came from.
    public LaidOutText? Text(TextOp text) => _byFrame.GetValueOrDefault(text);

    public SourceImage? Asset(string asset) => Shown(_pictures.GetValueOrDefault(asset));

    public SourceImage? Art(CardId card) => Shown(_art.GetValueOrDefault(card));

    // Proofed the first time it's drawn, not when the sources are made: on the thread that draws.
    private SourceImage? Shown(SourceImage? picture) => picture is not null && _proof is { } proof ? proof.Picture(picture) : picture;
}
