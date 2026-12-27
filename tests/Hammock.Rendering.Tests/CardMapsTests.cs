using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;
using static Hammock.Rendering.Tests.FinishedCards;

namespace Hammock.Rendering.Tests;

/// <summary>A card as a material and an object for a 3D program (ADR 0063), on a card of 20 × 30 mm.</summary>
public sealed class CardMapsTests
{
    [Fact]
    public void The_maps_line_up_with_a_PNG_export_and_have_its_colours_where_there_is_no_foil()
    {
        var card = Card(ProjectFinishes.Default with { Foil = FoilKind.Gold }, Box(3.33m, 4, 7.77m, 8, Red, Gloss), Box(4, 18, 11, 9, new RgbColour(0x20, 0x60, 0x90), Raised), Box(12, 4, 6, 6, Red, Foil));
        var maps = CardMaps.Draw(card, 237, NoSources.Instance);
        using var export = SKBitmap.FromImage(SkiaRenderer.Render(card, 237, withBleed: false, NoSources.Instance));

        Assert.Equal((export.Width, export.Height), (maps.Width, maps.Height));
        var (colour, metal) = (maps.BaseColour(withPattern: true), maps.Metallic());
        var foil = 0;
        for (var i = 0; i < metal.Length; i++)
        {
            var there = export.GetPixel(i % maps.Width, i / maps.Width);
            if (metal[i] > 0)
            {
                foil++;
                continue;
            }

            Assert.Equal((there.Red, there.Green, there.Blue), Pixel(colour, i));
        }

        Assert.InRange(foil, 50 * 50, 58 * 58); // 6 mm at 9.33 pixels each
        Assert.Equal(export.Width * export.Height, maps.Relief().Length);
        Assert.Equal(export.Width * export.Height * 3, maps.Normals(NormalStyle.OpenGl, true).Length);
        Assert.Equal(export.Width * export.Height, maps.Roughness(true).Length);
        Assert.Equal(export.Width * export.Height, maps.Outline(Mm(3)).Length);
    }

    [Fact]
    public void Foil_is_metal_in_its_own_colour_tinted_by_the_ink_over_it()
    {
        var maps = Maps(ProjectFinishes.Default with { Foil = FoilKind.Gold }, Box(2, 2, 8, 8, RgbColour.White, Foil), Box(2, 12, 8, 8, Red, Foil));
        var (bare, inked, paper) = (At(maps, 6, 6), At(maps, 6, 16), At(maps, 15, 6));

        Assert.Equal((255, 255, 0), (maps.Metallic()[bare], maps.Metallic()[inked], maps.Metallic()[paper]));
        Assert.Equal((255, 204, 102), Pixel(maps.BaseColour(true), bare));
        Assert.Equal((0xC0, 0x26, 0x0D), Pixel(maps.BaseColour(true), inked));
        Assert.Equal((255, 255, 255), Pixel(maps.BaseColour(true), paper));
        Assert.True(maps.Roughness(true)[bare] < maps.Roughness(true)[paper]);
    }

    [Fact]
    public void Gloss_is_smooth_in_roughness_only_where_the_material_has_no_clear_coat_of_its_own()
    {
        var maps = Maps(ProjectFinishes.Default, Box(2, 2, 8, 8, Red, Gloss));
        var (glossy, paper) = (At(maps, 6, 6), At(maps, 15, 6));

        Assert.Equal((255, 0), (maps.ClearCoat()[glossy], maps.ClearCoat()[paper]));
        Assert.Equal(maps.Roughness(false)[paper], maps.Roughness(false)[glossy]);
        Assert.Equal(maps.Roughness(false)[paper], maps.Roughness(true)[paper]);
        Assert.InRange(maps.Roughness(true)[glossy], 1, 30);
        Assert.Equal(0, maps.Metallic()[glossy]);
    }

