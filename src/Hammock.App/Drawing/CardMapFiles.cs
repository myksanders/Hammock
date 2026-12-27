using Hammock.App.ViewModels;
using Hammock.Gltf;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Rendering;

namespace Hammock.App.Drawing;

/// <summary>What Export for 3D writes for each card, and where (ADR 0063).</summary>
internal sealed record Export3DOptions(string Folder, double Dpi, bool Objects, bool Maps, NormalStyle Normals, bool Backs);

/// <summary>
/// Writes cards for a 3D program: a <c>.glb</c> with the card as an object, and a folder of maps to build a material from. A map's
/// file name ends in the word 3D programs know it by, in English whatever the app's language, so those that connect maps by their names can.
/// </summary>
internal static class CardMapFiles
{
    public const string Extension = ".glb";

    /// <param name="names">Each card's name for its files, without an extension.</param>
    public static Task<ExportResult> ExportAsync(
        ProjectViewModel project, IReadOnlyList<Card> cards, IReadOnlyList<string> names, Export3DOptions options,
        IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(options);
        Directory.CreateDirectory(options.Folder);
        var stock = project.Document.Current.Finishes;
        return CardBatch.RunAsync(project, cards, options.Dpi, options.Backs, (i, sides) =>
        {
            GlbFile.Side? front = null, back = null;
            foreach (var side in sides)
            {
                cancel.ThrowIfCancellationRequested();
                side.Draw(FinishView.InkOnly, sources =>
                {
                    var maps = CardMaps.Draw(side.Drawing, options.Dpi, sources);
                    if (options.Maps)
                    {
                        WriteMaps(maps, stock, Path.Combine(options.Folder, names[i]), $"{names[i]}_{(side.IsBack ? "Back" : "Front")}_", options.Normals);
                    }

                    if (options.Objects)
                    {
                        (front, back) = side.IsBack ? (front, GlbFile.Side.Of(maps)) : (GlbFile.Side.Of(maps), back);
                    }
                });
            }

            if (front is not null)
            {
                File.WriteAllBytes(Path.Combine(options.Folder, names[i] + Extension), GlbFile.Write(names[i], sides[0].Drawing.Size, stock.Corners, stock.Thickness, front, back));
            }
        }, progress, cancel);
    }

    // Every card gets the same files, plain ones too, so a material made for one takes the next one's.
    private static void WriteMaps(CardMaps maps, ProjectFinishes stock, string folder, string start, NormalStyle normals)
    {
        Directory.CreateDirectory(folder);
        List<(string Name, Func<byte[]> Png)> files =
        [
            ("BaseColor", () => PngFiles.Encode(maps.BaseColour(withPattern: false), maps.Width, maps.Height, 3, maps.Dpi, colours: true)),
            ("Metallic", () => Grey(maps.Metallic())),
            ("Roughness", () => Grey(maps.Roughness(withGloss: true))),
            ("Height", () => PngFiles.Encode(maps.Relief(), maps.Width, maps.Height, maps.Dpi)),
            (normals == NormalStyle.OpenGl ? "NormalGL" : "NormalDX", () => PngFiles.Encode(maps.Normals(normals, withPattern: true), maps.Width, maps.Height, 3, maps.Dpi)),
            ("Clearcoat", () => Grey(maps.ClearCoat())),
            ("Opacity", () => Grey(maps.Outline(stock.Corners))),
        ];
        if (stock.Foil == FoilKind.Holographic)
        {
            files.Add(("FoilPattern", () => PngFiles.Encode(maps.FoilPattern(), maps.Width, maps.Height, 3, maps.Dpi, colours: true)));
        }

        // Packing them takes longest, and each is by itself.
        var packed = files.AsParallel().AsOrdered().WithDegreeOfParallelism(4).Select(f => f.Png()).ToList();
        foreach (var ((name, _), png) in files.Zip(packed))
        {
            File.WriteAllBytes(Path.Combine(folder, start + name + ".png"), png);
        }

        byte[] Grey(byte[] levels) => PngFiles.Encode(levels, maps.Width, maps.Height, 1, maps.Dpi);
    }
}
