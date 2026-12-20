using Hammock.Evaluation;
using Hammock.Model;

namespace Hammock.Services.Art;

/// <summary>The state of one card's art, as the links panel shows it.</summary>
public enum ArtStatus
{
    /// <summary>The art file is there, as last seen.</summary>
    Found,

    /// <summary>The art file is there, but changed since Hammock last saw it.</summary>
    Changed,

    /// <summary>The card is linked to art that can't be found.</summary>
    Missing,

    /// <summary>Nothing links the card to any art yet (no pattern, or a field the pattern uses is empty).</summary>
    NoArt,
}

/// <summary>One card's art: where it is and its state.</summary>
public sealed record CardArtStatus(CardId Card, ArtLocation Location, ArtStatus Status);

/// <summary>The state of every card's art. Reads the disk, so call it off the UI thread for a whole project.</summary>
public static class ArtReport
{
    public static IReadOnlyList<CardArtStatus> Check(Project project, ValueFormatter format, ArtSeen? seen = null, Func<string, bool>? exists = null)
    {
        ArgumentNullException.ThrowIfNull(project);
        return [.. project.Cards.Values.Select(card => Check(project.Art, card, format, seen, exists))];
    }

    public static CardArtStatus Check(ArtSource source, Card card, ValueFormatter format, ArtSeen? seen = null, Func<string, bool>? exists = null)
    {
        ArgumentNullException.ThrowIfNull(card);
        var location = ArtLinks.Locate(source, card, format, exists);
        var status = location switch
        {
            { Found: true, Path: { } path } => seen?.HasChanged(path) == true ? ArtStatus.Changed : ArtStatus.Found,
            { HasLink: true } => ArtStatus.Missing,
            _ => ArtStatus.NoArt,
        };
        return new CardArtStatus(card.Id, location, status);
    }
}
