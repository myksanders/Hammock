using System.Text.RegularExpressions;
using Hammock.ColourManagement;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Rendering.Tests;

namespace Hammock.Print.Tests;

/// <summary>With a print profile chosen (decision W), the PDF is PDF/X-4 in CMYK (ADR 0040).</summary>
public sealed class PdfXTests : IDisposable
{
    private static readonly byte[] ProfileBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "hammock-test-cmyk.icc"));
    private readonly ReferenceCards.Sources _sources = new();
    private readonly OutputProfile _profile = OutputProfile.Load(ProfileBytes);

    public void Dispose()
    {
        _sources.Dispose();
        _profile.Dispose();
    }

    private PdfReader Print(params Template[] templates) => Print(300, templates);

    private PdfReader Print(int resolution, params Template[] templates)
    {
        var document = new PrintDocument("Reference cards", DateTimeOffset.UnixEpoch, _profile, resolution);
        foreach (var template in templates)
        {
            document.AddCard(CardEvaluator.Evaluate(template, ReferenceCards.Card("Unit", 1)), _sources);
        }

        Assert.True(document.IsPdfX);
        using var output = new MemoryStream();
        document.Save(output);
        return new PdfReader(output.ToArray());
    }

    [Fact]
    public void It_says_it_is_pdf_x_4_and_embeds_the_print_profile_as_its_output_intent()
    {
        var pdf = Print(ReferenceCards.Shapes());

        Assert.Contains(pdf.Objects.Values, o => o.Contains("/GTS_PDFXVersion (PDF/X-4)", StringComparison.Ordinal) && o.Contains("/Trapped /False", StringComparison.Ordinal));
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/Type /OutputIntent /S /GTS_PDFX /OutputConditionIdentifier (Hammock test CMYK)", StringComparison.Ordinal));
        var icc = Regex.Match(pdf.Text, @"/DestOutputProfile (\d+) 0 R").Groups[1].Value;
        Assert.Equal(ProfileBytes, pdf.Streams[int.Parse(icc, System.Globalization.CultureInfo.InvariantCulture)]);
        var xmp = pdf.Streams.Single(s => pdf.Objects[s.Key].Contains("/Subtype /XML", StringComparison.Ordinal)).Value;
        Assert.Contains("<pdfxid:GTS_PDFXVersion>PDF/X-4</pdfxid:GTS_PDFXVersion>", System.Text.Encoding.UTF8.GetString(xmp), StringComparison.Ordinal);
        Assert.All(pdf.Pages, p => Assert.Contains("/Group << /S /Transparency /CS /DeviceCMYK >>", p, StringComparison.Ordinal));
    }

    [Fact]
    public void Ink_adds_up_as_the_pdf_prints_it()
    {
        var inks = new InkUse(_profile);
        var rich = new CmykColour(80, 70, 70, 100);
        Assert.Equal(320, inks.Of(rich), 3);
        Assert.Equal(100, inks.Of(RgbColour.Black), 3); // black ink alone
        var red = _profile.FromSrgb(1, 0, 0);
        Assert.Equal((red.C + red.M + red.Y + red.K) * 100, inks.Of(new RgbColour(255, 0, 0)), 0.5);

        // The heaviest stop counts, for as much of it as shows.
        var end = LengthPoint.Mm(10, 0);
        Assert.Equal(320, inks.Of(new LinearGradient(default, end, [new GradientStop(0, RgbColour.White), new GradientStop(1, rich)])), 3);
        Assert.Equal(160, inks.Of(new LinearGradient(default, end, [new GradientStop(0, RgbColour.White), new GradientStop(1, rich, 0.5)])), 3);
        Assert.Equal(0, inks.Of((Paint?)null));

        // A shadow prints in its own ink, at its strength.
        Assert.Equal(128, inks.Of(new BlendEffect(new FillEffect(LayerPicture.Instance, rich, 0.4), LayerPicture.Instance, LookBlend.Normal, 1)), 3);
    }

    [Fact]
    public void Everything_prints_in_cmyk_with_no_rgb_left_anywhere()
    {
        var pdf = Print(ReferenceCards.Shapes(), ReferenceCards.Pictures());

        Assert.DoesNotContain("/DeviceRGB", pdf.Text, StringComparison.Ordinal);
        Assert.DoesNotMatch(@"(^|\n)[-\d. ]+ (rg|RG)\n", pdf.AllContent);
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/Subtype /Image", StringComparison.Ordinal) && o.Contains("/DeviceCMYK", StringComparison.Ordinal));
    }

    [Fact]
    public void A_shadow_prints_in_its_exact_ink_through_a_soft_mask_and_the_layer_stays_in_vectors()
    {
        var pdf = Print(ReferenceCards.Looks());

        // The orb's shadow in its typed inks at 80 %, and the orb itself filled as a shape, as typed.
        Assert.Contains("1 0.6 0 0.2 k", pdf.AllContent, StringComparison.Ordinal);
        Assert.Contains("/ca 0.8", pdf.Text, StringComparison.Ordinal);
        Assert.Contains("0 0.7 0.9 0 k", pdf.AllContent, StringComparison.Ordinal);
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/SMask << /Type /Mask /S /Luminosity", StringComparison.Ordinal));
        Assert.Equal(2, pdf.Objects.Values.Count(o => o.Contains("/Subtype /Image", StringComparison.Ordinal) && o.Contains("/ColorSpace /DeviceGray /Interpolate", StringComparison.Ordinal)));

        // The star is only blurred: nothing of it stays sharp, so it is a picture, in CMYK like any other.
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/Subtype /Image", StringComparison.Ordinal) && o.Contains("/DeviceCMYK", StringComparison.Ordinal));
        Assert.DoesNotContain("/DeviceRGB", pdf.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Shapes_made_by_a_look_print_as_vectors_in_their_own_inks_with_no_pictures()
    {
        var pdf = Print(ReferenceCards.ShapeLooks());

        Assert.Contains("0 0 1 0 k", pdf.AllContent, StringComparison.Ordinal); // the mat, in yellow ink alone
        Assert.Contains("/ca 0.5", pdf.Text, StringComparison.Ordinal); // at half strength
        Assert.Contains("0 0.7 0.9 0 k", pdf.AllContent, StringComparison.Ordinal); // the ring, as typed
        Assert.DoesNotContain(pdf.Objects.Values, o => o.Contains("/Subtype /Image", StringComparison.Ordinal));
        Assert.DoesNotContain(pdf.Objects.Values, o => o.Contains("/SMask", StringComparison.Ordinal));
    }

    [Fact]
    public void Soft_parts_are_drawn_at_the_print_setups_picture_resolution()
    {
        static int[] Widths(PdfReader pdf) =>
            [.. pdf.Objects.Values.Where(o => o.Contains("/ColorSpace /DeviceGray /Interpolate", StringComparison.Ordinal))
                .Select(o => int.Parse(Regex.Match(o, @"/Width (\d+)").Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Order()];

        var (low, high) = (Widths(Print(150, ReferenceCards.Looks())), Widths(Print(600, ReferenceCards.Looks())));

        Assert.Equal(low.Length, high.Length);
        Assert.All(low.Zip(high), w => Assert.InRange(w.Second, (w.First * 4) - 4, (w.First * 4) + 4));
    }

    [Fact]
    public void Typed_cmyk_keeps_its_inks_and_rgb_goes_through_the_profile()
    {
        // The tilted bar's #C0392B.
        var pdf = Print(ReferenceCards.Shapes());
        var expected = _profile.FromSrgb(0xC0 / 255.0, 0x39 / 255.0, 0x2B / 255.0);

        Assert.Contains("0 0.7 0.9 0 k", pdf.AllContent, StringComparison.Ordinal); // the star, as typed
        Assert.Contains($"{Math.Round(expected.C, 3)} {Math.Round(expected.M, 3)} {Math.Round(expected.Y, 3)} {Math.Round(expected.K, 3)} k".Replace(',', '.'), pdf.AllContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Pure_black_prints_in_black_ink_alone_over_what_is_beneath()
    {
        var black = ReferenceCards.Card(new RectangleLayer(new LayerId(Guid.NewGuid()), "Bar", Transform.Identity, 1, true, false,
            new SolidPaint(RgbColour.Black), null, Length.Millimetre(20), Length.Millimetre(5)));

        var pdf = Print(black);

        Assert.Contains("0 0 0 1 k", pdf.AllContent, StringComparison.Ordinal);
        Assert.Contains(pdf.Objects.Values, o => o.Contains("/OP true /op true /OPM 1", StringComparison.Ordinal));
    }
}
