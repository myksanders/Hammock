using Hammock.Model.Templates;

namespace Hammock.Model;

/// <summary>
/// Where the cards' own art is found (decision E). The art stays outside the project, where the lead keeps it: one
/// <see cref="Folder"/> for the whole project, and a <see cref="Pattern"/> built from fields that names each card's
/// file in it, e.g. <c>{CardArt}.png</c>. Moving the art means choosing the folder again, not relinking every card.
/// </summary>
/// <param name="Folder">The art folder, as a full path on this computer; null until one is chosen.</param>
/// <param name="Pattern">
/// The file name of a card's art inside <see cref="Folder"/>, fixed words and fields. It may lead into subfolders
/// ("{Set}/{CardArt}.png"). Without a picture extension, every kind of picture Hammock reads is tried.
/// </param>
public sealed record ArtSource(string? Folder, ValueList<TextPart> Pattern)
{
    /// <summary>No folder and no pattern: art is found only where it is linked by hand.</summary>
    public static ArtSource None { get; } = new(null, []);

    public bool IsNone => Folder is null && Pattern.IsEmpty;
}

/// <summary>
/// One card's own art settings, when they differ from the project's: a file linked by hand instead of the one the
/// pattern finds, and the art moved and scaled by hand inside its frame.
/// </summary>
/// <param name="File">The file linked by hand, or null when the pattern finds it.</param>
/// <param name="Crop">Where the art sits in its frame, or null to fill or fit it as the frame says.</param>
public sealed record CardArt(ArtFile? File = null, ArtCrop? Crop = null)
{
    public bool IsEmpty => File is null && Crop is null;
}

/// <summary>
/// A file linked by hand. Inside the art folder it is kept relative to it (<see cref="InArtFolder"/>, forward
/// slashes: "promos/dragon.png"), so it follows the folder when that is chosen again; anywhere else it is kept as a
/// full path.
/// </summary>
public sealed record ArtFile(string Path, bool InArtFolder)
{
    /// <summary>
    /// Whether <paramref name="path"/> is a usable name inside the art folder: forward slashes, no empty, "." or
    /// ".." parts, not rooted, no drive.
    /// </summary>
    public static bool IsRelativeName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        return path.Length > 0
            && path.IndexOfAny(['\\', ':', '\0']) < 0
            && path.Split('/').All(part => part.Length > 0 && part != "." && part != ".." && part.Trim().Length == part.Length);
    }
}

/// <summary>
/// Art placed by hand in its frame: scaled by <see cref="Scale"/> (1 = its own size at the art's resolution) with
/// its top-left corner at <see cref="Offset"/> from the frame's top-left. Any frame the card's art appears in uses it.
/// </summary>
public sealed record ArtCrop(LengthPoint Offset, double Scale);
