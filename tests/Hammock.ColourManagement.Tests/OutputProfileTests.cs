namespace Hammock.ColourManagement.Tests;

public sealed class OutputProfileTests : IDisposable
{
    private readonly OutputProfile _profile = OutputProfile.Load(TestProfile("hammock-test-cmyk.icc"));

    public void Dispose() => _profile.Dispose();

    internal static byte[] TestProfile(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", name));

    [Fact]
    public void A_cmyk_print_profile_loads_with_its_name_and_keeps_its_bytes_to_embed()
    {
        Assert.Equal("Hammock test CMYK", _profile.Description);
        Assert.Equal(TestProfile("hammock-test-cmyk.icc"), _profile.Bytes);
    }

    [Theory]
    [InlineData("hammock-test-rgb.icc", ProfileProblem.NotCmyk)]
    [InlineData(null, ProfileProblem.NotAProfile)]
    public void Anything_but_a_cmyk_print_profile_is_refused_saying_why(string? file, ProfileProblem problem)
    {
        var bytes = file is null ? "not a colour profile at all, just words"u8.ToArray() : TestProfile(file);

        var refused = Assert.Throws<ProfileException>(() => OutputProfile.Load(bytes));

        Assert.Equal(problem, refused.Problem);
    }

    [Fact]
    public void White_paper_takes_no_ink_and_greys_print_in_black_ink_only()
    {
        var white = _profile.FromSrgb(1, 1, 1);
        var grey = _profile.FromSrgb(0.5, 0.5, 0.5);

        Assert.True(white.C + white.M + white.Y + white.K < 0.02, $"White takes {white}."); // the invented profile's table is coarse
        Assert.Equal(0, grey.C + grey.M + grey.Y, 1);
        Assert.InRange(grey.K, 0.3, 0.7);
    }

    [Fact]
    public void A_colour_converted_to_ink_looks_the_same_when_shown_again()
    {
        var ink = _profile.FromSrgb(0.8, 0.2, 0.1);

        var (r, g, b) = _profile.ToSrgb(ink);

        Assert.True(ink.M > 0.5 && ink.Y > 0.5 && ink.C < 0.3, $"{ink} isn't a red's inks.");
        Assert.Equal(0.8, r, 1);
        Assert.Equal(0.2, g, 1);
        Assert.Equal(0.1, b, 1);
    }

    [Fact]
    public void Adobe_rgb_green_is_not_srgb_green()
    {
        // The same numbers mean a more saturated green in Adobe RGB's wider space.
        var srgb = _profile.FromSrgb(0, 0.6, 0.3);
        var adobe = _profile.FromAdobeRgb(0, 0.6, 0.3);

        Assert.NotEqual(srgb, adobe);
    }

    [Fact]
    public void Picture_pixels_become_four_inks_each()
    {
        byte[] rgb = [255, 255, 255, 0, 0, 0];
        var cmyk = new byte[8];

        _profile.PicturesToCmyk(rgb, cmyk);

        Assert.Equal(0, cmyk[0] + cmyk[1] + cmyk[2] + cmyk[3]); // white: no ink
        Assert.True(cmyk[7] > 200, $"Black takes {cmyk[7]} of 255 black ink.");
    }

    [Fact]
    public void A_proofed_picture_shows_each_pixel_as_its_inks_will_print()
    {
        byte[] rgb = [255, 255, 255, 0, 0, 0, 0, 255, 0, 200, 40, 30];
        var proofed = new byte[rgb.Length];

        _profile.ProofPictures(rgb, proofed);

        // Each pixel is its CMYK conversion, shown (8-bit lookup tables round a few levels off near black).
        var cmyk = new byte[16];
        _profile.PicturesToCmyk(rgb, cmyk);
        for (var i = 0; i < 4; i++)
        {
            var (r, g, b) = _profile.ToSrgb(new Cmyk(cmyk[i * 4] / 255.0, cmyk[(i * 4) + 1] / 255.0, cmyk[(i * 4) + 2] / 255.0, cmyk[(i * 4) + 3] / 255.0));
            Assert.Equal(r * 255, (double)proofed[i * 3], 4.0);
            Assert.Equal(g * 255, (double)proofed[(i * 3) + 1], 4.0);
            Assert.Equal(b * 255, (double)proofed[(i * 3) + 2], 4.0);
        }

        // In place, and in more than one piece, gives the same.
        var many = Enumerable.Range(0, 10_000).SelectMany(_ => rgb).ToArray();
        _profile.ProofPictures(many, many);
        Assert.Equal(proofed, many[^rgb.Length..]);
    }
}
