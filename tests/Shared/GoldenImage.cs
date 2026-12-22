using System.Reflection;
using SkiaSharp;

namespace Hammock.Tests.Shared;

/// <summary>
/// Compares a rendered card with its approved picture in the test project's <c>Golden/</c> folder. A difference fails the test and
/// leaves the new picture, the approved one and a highlighted difference in <c>artifacts/golden/</c>, which
/// CI uploads for the lead to judge. Approving a change: run the tests with HAMMOCK_APPROVE_GOLDEN=1, which
/// writes the new pictures into <c>Golden/</c> to be committed.
/// </summary>
internal static class GoldenImage
{
    // Platforms anti-alias edges a little differently, so small differences on few pixels pass.
    private const int ChannelTolerance = 8;
    private const double PixelTolerance = 0.002;

    /// <summary>The <c>Golden/</c> folder of the test project running (each test project is its own program).</summary>
    public static string ApprovedFolder =>
        Path.Combine(Repo.Root, "tests", Assembly.GetEntryAssembly()?.GetName().Name ?? throw new InvalidOperationException("No test project is running."), "Golden");

    public static string OutputFolder => Path.Combine(Repo.Root, "artifacts", "golden");

    private static bool Approving => Environment.GetEnvironmentVariable("HAMMOCK_APPROVE_GOLDEN") == "1";

    /// <summary>
    /// Checks <paramref name="actual"/> against the approved picture called <paramref name="name"/>. Differences
    /// go to <paramref name="outputFolder"/> (by default <see cref="OutputFolder"/>). A test that renders a
    /// deliberately wrong picture passes <paramref name="mayApprove"/> false, so approving can't keep it.
    /// </summary>
    public static void Check(string name, SKImage actual, string? outputFolder = null, bool mayApprove = true)
    {
        var approvedPath = Path.Combine(ApprovedFolder, name + ".png");
        var output = outputFolder ?? OutputFolder;
        if (Approving && mayApprove)
        {
            Write(approvedPath, actual);
            return;
        }

        using var actualBitmap = SKBitmap.FromImage(actual);
        if (!File.Exists(approvedPath))
        {
            Write(Path.Combine(output, name + ".new.png"), actual);
            Assert.Fail($"There is no approved picture for \"{name}\" yet. The new one is in {output}.");
        }

        using var approved = SKBitmap.Decode(approvedPath);
        var (different, largest, diff, where) = Compare(approved, actualBitmap);
        using (diff)
        {
            var allowed = (int)(approved.Width * approved.Height * PixelTolerance);
            if (different > allowed)
            {
                Write(Path.Combine(output, name + ".new.png"), actual);
                File.Copy(approvedPath, Path.Combine(output, name + ".approved.png"), overwrite: true);
                if (diff is not null)
                {
                    using var image = SKImage.FromBitmap(diff);
                    Write(Path.Combine(output, name + ".diff.png"), image);
                }

                Assert.Fail($"\"{name}\" differs from its approved picture: {different} pixels (allowed {allowed}), " +
                    $"by up to {largest}/255, {where}. See {output}.");
            }
        }
    }

    /// <summary>
    /// Counts pixels that differ by more than the tolerance in any channel, and draws them red over a faded
    /// copy of the approved picture. Pictures of different sizes differ everywhere. <c>Where</c> says which bands of
    /// rows the differences are in, so a failure on a build machine can be read from its log alone.
    /// </summary>
    private static (int Different, int Largest, SKBitmap? Diff, string Where) Compare(SKBitmap approved, SKBitmap actual)
    {
        if (approved.Width != actual.Width || approved.Height != actual.Height)
        {
            return (int.MaxValue, 255, null, $"the new picture is {actual.Width}×{actual.Height}, the approved {approved.Width}×{approved.Height}");
        }

        const int Band = 20;
        var bands = new (int Count, int Left, int Right)[(approved.Height + Band - 1) / Band];
        var diff = new SKBitmap(approved.Width, approved.Height);
        var (different, largest) = (0, 0);
        for (var y = 0; y < approved.Height; y++)
        {
            for (var x = 0; x < approved.Width; x++)
            {
                var (a, b) = (approved.GetPixel(x, y), actual.GetPixel(x, y));
                var delta = Math.Max(Math.Max(Math.Abs(a.Red - b.Red), Math.Abs(a.Green - b.Green)), Math.Max(Math.Abs(a.Blue - b.Blue), Math.Abs(a.Alpha - b.Alpha)));
                largest = Math.Max(largest, delta);
                if (delta > ChannelTolerance)
                {
                    different++;
                    diff.SetPixel(x, y, SKColors.Red);
                    var band = bands[y / Band];
                    bands[y / Band] = band.Count == 0 ? (1, x, x) : (band.Count + 1, Math.Min(band.Left, x), Math.Max(band.Right, x));
                }
                else
                {
                    var grey = (byte)(191 + ((a.Red + a.Green + a.Blue) / 12));
                    diff.SetPixel(x, y, new SKColor(grey, grey, grey));
                }
            }
        }

        var where = string.Join("; ", bands
            .Select((b, i) => (b, i))
            .Where(x => x.b.Count > 0)
            .OrderByDescending(x => x.b.Count)
            .Take(6)
            .Select(x => $"{x.b.Count} in rows {x.i * Band}–{(x.i * Band) + Band - 1}, columns {x.b.Left}–{x.b.Right}"));
        return (different, largest, diff, where.Length > 0 ? "most " + where : "nowhere");
    }

    private static void Write(string path, SKImage image)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var file = File.Create(path);
        data.SaveTo(file);
    }
}
