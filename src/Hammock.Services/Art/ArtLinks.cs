using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Persistence;

namespace Hammock.Services.Art;

/// <summary>How a card's art is linked.</summary>
public enum ArtLinkKind
{
    /// <summary>Neither a pattern nor a link by hand: the card has no art to look for.</summary>
    None,

    /// <summary>Found in the art folder from the project's file name pattern.</summary>
    Pattern,

    /// <summary>Linked to a file by hand.</summary>
    ByHand,
}

/// <summary>Why a card's art file couldn't be found, or <see cref="None"/> when it was.</summary>
public enum ArtProblem
{
    None,

    /// <summary>No art folder is chosen, and the card's art is to be found in it.</summary>
    NoFolder,

    /// <summary>No pattern is set and the card isn't linked by hand.</summary>
    NoPattern,

    /// <summary>A field the pattern uses is empty on this card (<see cref="ArtLocation.EmptyField"/>).</summary>
    EmptyField,

    /// <summary>The file name the pattern makes isn't a usable name inside the folder (it holds ".." or a drive, say).</summary>
    UnusableName,

    /// <summary>There is no such file.</summary>
    NotFound,
}

/// <summary>
/// Where a card's art is, or why it can't be found. <see cref="Name"/> is what is looked for, as the lead would
/// recognise it: the file name in the art folder ("cards/Goblin.png"), or the full path of a file linked by hand.
/// </summary>
public sealed record ArtLocation(ArtLinkKind Kind, string? Path, ArtProblem Problem, string? Name = null, FieldId? EmptyField = null)
{
    public bool Found => Problem == ArtProblem.None && Path is not null;

    /// <summary>The card has art to look for, found or not; false when nothing links it to any.</summary>
    public bool HasLink => Kind != ArtLinkKind.None && Problem is not (ArtProblem.NoPattern or ArtProblem.EmptyField);
}

/// <summary>
/// Finds each card's art (decision E): the file linked by hand when there is one, otherwise the file the project's
/// pattern names in the art folder. A pattern without a picture extension finds the first kind of picture that is
/// there, in the order of <see cref="ProjectFormat.AssetFileExtensions"/>. Only the disk is read; nothing changes.
/// </summary>
public static class ArtLinks
{
    /// <summary>Where <paramref name="card"/>'s art is, or why it can't be found.</summary>
    /// <param name="format">How field values read in a file name (the same as on the card).</param>
    /// <param name="exists">Whether a file exists; the disk unless a test says otherwise.</param>
    public static ArtLocation Locate(ArtSource source, Card card, ValueFormatter format, Func<string, bool>? exists = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(format);
        exists ??= File.Exists;

        if (card.Art?.File is { } file)
        {
            if (!file.InArtFolder)
            {
                return exists(file.Path)
                    ? new ArtLocation(ArtLinkKind.ByHand, file.Path, ArtProblem.None, file.Path)
                    : new ArtLocation(ArtLinkKind.ByHand, null, ArtProblem.NotFound, file.Path);
            }

            if (source.Folder is not { } linkFolder)
            {
                return new ArtLocation(ArtLinkKind.ByHand, null, ArtProblem.NoFolder, file.Path);
            }

            var path = InFolder(linkFolder, file.Path);
            return path is not null && exists(path)
                ? new ArtLocation(ArtLinkKind.ByHand, path, ArtProblem.None, file.Path)
                : new ArtLocation(ArtLinkKind.ByHand, null, path is null ? ArtProblem.UnusableName : ArtProblem.NotFound, file.Path);
        }

        if (source.Pattern.IsEmpty)
        {
            return new ArtLocation(ArtLinkKind.None, null, ArtProblem.NoPattern);
        }

        var (name, empty) = NameFor(source.Pattern, card, format);
        if (empty is { } field)
        {
            return new ArtLocation(ArtLinkKind.Pattern, null, ArtProblem.EmptyField, null, field);
        }

        if (source.Folder is not { } folder)
        {
            return new ArtLocation(ArtLinkKind.Pattern, null, ArtProblem.NoFolder, name);
        }

        if (!ArtFile.IsRelativeName(name) || InFolder(folder, name) is not { } named)
        {
            return new ArtLocation(ArtLinkKind.Pattern, null, ArtProblem.UnusableName, name);
        }

        if (HasPictureExtension(name))
        {
            return exists(named)
                ? new ArtLocation(ArtLinkKind.Pattern, named, ArtProblem.None, name)
                : new ArtLocation(ArtLinkKind.Pattern, null, ArtProblem.NotFound, name);
        }

        foreach (var extension in ProjectFormat.AssetFileExtensions)
        {
            if (exists(named + extension))
            {
                return new ArtLocation(ArtLinkKind.Pattern, named + extension, ArtProblem.None, name + extension);
            }
        }

        return new ArtLocation(ArtLinkKind.Pattern, null, ArtProblem.NotFound, name);
    }

    /// <summary>
    /// The link to keep for a file chosen by hand: relative to the art folder when the file is inside it, so it
    /// follows the folder when that is chosen again, otherwise its full path.
    /// </summary>
    public static ArtFile LinkTo(ArtSource source, string path)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrEmpty(path);
        var full = Path.GetFullPath(path);
        if (source.Folder is { } folder)
        {
            var relative = Path.GetRelativePath(Path.GetFullPath(folder), full).Replace(Path.DirectorySeparatorChar, '/');
            if (!Path.IsPathRooted(relative) && ArtFile.IsRelativeName(relative))
            {
                return new ArtFile(relative, InArtFolder: true);
            }
        }

        return new ArtFile(full, InArtFolder: false);
    }

    /// <summary>
    /// The file name the pattern makes for a card, and the first field it uses that is empty on the card, if any.
    /// </summary>
    public static (string Name, FieldId? EmptyField) NameFor(ValueList<TextPart> pattern, Card card, ValueFormatter format)
    {
        ArgumentNullException.ThrowIfNull(card);
        ArgumentNullException.ThrowIfNull(format);
        var name = new System.Text.StringBuilder();
        foreach (var part in pattern)
        {
            switch (part)
            {
                case LiteralText l:
                    name.Append(l.Text);
                    break;
                case FieldText f:
                    var value = card.Get(f.Field) is { } v ? format(v) : "";
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        return (name.ToString(), f.Field);
                    }

                    name.Append(value.Trim());
                    break;
            }
        }

        return (name.ToString(), null);
    }

    private static bool HasPictureExtension(string name) =>
        ProjectFormat.AssetFileExtensions.Contains(Path.GetExtension(name).ToLowerInvariant());

    // A name with forward slashes inside the folder, as a path on this computer; null when it would leave the folder.
    private static string? InFolder(string folder, string name)
    {
        if (!ArtFile.IsRelativeName(name))
        {
            return null;
        }

        var root = Path.GetFullPath(folder);
        var path = Path.GetFullPath(Path.Combine([root, .. name.Split('/')]));
        var inside = Path.GetRelativePath(root, path);
        return inside == ".." || inside.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) || Path.IsPathRooted(inside)
            ? null
            : path;
    }
}
