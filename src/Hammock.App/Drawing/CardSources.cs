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

    public static CardSources None { get; } = new([], new Dictionary<string, SourceImage>(), []);

    public IReadOnlyList<SetFrame> Frames { get; }

    /// <summary>Pictures on the card whose file is gone or can't be read: drawn as placeholders and marked.</summary>
    public IReadOnlyList<PlacedPicture> MissingPictures { get; }

    /// <summary>Art frames whose card's art can't be found: drawn as placeholders and marked.</summary>
    public IReadOnlyList<PlacedArt> MissingArt { get; }

    // By content, not identity: a frame equal to one laid out here looks the same, whichever list it came from.
    public LaidOutText? Text(TextOp text) => _byFrame.GetValueOrDefault(text);

    public SourceImage? Asset(string asset) => _pictures.GetValueOrDefault(asset);

    public SourceImage? Art(CardId card) => _art.GetValueOrDefault(card);
}
