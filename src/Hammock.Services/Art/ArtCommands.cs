using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Services.Editing;

namespace Hammock.Services.Art;

/// <summary>Links card art (decision E): the art folder, the file name pattern, and cards linked or placed by hand. Each change is one undoable edit.</summary>
public sealed class ArtCommands(Document document)
{
    public Document Document { get; } = document ?? throw new ArgumentNullException(nameof(document));

    private Project Current => Document.Current;

    /// <summary>
    /// Chooses the art folder. Cards linked by hand to files inside it keep their names relative to it, so choosing
    /// the folder where the art has moved relinks them all at once.
    /// </summary>
    public void SetFolder(string? folder)
    {
        var normal = string.IsNullOrWhiteSpace(folder) ? null : Path.GetFullPath(folder.Trim());
        if (normal != Current.Art.Folder)
        {
            Document.Edit(EditLabels.ArtFolder, t => t.SetArtSource(Current.Art with { Folder = normal }));
        }
    }

    /// <summary>Sets the file name pattern, e.g. <c>{CardArt}.png</c>; empty to find art only where it is linked by hand.</summary>
    public void SetPattern(ValueList<TextPart> pattern)
    {
        if (!pattern.Equals(Current.Art.Pattern))
        {
            Document.Edit(EditLabels.ArtPattern, t => t.SetArtSource(Current.Art with { Pattern = pattern }));
        }
    }

    /// <summary>
    /// Links cards to a file chosen by hand, instead of the one the pattern finds. Art placed by hand is reset: it
    /// was placed for the old picture.
    /// </summary>
    public void LinkByHand(IEnumerable<CardId> cards, string path)
    {
        ArgumentNullException.ThrowIfNull(cards);
        var link = ArtLinks.LinkTo(Current.Art, path);
        Change(EditLabels.LinkArt, cards, art => new CardArt(link));
    }

    /// <summary>Drops the cards' links by hand, so the pattern finds their art again. Art placed by hand is reset too.</summary>
    public void UsePattern(IEnumerable<CardId> cards) => Change(EditLabels.UnlinkArt, cards, art => art with { File = null, Crop = null });

    /// <summary>Places a card's art by hand in its frame: moved and scaled. One step, or a gesture's update.</summary>
    public void Place(CardId card, ArtCrop crop)
    {
        ArgumentNullException.ThrowIfNull(crop);
        Change(EditLabels.PlaceArt, [card], art => art with { Crop = crop });
    }

    /// <summary>Lets the cards' art fill or fit their frames again, as the frames say.</summary>
    public void ResetPlacement(IEnumerable<CardId> cards) => Change(EditLabels.ResetArtPlacement, cards, art => art with { Crop = null });

    private void Change(string label, IEnumerable<CardId> cards, Func<CardArt, CardArt> change)
    {
        var ids = cards.ToList();
        if (ids.Any(id => !Current.Cards.TryGetValue(id, out var card) || !Equals(card.Art, card.WithArt(change(card.Art ?? new CardArt())).Art)))
        {
            Document.Edit(label, t =>
            {
                foreach (var id in ids)
                {
                    t.UpdateCard(id, c => c.WithArt(change(c.Art ?? new CardArt())));
                }
            });
        }
    }
}