    [Theory]
    [InlineData(NormalStyle.OpenGl)]
    [InlineData(NormalStyle.DirectX)]
    public void Raised_parts_slope_outwards_as_steeply_as_their_height_says(NormalStyle style)
    {
        var maps = Maps(ProjectFinishes.Default with { Height = Mm(0.8m) }, Box(5, 5, 10, 20, Red, Raised));
        var (normals, relief) = (maps.Normals(style, withPattern: true), maps.Relief());
        var up = style == NormalStyle.OpenGl ? 1 : -1;

        Assert.True(Toward(5, 15).X < -0.2, "the left edge faces left");
        Assert.True(Toward(15, 15).X > 0.2, "the right edge faces right");
        Assert.True(Toward(10, 5).Y * up > 0.2, "the top edge faces up");
        Assert.True(Toward(10, 25).Y * up < -0.2, "the bottom edge faces down");
        Assert.Equal((128, 128, 255), Pixel(normals, At(maps, 10, 15))); // flat on top
        Assert.Equal((128, 128, 255), Pixel(normals, At(maps, 1, 1))); // and on the card

        // Everywhere the slope of the 16-bit heights, at 0.8 mm for white and a tenth of a millimetre a pixel.
        for (var y = 1; y < maps.Height - 1; y += 3)
        {
            for (var x = 1; x < maps.Width - 1; x++)
            {
                var i = (y * maps.Width) + x;
                var (across, down) = (8.0 * (relief[i + 1] - relief[i - 1]) / 2 / 65535, 8.0 * (relief[i + maps.Width] - relief[i - maps.Width]) / 2 / 65535);
                var long_ = Math.Sqrt((across * across) + (down * down) + 1);
                var (r, g, b) = Pixel(normals, i);
                Assert.Equal(-across / long_, (r / 127.5) - 1, 0.01);
                Assert.Equal(up * down / long_, (g / 127.5) - 1, 0.01);
                Assert.Equal(1 / long_, (b / 127.5) - 1, 0.01);
            }
        }

        (double X, double Y) Toward(double x, double y)
        {
            var (r, g, _) = Pixel(normals, At(maps, x, y));
            return ((r / 127.5) - 1, (g / 127.5) - 1);
        }
    }

    /// <summary>A long gentle slope through a look inside a look: in bytes it would be 256 stairs at most.</summary>
    [Fact]
    public void Heights_have_far_finer_steps_than_a_colour()
    {
        var slope = new StepFinish(null, null, new BlurEffect(new FillEffect(LayerPicture.Instance, RgbColour.White, 1), Mm(9)));
        var looked = new EffectOp(Transform.Identity, 1, [Box(5, 5, 10, 20, Red)], LayerPicture.Instance) { Finish = slope };

        var steps = Maps(ProjectFinishes.Default, looked).Relief().Distinct().Count();

        Assert.InRange(steps, 1000, 65536);
    }

