using System.Diagnostics;
using System.Text;
using Hammock.ColourManagement;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering;
using Hammock.Rendering.Tests;
using SkiaSharp;

namespace Hammock.Print.Tests;

/// <summary>
/// The plate checks (ADR 0007, from the print spike): a CMYK PDF split into its four inks by Ghostscript, as a press's
/// RIP would, and each ink checked where it matters. Skipped where Ghostscript isn't installed, unless
/// HAMMOCK_REQUIRE_PDF_RASTERIZER=1 (CI's Linux job) requires it.
/// </summary>
public sealed class PlateTests : IDisposable
{
    private const int Dpi = 150;
    private readonly ReferenceCards.Sources _sources = new();
    private readonly OutputProfile _profile = OutputProfile.Load(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "hammock-test-cmyk.icc")));
    private readonly string _folder = Directory.CreateTempSubdirectory("hammock-plates-").FullName;

    public void Dispose()
    {
        _sources.Dispose();
        _profile.Dispose();
        Directory.Delete(_folder, recursive: true);
    }

    private static RectangleLayer Rect(int n, decimal x, decimal y, decimal w, decimal h, Colour colour) =>
        new(new LayerId(Guid.Parse($"01900000-0000-7000-8000-0000000009{n:D2}")), $"Rect {n}",
            Transform.At(Length.Millimetre(x), Length.Millimetre(y)), 1, true, false, new SolidPaint(colour), null,
            Length.Millimetre(w), Length.Millimetre(h));

    [Fact]
    public void Each_ink_lands_on_its_own_plate_and_black_prints_over_what_is_beneath()
    {
        var plates = Separate(ReferenceCards.Card(
            Rect(1, 5, 5, 50, 30, new CmykColour(100, 0, 0, 0)),    // a cyan panel, as typed
            Rect(2, 10, 15, 40, 6, RgbColour.Black),               // a black bar across it: pure black
            Rect(3, 10, 50, 40, 20, new CmykColour(0, 70, 90, 0)), // orange, as typed
            Rect(4, 10, 75, 40, 8, new RgbColour(0x80, 0x80, 0x80)))); // RGB grey, through the profile

        // White paper takes no ink.
        Assert.Equal((0, 0, 0, 0), plates.At(58, 45));

        // Typed CMYK reaches the plates exactly as typed: no black or cyan added to the orange.
        Assert.Equal((0, 179, 229, 0), plates.At(30, 60)); // 70% and 90% of 255
        Assert.Equal((255, 0, 0, 0), plates.At(30, 8));

        // Pure black is black ink alone, printed over the cyan (overprint): no white gap if the plates shift.
        Assert.Equal((255, 0, 0, 255), plates.At(30, 18));

        // RGB grey went through the profile: the invented one prints greys in black alone.
        var grey = plates.At(30, 79);
        Assert.True(grey is { C: < 8, M: < 8, Y: < 8, K: > 80 }, $"Grey printed as {grey}.");
    }

    /// <summary>
    /// The soft proof of layers that blend is what the PDF really gives: its plates from Ghostscript, shown through the same
    /// profile, against Hammock's proof of the same card. A proof that mixed in RGB differs over most of the blends.
    /// </summary>
    [Fact]
    public void Blends_soft_proof_as_their_plates_print() => ProofsAsItPrints(ReferenceCards.Blending(), 0.85);

    /// <summary>
    /// Copies in inks of their own, overlapping and see-through, and pure black among them: each colour of the row is typed in ink but one.
    /// </summary>
    [Theory]
    [InlineData(100)]
    [InlineData(60)]
    public void Copies_soft_proof_as_their_plates_print(int opacity)
    {
        var card = ReferenceCards.OneNode("shape.fill-copies");
        var star = card.Layers[^1].Id;
        var look = card.LookOf(star)!;
        var row = new ColoursSetting([new PlacedColour(0, new CmykColour(0, 70, 90, 0)), new PlacedColour(0.5, RgbColour.Black), new PlacedColour(1, new CmykColour(100, 0, 0, 0))]);
        ProofsAsItPrints(
            card.SetLook(star, look with
            {
                Nodes = [.. look.Nodes.Select(n => n.Kind switch
                {
                    "shape.fill-copies" => n.Set("Colours", row).Set("Opacity", new NumberSetting(opacity)),
                    "shape.make" => n.Set("Size", new LengthSetting(Length.Millimetre(9))),
                    _ => n,
                })],
            }),
            0.7);
    }

    private void ProofsAsItPrints(Template template, double enough)
    {
        var list = CardEvaluator.Evaluate(template, ReferenceCards.Card("Unit", 1));
        var plates = Separate(template);
        using var proofed = SkiaRenderer.Render(list, Dpi, withBleed: true, new Proofed(_sources, new Inks(_profile)));
        using var shown = SKBitmap.FromImage(proofed);
        var printed = new byte[plates.Pixels.Length / 4 * 3];
        _profile.InksToSrgb(plates.Pixels, printed);

        // Ghostscript may round the page a pixel smaller than Hammock does.
        var (width, height) = (plates.Width, plates.Pixels.Length / 4 / plates.Width);
        Assert.InRange(shown.Width - width, 0, 1);
        Assert.InRange(shown.Height - height, 0, 1);
        // Ghostscript draws hard edges where Skia smooths them, so only places without an edge are compared: most of the card.
        var (compared, different) = (0, 0);
        for (var y = 1; y < height - 1; y++)
        {
            for (var x = 1; x < width - 1; x++)
            {
                var at = ((y * width) + x) * 3;
                var around = from dy in Enumerable.Range(-1, 3) from dx in Enumerable.Range(-1, 3) select ((((y + dy) * width) + x + dx) * 3);
                if (around.Any(j => Apart(printed.AsSpan(at, 3), printed.AsSpan(j, 3)) > 12))
                {
                    continue;
                }

                compared++;
                var c = shown.GetPixel(x, y);
                if (Apart(printed.AsSpan(at, 3), [c.Red, c.Green, c.Blue]) > 12)
                {
                    different++;
                }
            }
        }

        Assert.True(compared > width * height * enough, $"Only {compared} of {width * height} pixels could be compared.");
        Assert.True(different < compared * 0.005, $"{different / (double)compared:P2} of the card proofs unlike it prints.");

        static int Apart(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b) => Math.Max(Math.Abs(a[0] - b[0]), Math.Max(Math.Abs(a[1] - b[1]), Math.Abs(a[2] - b[2])));
    }

    private sealed class Inks(OutputProfile profile) : IInks, IColourProof
    {
        public (double C, double M, double Y, double K) InksOf(Colour colour)
        {
            var ink = colour switch
            {
                CmykColour c => new Cmyk((double)c.C / 100, (double)c.M / 100, (double)c.Y / 100, (double)c.K / 100),
                RgbColour { R: 0, G: 0, B: 0 } => new Cmyk(0, 0, 0, 1),
                RgbColour c => profile.FromSrgb(c.R / 255.0, c.G / 255.0, c.B / 255.0),
                _ => throw new NotSupportedException(),
            };
            return (ink.C, ink.M, ink.Y, ink.K);
        }

        public void PictureToInks(ReadOnlySpan<byte> rgb, Span<byte> cmyk) => profile.PicturesToCmyk(rgb, cmyk);

        public void Show(ReadOnlySpan<byte> cmyk, Span<byte> rgb) => profile.InksToSrgb(cmyk, rgb);

        public SKColorF Show(Colour colour, double opacity = 1)
        {
            var (c, m, y, k) = InksOf(colour);
            var (r, g, b) = profile.ToSrgb(new Cmyk(c, m, y, k));
            return new SKColorF((float)r, (float)g, (float)b, (float)opacity);
        }
    }

    private sealed class Proofed(IRenderSources plain, Inks inks) : IRenderSources
    {
        public IColourProof Proof => inks;

        public (IRenderSources Plain, IInks Inks)? InkProof => (plain, inks);

        public SourceImage? Asset(string asset) => plain.Asset(asset);

        public SourceImage? Art(CardId card) => plain.Art(card);

        public LaidOutText? Text(TextOp text) => plain.Text(text);
    }

    private Plates Separate(Template template)
    {
        var pdf = Path.Combine(_folder, "card.pdf");
        var document = new PrintDocument("Plates", DateTimeOffset.UnixEpoch, _profile);
        document.AddCard(CardEvaluator.Evaluate(template, ReferenceCards.Card("Unit", 1)), _sources);
        using (var file = File.Create(pdf))
        {
            document.Save(file);
        }

        // pamcmyk32: the four inks of every pixel, CMYK passed through untouched, overprint honoured as a press does.
        var pam = Path.Combine(_folder, "card.pam");
        if (!Run("gs", $"-q -dNOPAUSE -dBATCH -dSAFER -sDEVICE=pamcmyk32 -r{Dpi} -dOverprint=/enable -o \"{pam}\" \"{pdf}\""))
        {
            Assert.SkipWhen(
                Environment.GetEnvironmentVariable("HAMMOCK_REQUIRE_PDF_RASTERIZER") != "1",
                "Ghostscript (gs) isn't installed to separate the plates.");
            Assert.Fail("Ghostscript is required here (HAMMOCK_REQUIRE_PDF_RASTERIZER=1) and doesn't run.");
        }

        return Plates.Read(File.ReadAllBytes(pam), Template.StandardBleed.Millimetres);
    }

    /// <summary>A Netpbm PAM of CMYK pixels, one byte per ink (255 = solid).</summary>
    private sealed class Plates(int width, byte[] pixels, double bleedMm)
    {
        public byte[] Pixels => pixels;

        public int Width => width;

        public static Plates Read(byte[] file, double bleedMm)
        {
            var end = IndexOf(file, "ENDHDR\n"u8) + "ENDHDR\n".Length;
            var header = Encoding.ASCII.GetString(file, 0, end).Split('\n');
            string Field(string name) => header.Single(l => l.StartsWith(name + " ", StringComparison.Ordinal))[(name.Length + 1)..];
            Assert.Equal("4", Field("DEPTH"));
            Assert.Equal("CMYK", Field("TUPLTYPE"));
            return new Plates(int.Parse(Field("WIDTH"), System.Globalization.CultureInfo.InvariantCulture), file[end..], bleedMm);
        }

        /// <summary>The inks at a point of the card, in millimetres from its trimmed top left corner.</summary>
        public (int C, int M, int Y, int K) At(double xMm, double yMm)
        {
            var x = (int)((xMm + bleedMm) / 25.4 * Dpi);
            var y = (int)((yMm + bleedMm) / 25.4 * Dpi);
            var i = ((y * width) + x) * 4;
            return (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]);
        }

        private static int IndexOf(byte[] data, ReadOnlySpan<byte> value) => data.AsSpan().IndexOf(value);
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
            return false;
        }
    }
}
