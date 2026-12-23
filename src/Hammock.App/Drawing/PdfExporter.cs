using Hammock.App.ViewModels;
using Hammock.ColourManagement;
using Hammock.Model;
using Hammock.Model.Printing;
using Hammock.Print;
using Hammock.Print.Imposition;

namespace Hammock.App.Drawing;

/// <summary>What exporting a print PDF did, and what the person should know about it.</summary>
internal sealed record PdfResult(
    int Sheets,
    int Cards,
    IReadOnlyList<Card> NoTemplate,
    IReadOnlyList<Card> MissingPictures,
    IReadOnlyList<Card> FontsMissing,
    IReadOnlyList<Card> UnknownSymbols,
    IReadOnlySet<ImpositionProblem> Problems)
{
    /// <summary>The setup names a print profile that's gone or no longer usable, so nothing was written.</summary>
    public bool ProfileMissing { get; init; }
}

/// <summary>
/// Writes a print PDF from a setup (step 5): the setup's cards laid out on its sheets, in CMYK with its profile as a
/// PDF/X-4 output intent, or in RGB without one. Text is laid out on the UI thread; pictures are read and the file is
/// written in the background. The file appears only once it is whole: a cancelled or failed export leaves nothing.
/// </summary>
internal static class PdfExporter
{
    public static async Task<PdfResult> ExportAsync(
        ProjectViewModel project, PrintSetup setup, string path, Func<Sheet, int, string>? slugText = null,
        IProgress<int>? progress = null, CancellationToken cancel = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        ArgumentNullException.ThrowIfNull(setup);
        ArgumentException.ThrowIfNullOrEmpty(path);
        using var pages = new PrintPages(project, setup);
        var imposed = pages.Imposed;
        PdfResult Result(int sheets, IEnumerable<int> missing, IEnumerable<int> fonts, IEnumerable<int> unknown) => new(
            sheets, pages.CardCount, pages.NoTemplate, Cards(missing), Cards(fonts), Cards(unknown), imposed.Problems);
        IReadOnlyList<Card> Cards(IEnumerable<int> indexes) => [.. indexes.Select(pages.Card).DistinctBy(c => c.Id)];

        OutputProfile? profile = null;
        if (setup.Profile is { } name && (profile = project.Session.Profiles.Load(name)) is null)
        {
            return Result(0, [], [], []) with { ProfileMissing = true };
        }

        if (imposed.Sheets.Count == 0)
        {
            return Result(0, [], [], []);
        }

        var title = $"{project.Document.Current.Name} – {setup.Name}";
        var document = new PrintDocument(title, DateTimeOffset.Now, profile, setup.PictureResolution);
        var (missing, fonts, unknown) = (new HashSet<int>(), new HashSet<int>(), new HashSet<int>());
        await pages.ReadAllPicturesAsync(setup.PictureResolution, cancel);
        for (var i = 0; i < imposed.Sheets.Count; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var sheet = imposed.Sheets[i];
            var slug = slugText is null ? null : PrintPages.Slug(sheet, slugText(sheet, pages.FrontSheets));
            using (var sources = await pages.SourcesAsync(sheet, setup.PictureResolution, slug, cancel))
            {
                // Pictures go into the file as they're added, so the sheet's art can go once it's drawn.
                await Task.Run(() => document.AddSheet(sheet, c => pages.Drawing(c, sheet.Side), sources.Sources, slug), cancel);
                missing.UnionWith(sources.Incomplete);
                fonts.UnionWith(sources.FontsMissing);
                unknown.UnionWith(sources.UnknownSymbols);
            }

            progress?.Report(i + 1);
        }

        var part = path + ".part";
        try
        {
            await Task.Run(
                () =>
                {
                    using (var file = File.Create(part))
                    {
                        document.Save(file);
                    }

                    File.Move(part, path, overwrite: true);
                },
                cancel);
        }
        finally
        {
            if (File.Exists(part))
            {
                File.Delete(part);
            }
        }

        return Result(imposed.Sheets.Count, missing, fonts, unknown);
    }
}
