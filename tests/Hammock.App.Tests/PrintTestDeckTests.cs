using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Hammock.App.Drawing;
using Hammock.App.ViewModels;
using Hammock.Model.Printing;
using Hammock.Services.Projects;
using Hammock.Tests.Shared;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>
/// The print test's deck (print-test/): that it exports whole, and that its PDF has the lengths, cuts and marks it claims, so
/// that a wrong length on paper can only come from the printing.
/// </summary>
public sealed class PrintTestDeckTests : IAsyncLifetime
{
    private const int Dpi = 600;
    private readonly TempFolder _temp = new();
    private MainWindowViewModel? _vm;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync()
    {
        if (_vm is not null)
        {
            await _vm.DisposeAsync();
        }

        _temp.Dispose();
    }

    [AvaloniaFact]
    public async Task Preflight_finds_only_what_the_deck_does_on_purpose()
    {
        var project = await OpenAsync();
        foreach (var setup in project.Document.Current.PrintSetups)
        {
            using var pages = new PrintPages(project, setup);
            Assert.Equal(9, pages.CardCount);
            Assert.Empty(pages.Imposed.Problems);
            var found = await Preflight.RunAsync(project, pages, cancel: TestContext.Current.CancellationToken);
            Assert.All(found, f => Assert.Contains(f.Kind, new[] { PreflightKind.PictureLowResolution, PreflightKind.OutlineTooThin }));
        }
    }

    [AvaloniaTheory]
    [InlineData("Letter, cards touching", 215.9, 279.4)]
    [InlineData("A4, cards touching", 210.0, 297.0)]
    public async Task The_pdf_has_the_lengths_cuts_and_marks_the_deck_claims(string name, double width, double height)
    {
        var project = await OpenAsync();
        var setup = project.Document.Current.PrintSetups.Single(s => s.Name == name);
        var pdf = _temp.Sub("deck.pdf");
        var result = await PdfExporter.ExportAsync(project, setup, pdf, cancel: TestContext.Current.CancellationToken);
        Assert.Equal((2, 9), (result.Sheets, result.Cards));
        Assert.Empty(result.FontsMissing);

        using var sheet = Rasterize(pdf);
        Assert.Equal(width, Mm(sheet.Width), 0.1);
        Assert.Equal(height, Mm(sheet.Height), 0.1);

        // Nine 63 × 88 mm cards in the middle of the sheet; the ruler is the first of them.
        var (left, top) = ((width - (3 * 63)) / 2, (height - (3 * 88)) / 2);
        var down = Dark(sheet, x: left + 6.125, y: null, top + 1, top + 87);
        Assert.Equal(80, down[^1].End - down[0].Start, 0.1);
        Assert.Equal(top + 84, down[^1].End, 0.1);
        var across = Dark(sheet, x: null, y: top + 83.875, left + 3, left + 60);
        Assert.Equal(50, across[^1].End - across[0].Start, 0.1);

        // A mark at every cut, 3 mm long, beginning where the 3 mm of bleed ends.
        var cuts = Dark(sheet, x: left - 4.5, y: null, 0, height);
        Assert.Equal(4, cuts.Count);
        Assert.All(cuts.Select((c, i) => (At: (c.Start + c.End) / 2, Belongs: top + (i * 88))), c => Assert.Equal(c.Belongs, c.At, 0.1));
        var mark = Assert.Single(Dark(sheet, x: left, y: null, 0, top - 2));
        Assert.Equal(top - 6, mark.Start, 0.1);
        Assert.Equal(top - 3, mark.End, 0.1);
    }

    private static double Mm(int pixels) => pixels * 25.4 / Dpi;

    // The dark stretches along a line down (x given) or across (y given), in millimetres.
    private static List<(double Start, double End)> Dark(SKBitmap sheet, double? x, double? y, double from, double to)
    {
        static int Pixel(double mm) => (int)(mm * Dpi / 25.4);
        var found = new List<(double Start, double End)>();
        int? start = null;
        for (var at = Pixel(from); at <= Pixel(to); at++)
        {
            var inside = at < Pixel(to) && (x is { } column ? sheet.GetPixel(Pixel(column), at) : sheet.GetPixel(at, Pixel(y!.Value))).Green < 160;
            if (inside)
            {
                start ??= at;
            }
            else if (start is { } first)
            {
                found.Add((Mm(first), Mm(at)));
                start = null;
            }
        }

        return found;
    }

    private async Task<ProjectViewModel> OpenAsync()
    {
        var copy = _temp.Sub("deck");
        var original = Path.Combine(Repo.Root, "print-test", "project");
        foreach (var file in Directory.GetFiles(original, "*", SearchOption.AllDirectories))
        {
            var to = Path.Combine(copy, Path.GetRelativePath(original, file));
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(file, to);
        }

        _vm = new MainWindowViewModel(new FakeDialogs(), new RecentProjects(_temp.Sub("recent.json")));
        await _vm.OpenAsync(copy);
        return _vm.Project!;
    }

    private SKBitmap Rasterize(string pdf)
    {
        var png = _temp.Sub("sheet");
        try
        {
            using var process = Process.Start(new ProcessStartInfo("pdftoppm", $"-r {Dpi} -f 1 -l 1 -png -singlefile \"{pdf}\" \"{png}\""))!;
            process.WaitForExit();
            Assert.Equal(0, process.ExitCode);
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.SkipWhen(Environment.GetEnvironmentVariable("HAMMOCK_REQUIRE_PDF_RASTERIZER") != "1", "pdftoppm isn't installed.");
            throw;
        }

        return SKBitmap.Decode(png + ".png");
    }
}
