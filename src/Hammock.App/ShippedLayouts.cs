using Avalonia.Platform;
using Hammock.Services.Layouts;

namespace Hammock.App;

/// <summary>The starting layouts that come with Hammock (ADR 0056), as files inside the app.</summary>
internal static class ShippedLayouts
{
    /// <summary>Their files, without the extension, in the order the New template window shows them.</summary>
    public static IReadOnlyList<string> Files { get; } = ["classic", "full-art", "unit", "saga", "sideways"];

    public static IEnumerable<byte[]> Read()
    {
        foreach (var file in Files)
        {
            using var stream = AssetLoader.Open(new Uri($"avares://Hammock/Layouts/{file}{LayoutLibrary.Extension}"));
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            yield return bytes.ToArray();
        }
    }
}
