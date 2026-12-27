using System.Diagnostics;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Printing;
using Hammock.Model.Units;
using Hammock.Print.Imposition;
using Hammock.Rendering;
using Hammock.Rendering.Tests;
using SkiaSharp;

namespace Hammock.Print.Tests;

/// <summary>
/// A printed card looks as it does on screen: the PDF, turned back into pixels by a PDF rasterizer (Poppler's
/// pdftoppm, or Ghostscript), is compared with the screen renderer's picture of the same card. Only edges, which each
/// smooths its own way, and CMYK colours, which each shows its own way, may differ.
/// </summary>
public sealed class PrintedLikeTheScreenTests : IDisposable
{
    private const int Dpi = 150;
    private readonly ReferenceCards.Sources _sources = new();
    private readonly string _folder = Directory.CreateTempSubdirectory("hammock-print-").FullName;

    public void Dispose()
    {
        _sources.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    [Fact]
    public void Shapes_gradients_dashes_and_opacity_print_as_they_show() => Check(ReferenceCards.Shapes());

    [Fact]
    public void Pictures_in_every_fit_clipping_and_placeholders_print_as_they_show() => Check(ReferenceCards.Pictures());

    [Fact]
    public void Looks_print_as_they_show_with_their_soft_parts_as_pictures() => Check(ReferenceCards.Looks());

    [Fact]
    public void Blend_modes_print_as_they_show() => Check(ReferenceCards.Blending());

    [Fact]
    public void Pixel_art_prints_as_it_shows() => Check(ReferenceCards.PixelArt());

    [Fact]
    public void Shapes_made_by_looks_print_as_they_show() => Check(ReferenceCards.ShapeLooks());

    [Theory]
    [InlineData("shape.copies")]
    [InlineData("points.edge")]
    [InlineData("points.vary")]
    [InlineData("shape.fill-copies")]
    [InlineData("picture.copies")]
    [InlineData("shape.dashes")]
    [InlineData("shape.roughen")]
    public void Copies_at_points_print_as_they_show(string kind) => Check(ReferenceCards.OneNode(kind));

    [Fact]
    public void A_card_with_its_rules_applied_prints_as_it_shows() => Check(ReferenceCards.Variants(), "Spell");

    [Fact]
    public void Text_and_its_symbols_tinted_or_not_print_as_they_show()
    {
        // Laid-out text is outlines from Hammock.Text (checked there); these stand in for its letters and symbols.
        var ink = new RgbColour(0xC0, 0x39, 0x2B);
        var drawing = new ValueList<DrawOp>(
        [
            new ShapeOp(Transform.Identity, 1, new EllipseOutline(Length.Point(20), Length.Point(20)),
                new RadialGradient(new LengthPoint(Length.Point(10), Length.Point(10)), Length.Point(10),
                    [new GradientStop(0, RgbColour.White), new GradientStop(1, new RgbColour(0x2D, 0x9C, 0xDB))]), null),
            new ShapeOp(Transform.Identity, 0.5, new RectangleOutline(Length.Point(10), Length.Point(10), Length.Zero), new SolidPaint(RgbColour.Black), null),
        ]);
        InlineSymbol Symbol(string? asset, bool tint) =>
            new("S", asset, asset is null ? drawing : default, Length.Point(20), Length.Point(20), SymbolPlacement.Baseline, 1, tint);
        PlacedSymbol At(InlineSymbol symbol, decimal x) =>
            new(symbol, Length.Point(x), Length.Point(40), Length.Point(24), Length.Point(24), ink);

        var laid = new LaidOutText([new InkedOutline(ReferenceCards.Star(8, FillRule.NonZero), new CmykColour(0, 0, 0, 100))], 1, false, false)
        {
            Symbols = [At(Symbol("icons/gem.png", false), 0), At(Symbol("icons/gem.png", true), 30), At(Symbol(null, false), 60), At(Symbol(null, true), 90)],
        };
        var text = TextOp.Of(Transform.At(Length.Millimetre(5), Length.Millimetre(10)), RichText.Of("★"), TextStyle.Default, Length.Millimetre(50), Length.Millimetre(40))
            with { Stroke = new Stroke(new SolidPaint(ink), Length.Point(3), LineJoin.Round) };
        var list = new DisplayList(new PhysicalSize(Length.Millimetre(63), Length.Millimetre(88)), Length.Millimetre(3), [text]);

        Check(list, new WithText(_sources, laid));
    }

    private void Check(Template template, string type = "Unit") =>
        Check(CardEvaluator.Evaluate(template, ReferenceCards.Card(type, 1)), _sources);

    private void Check(DisplayList list, IRenderSources sources)
    {
        var pdf = Path.Combine(_folder, "card.pdf");
        var document = new PrintDocument("Check", DateTimeOffset.UnixEpoch);
        document.AddCard(list, sources);
        using (var file = File.Create(pdf))
        {
            document.Save(file);
        }

        using var screen = SkiaRenderer.Render(list, Dpi, withBleed: true, sources);
        Compare(pdf, screen);
    }

    [Fact]
    public void A_sheet_of_cards_with_their_marks_prints_as_the_preview_shows_it()
    {
        // Cards apart, so each shows some bleed, and backs, so the mirrored sheet is checked as well.
        var setup = PrintSetup.Starting[1] with { Spacing = CardSpacing.Gaps, Backs = BackPrinting.LongEdge };
        var (front, back) = (CardEvaluator.Evaluate(ReferenceCards.Shapes(), ReferenceCards.Card("Unit", 1)),
            CardEvaluator.Evaluate(ReferenceCards.Variants(), ReferenceCards.Card("Spell", 1)));
        CheckSheets(Imposer.Impose(setup, [.. Enumerable.Repeat(new ImposedCard(front.Size, front.Bleed, true), 4)]), front, back);
    }

    [Fact]
    public void Sideways_cards_turned_to_fit_the_sheet_print_as_the_preview_shows_them()
    {
        var setup = PrintSetup.Starting[1] with { Spacing = CardSpacing.Gaps, Backs = BackPrinting.LongEdge };
        var (front, back) = (CardEvaluator.Evaluate(ReferenceCards.Shapes(), ReferenceCards.Card("Unit", 1)),
            CardEvaluator.Evaluate(ReferenceCards.Variants(), ReferenceCards.Card("Spell", 1)));
        var sideways = new PhysicalSize(front.Size.Height, front.Size.Width);
        var imposed = Imposer.Impose(setup, [.. Enumerable.Repeat(ImposedCard.Of(front, back, sideways), 2)]);
        Assert.All(imposed.Sheets.SelectMany(s => s.Slots), s => Assert.NotEqual(SlotTurn.None, s.Turn));
        CheckSheets(imposed, front, back);
    }

    private void CheckSheets(Imposed imposed, DisplayList front, DisplayList back)
    {
        DisplayList Side(Sheet sheet) => sheet.Side == SheetSide.Front ? front : back;

        foreach (var sheet in imposed.Sheets)
        {
            var pdf = Path.Combine(_folder, $"sheet-{sheet.Side}.pdf");
            var document = new PrintDocument("Check", DateTimeOffset.UnixEpoch);
            document.AddSheet(sheet, _ => Side(sheet), _sources);
            using (var file = File.Create(pdf))
            {
                document.Save(file);
            }

            using var screen = SheetRenderer.Render(sheet, _ => Side(sheet), _sources, Dpi);
            Compare(pdf, screen);
        }
    }

    // The PDF turned into pixels, against the screen's picture of the same thing.
    private void Compare(string pdf, SKImage screen)
    {
        using var printed = Rasterize(pdf);
        using var shown = SKBitmap.FromImage(screen);
        Assert.Equal((shown.Width, shown.Height), (printed.Width, printed.Height));

        var (different, total) = (0, shown.Width * shown.Height);
        for (var y = 0; y < shown.Height; y++)
        {
            for (var x = 0; x < shown.Width; x++)
            {
                var (a, b) = (shown.GetPixel(x, y), printed.GetPixel(x, y));
                var most = Math.Max(Math.Abs(a.Red - b.Red), Math.Max(Math.Abs(a.Green - b.Green), Math.Abs(a.Blue - b.Blue)));
                if (most > 40)
                {
                    different++;
                }
            }
        }

        // Edges (a pixel or so around each shape) and nothing else: measured at about 2–3% on these cards.
        Assert.True(different < total * 0.05, $"{different} of {total} pixels differ: more than the edges of the shapes.");
    }

    private SKBitmap Rasterize(string pdf)
    {
        var png = Path.Combine(_folder, "printed");
        if (Run("pdftoppm", $"-r {Dpi} -png -singlefile \"{pdf}\" \"{png}\"") || Run("gs", $"-q -dNOPAUSE -dBATCH -sDEVICE=png16m -r{Dpi} -o \"{png}.png\" \"{pdf}\""))
        {
            return SKBitmap.Decode(png + ".png");
        }

        Assert.SkipWhen(
            Environment.GetEnvironmentVariable("HAMMOCK_REQUIRE_PDF_RASTERIZER") != "1",
            "No PDF rasterizer (pdftoppm or gs) is installed.");
        Assert.Fail("A PDF rasterizer is required here (HAMMOCK_REQUIRE_PDF_RASTERIZER=1), and neither pdftoppm nor gs runs.");
        return null!;
    }

    private sealed class WithText(IRenderSources pictures, LaidOutText laid) : IRenderSources
    {
        public LaidOutText? Text(TextOp text) => laid;

        public SourceImage? Asset(string asset) => pictures.Asset(asset);

        public SourceImage? Art(Model.CardId card) => pictures.Art(card);
    }

    private static bool Run(string program, string arguments)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(program, arguments) { RedirectStandardError = true, RedirectStandardOutput = true });
            if (process is null)
            {
                return false;
            }

            process.WaitForExit();
            return process.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false; // not installed
        }
    }
}