    /// <summary>A blur that spreads as Skia's does, which draws the same look on screen: a height map has the slope the canvas shows.</summary>
    [Theory]
    [InlineData(0.2)]
    [InlineData(0.9)]
    [InlineData(2.6)]
    [InlineData(17.3)]
    [InlineData(55)]
    public void The_fine_blur_is_a_Gaussian(double sigma)
    {
        const int Width = 401;
        const int Height = 150; // turned, wider than what is blurred side by side
        var line = new System.Numerics.Vector4[Width * Height];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 200; x < Width; x++)
            {
                line[(y * Width) + x] = System.Numerics.Vector4.One;
            }
        }

        var across = line.ToArray();
        FineBlur.Apply(across, Width, Height, sigma, 0);
        var turned = new System.Numerics.Vector4[line.Length];
        for (var i = 0; i < line.Length; i++)
        {
            turned[(i % Width * Height) + (i / Width)] = line[i];
        }

        var down = turned.ToArray();
        FineBlur.Apply(down, Height, Width, 0, sigma);

        for (var x = 0; x < 300; x++)
        {
            // How much of a Gaussian about this pixel lies on the white half, summed over its pixels.
            var (white, all) = (0.0, 0.0);
            for (var at = x - 400; at <= x + 400; at++)
            {
                var weight = Math.Exp(-(at - x) * (at - x) / (2 * sigma * sigma));
                all += weight;
                white += at is >= 200 and < Width ? weight : 0;
            }

            Assert.Equal(white / all, across[(3 * Width) + x].X, sigma < 1 ? 0.025 : 0.008);
            Assert.Equal(across[(3 * Width) + x].W, down[(x * Height) + 3].W, 1e-4);
        }
    }

    [Fact]
    public void Facets_of_holographic_foil_lean_and_have_colours_and_plain_paper_beside_them_does_not()
    {
        var holographic = ProjectFinishes.Default with { Foil = FoilKind.Holographic, Pattern = FoilPattern.Cracked };
        var maps = Maps(holographic, Box(0, 0, 10, 30, RgbColour.White, Foil));
        var (normals, pattern, clean) = (maps.Normals(NormalStyle.OpenGl, true), maps.FoilPattern(), maps.BaseColour(withPattern: false));

        Assert.True(maps.HasPattern);
        Assert.True(Left(normals).Distinct().Count() > 5);
        Assert.True(Left(pattern).Distinct().Count() > 100);
        Assert.All(Left(clean), c => Assert.Equal((255, 255, 255), c)); // the ink alone, for a material that makes its own rainbow
        Assert.NotEqual(clean, maps.BaseColour(withPattern: true));
        Assert.All(Enumerable.Range(0, 300).Select(y => Pixel(normals, At(maps, 15, y / 10.0))), n => Assert.Equal((128, 128, 255), n));
        Assert.All(maps.Normals(NormalStyle.OpenGl, withPattern: false).Chunk(3), n => Assert.Equal([128, 128, 255], n));

        IEnumerable<(byte, byte, byte)> Left(byte[] rgb) => Enumerable.Range(0, 300).Select(y => Pixel(rgb, At(maps, 5, y / 10.0)));
    }

    [Fact]
    public void The_opacity_map_is_black_only_outside_the_rounded_corners()
    {
        var maps = Maps(null);
        var outline = maps.Outline(Mm(3));

        Assert.Equal(0, outline[0]);
        Assert.Equal(0, outline[^1]);
        Assert.Equal(255, outline[At(maps, 1.2, 1.2)]);
        Assert.Equal(255, outline[At(maps, 10, 0)]);
        Assert.Equal(255, outline[At(maps, 0, 15)]);
        Assert.Equal(255, outline[At(maps, 10, 29.95)]);
        Assert.Equal((600 - (100 * (4 - Math.PI) * 9 / 100)) * 100, outline.Sum(o => o / 255.0), 60.0);
        Assert.All(maps.Outline(Length.Zero), o => Assert.Equal(255, o));
    }

    [Fact]
    public void A_card_without_finishes_is_flat_paper()
    {
        var maps = Maps(null, Box(2, 2, 8, 8, Red));

        Assert.False(maps.HasFoil || maps.HasGloss || maps.HasRelief || maps.HasPattern);
        Assert.All(maps.Metallic(), m => Assert.Equal(0, m));
        Assert.All(maps.Relief(), h => Assert.Equal(0, h));
        Assert.Single(maps.Roughness(true).Distinct());
    }

    [Fact]
    public void Numbers_come_back_from_a_PNG_as_they_went_in()
    {
        var random = new Random(5);
        var rgb = new byte[37 * 23 * 3];
        random.NextBytes(rgb);
        for (var i = 0; i < 37 * 9; i++)
        {
            rgb[i] = (byte)(i / 3); // some that filters make short
        }

        using (var picture = SKBitmap.Decode(PngFiles.Encode(rgb, 37, 23, 3, 300)))
        {
            Assert.Equal(rgb, picture.Pixels.SelectMany(p => (byte[])[p.Red, p.Green, p.Blue]));
        }

        var grey = rgb[..(37 * 23)];
        using (var picture = SKBitmap.Decode(PngFiles.Encode(grey, 37, 23, 1, 300)))
        {
            Assert.Equal(grey, picture.Pixels.Select(p => p.Red));
        }

        var heights = Enumerable.Range(0, 37 * 23).Select(i => (ushort)(i * 77)).ToArray();
        Assert.Equal(heights, Greys16(PngFiles.Encode(heights, 37, 23, 300), 37, 23));
    }

    // Skia reads 16 bits as 8, so by hand, as the PNG specification says.
    private static ushort[] Greys16(byte[] png, int width, int height)
    {
        Assert.Equal((16, 0), (png[24], png[25])); // depth and kind
        var (at, packed) = (8, new MemoryStream());
        while (at < png.Length)
        {
            var length = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(at));
            if (png.AsSpan(at + 4, 4).SequenceEqual("IDAT"u8))
            {
                packed.Write(png, at + 8, length);
            }

            at += 12 + length;
        }

        packed.Position = 0;
        using var zip = new ZLibStream(packed, CompressionMode.Decompress);
        var (row, above, greys) = (new byte[width * 2], new byte[width * 2], new List<ushort>());
        for (var y = 0; y < height; y++)
        {
            var filter = zip.ReadByte();
            zip.ReadExactly(row);
            for (var i = 0; i < row.Length; i++)
            {
                var (left, up, corner) = (i > 1 ? row[i - 2] : 0, (int)above[i], i > 1 ? above[i - 2] : 0);
                var guess = left + up - corner;
                var nearest = ((int[])[left, up, corner]).MinBy(v => Math.Abs(v - guess));
                row[i] += (byte)(filter switch { 0 => 0, 1 => left, 2 => up, 4 => nearest, _ => throw new InvalidOperationException() });
            }

            greys.AddRange(Enumerable.Range(0, width).Select(x => BinaryPrimitives.ReadUInt16BigEndian(row.AsSpan(x * 2))));
            row.CopyTo(above, 0);
        }

        return [.. greys];
    }
}
