using System.Diagnostics;
using System.Text;
using Hammock.ColourManagement;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering.Tests;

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
