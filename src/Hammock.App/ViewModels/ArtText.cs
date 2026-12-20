using Hammock.App.Resources;
using Hammock.Model;
using Hammock.Services.Art;

namespace Hammock.App.ViewModels;

/// <summary>Card art states in words.</summary>
internal static class ArtText
{
    /// <summary>Where a card's art is found, or why it isn't: "Found by name: cards/Goblin.png".</summary>
    public static string Status(ArtLocation location, Schema schema)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(schema);
        return location.Problem switch
        {
            ArtProblem.None when location.Kind == ArtLinkKind.ByHand => Wording.Format(Strings.Art_LinkedByHand, location.Name),
            ArtProblem.None => Wording.Format(Strings.Art_FoundByName, location.Name),
            ArtProblem.NoFolder => Strings.Art_NoFolder,
            ArtProblem.NoPattern => Strings.Art_NoPattern,
            ArtProblem.EmptyField => Wording.Format(Strings.Art_EmptyField, location.EmptyField is { } f ? schema.Find(f)?.Name ?? "?" : "?"),
            ArtProblem.UnusableName => Wording.Format(Strings.Art_UnusableName, location.Name),
            _ => Wording.Format(Strings.Art_Missing, location.Name),
        };
    }

    public static string Unreadable(string path) => Wording.Format(Strings.Art_Unreadable, Path.GetFileName(path));

    public static string Ppi(double ppi) => Wording.Format(Strings.Art_Ppi, Math.Round(ppi));

    public static string Of(ArtStatus status) => status switch
    {
        ArtStatus.Found => Strings.Art_StatusFound,
        ArtStatus.Changed => Strings.Art_StatusChanged,
        ArtStatus.Missing => Strings.Art_StatusMissing,
        _ => Strings.Art_StatusNone,
    };
}
