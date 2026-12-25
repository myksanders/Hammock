using Avalonia.Platform;

namespace Hammock.App;

/// <summary>The example game's files, inside the app: the starting layouts' own project (<c>layouts/project</c>) and its cards' pictures.</summary>
internal static class ExampleFiles
{
    private static readonly Uri Root = new("avares://Hammock/Example/");

    public static IReadOnlyDictionary<string, byte[]> Read() =>
        AssetLoader.GetAssets(Root, null).ToDictionary(uri => Uri.UnescapeDataString(uri.AbsolutePath)[Root.AbsolutePath.Length..], uri =>
        {
            using var stream = AssetLoader.Open(uri);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        }, StringComparer.Ordinal);
}
