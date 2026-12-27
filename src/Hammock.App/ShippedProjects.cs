using Avalonia.Platform;

namespace Hammock.App;

/// <summary>The finished projects inside the app, as files by path. People get copies of them, never these.</summary>
internal static class ShippedProjects
{
    /// <summary>The example game (ADR 0057): the starting layouts' own project (<c>layouts/project</c>) and its cards' pictures.</summary>
    public static IReadOnlyDictionary<string, byte[]> Example() => Read(new Uri("avares://Hammock/Example/"));

    /// <summary>The recipe cards (ADR 0060): a card for every ready-made effect, from <c>recipe-cards/project</c>.</summary>
    public static IReadOnlyDictionary<string, byte[]> RecipeCards() => Read(new Uri("avares://Hammock/RecipeCards/"));

    private static Dictionary<string, byte[]> Read(Uri root) =>
        AssetLoader.GetAssets(root, null).ToDictionary(uri => Uri.UnescapeDataString(uri.AbsolutePath)[root.AbsolutePath.Length..], uri =>
        {
            using var stream = AssetLoader.Open(uri);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        }, StringComparer.Ordinal);
}
