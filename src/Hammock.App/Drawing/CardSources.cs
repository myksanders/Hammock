using Hammock.App.Typesetting;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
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
            _byFrame.TryAdd(Words(f.Frame.Text), f.Set);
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
        Live = plain.Live;
        Finishes = plain.Finishes;
        _proof = proof;
        _plain = plain;
    }

    /// <summary>Drawn looks kept between redraws, shared by every drawing of the project (ADR 0047).</summary>
    public LookPictures? Looks { get; init; }

    /// <summary>
    /// For a canvas: looks that show a stand-in while they are drawn in the background (ADR 0050). Drawing from these
    /// sources as they are waits for every look; <see cref="OnCanvas"/> doesn't.
    /// </summary>
    public LiveLooks? Live { get; init; }

    LiveLooks.Pass? IRenderSources.Live => null;

    /// <summary>Which finishes show: only the ink, as exports and print need, unless the project's views say otherwise.</summary>
    public FinishView Finishes { get; init; } = FinishView.InkOnly;

    /// <summary>These sources for one painting of a canvas that mustn't wait for slow looks.</summary>
    public IRenderSources OnCanvas(LiveLooks.Pass pass) => new Painting(this, pass);

    /// <summary>Whether <paramref name="other"/> has the same text layouts, pictures, proof and finishes, so the same drawing looks the same.</summary>
    public bool GivesTheSameAs(CardSources other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return ReferenceEquals(_proof, other._proof) && Finishes == other.Finishes
            && Same(_byFrame, other._byFrame) && Same(_pictures, other._pictures) && Same(_art, other._art);

        static bool Same<TKey, TValue>(Dictionary<TKey, TValue> a, Dictionary<TKey, TValue> b)
            where TKey : notnull
            where TValue : class =>
            a.Count == b.Count && a.All(x => b.TryGetValue(x.Key, out var y) && Equals(x.Value, y));
    }

    private sealed class Painting(CardSources sources, LiveLooks.Pass pass) : IRenderSources
    {
        public LookPictures? Looks => sources.Looks;

        public LiveLooks.Pass? Live => pass;

        public IColourProof? Proof => sources.Proof;

        public FinishView Finishes => sources.Finishes;

        public (IRenderSources Plain, IInks Inks)? InkProof => sources.InkProof;

        public LaidOutText? Text(TextOp text) => sources.Text(text);

        public SourceImage? Asset(string asset) => sources.Asset(asset);

        public SourceImage? Art(CardId card) => sources.Art(card);
    }

    private readonly ScreenProof? _proof;
    private readonly CardSources? _plain;

    public (IRenderSources Plain, IInks Inks)? InkProof => _proof is { } proof && _plain is { } plain ? (plain, proof) : null;

    public IColourProof? Proof => _proof;

    public static CardSources None { get; } = new([], new Dictionary<string, SourceImage>(), []);

    public IReadOnlyList<SetFrame> Frames { get; }

    /// <summary>Pictures on the card whose file is gone or can't be read: drawn as placeholders and marked.</summary>
    public IReadOnlyList<PlacedPicture> MissingPictures { get; }

    /// <summary>Art frames whose card's art can't be found: drawn as placeholders and marked.</summary>
    public IReadOnlyList<PlacedArt> MissingArt { get; }

    // By content, not identity: a frame equal to one laid out here looks the same, whichever list it came from.
    public LaidOutText? Text(TextOp text) => _byFrame.GetValueOrDefault(Words(text));

    // What is laid out: how the frame is laid on the card doesn't matter, and a card's finishes ask for it plain and at full strength (ADR 0062).
    private static TextOp Words(TextOp text) => text with { Opacity = 1, Blend = LayerBlend.Normal, Finish = null };

    public SourceImage? Asset(string asset) => Shown(_pictures.GetValueOrDefault(asset));

    public SourceImage? Art(CardId card) => Shown(_art.GetValueOrDefault(card));

    // Proofed the first time it's drawn, not when the sources are made: on the thread that draws.
    private SourceImage? Shown(SourceImage? picture) => picture is not null && _proof is { } proof ? proof.Picture(picture) : picture;
}
