using System.Numerics;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Space;

/// <summary>
/// One side of a card ready to be drawn in 3D (ADR 0064): its <see cref="CardMaps"/> as pictures a graphics card can take. It never changes, so
/// it may be made in the background and drawn on another thread.
/// </summary>
public sealed class CardFace : IDisposable
{
    // Fine enough for the smallest glitter, whatever the card's own pictures are drawn at.
    private const double FacetDpi = 500;

    private static readonly Length EdgeSoftness = Length.Millimetre(0.04m);
    private static readonly Length Around = Length.Millimetre(0.45m);

    private static readonly Lock Kept = new();
    private static (FoilPattern Pattern, PhysicalSize Size, Picture Facets)? _facets;

    private CardFace(ProjectFinishes stock, bool holographic, Picture colour, Picture finish, Picture slope, Picture facets)
    {
        (Stock, IsHolographic) = (stock, holographic);
        (Colour, Finish, Slope, Facets) = (colour, finish, slope, facets);
    }

    internal ProjectFinishes Stock { get; }

    internal bool IsHolographic { get; }

    internal Picture Colour { get; }

    internal Picture Finish { get; }

    internal Picture Slope { get; }

    internal Picture Facets { get; }

    /// <summary>A side with nothing on it.</summary>
    public static CardFace Blank(ProjectFinishes stock)
    {
        ArgumentNullException.ThrowIfNull(stock);
        return new CardFace(stock, false, Picture.Of([255, 255, 255, 255], 1, 1), Picture.Of([0, 0, 0, 255], 1, 1), Picture.Level(), Picture.Of([128, 128, 0, 255], 1, 1));
    }

    public static CardFace Of(CardMaps maps)
    {
        ArgumentNullException.ThrowIfNull(maps);
        var (width, height) = (maps.Width, maps.Height);
        var (ink, foil, gloss) = (maps.Ink, maps.Metallic(), maps.ClearCoat());
        var colour = new byte[width * height * 4];
        var finish = new byte[width * height * 4];
        Bands.For(width, height, (from, to) =>
        {
            for (var i = from * width; i < to * width; i++)
            {
                (colour[i * 4], colour[(i * 4) + 1], colour[(i * 4) + 2], colour[(i * 4) + 3]) = (ink[i * 3], ink[(i * 3) + 1], ink[(i * 3) + 2], 255);
                (finish[i * 4], finish[(i * 4) + 1], finish[(i * 4) + 3]) = (foil[i], gloss[i], 255);
            }
        });
        return new CardFace(
            maps.Stock,
            maps.HasPattern,
            Picture.Of(colour, width, height),
            maps.HasFoil || maps.HasGloss ? Picture.Of(finish, width, height) : Picture.Of([0, 0, 0, 255], 1, 1),
            maps.HasRelief ? Picture.Of(maps.Slopes(EdgeSoftness, Around), width, height) : Picture.Level(),
            maps.HasPattern && maps.Stock.Pattern != FoilPattern.Plain ? FacetsOf(maps.Stock.Pattern, maps.Size) : Picture.Of([128, 128, 0, 255], 1, 1));
    }

    /// <summary>The pictures may still be on their way to the screen, so they are let go once nothing holds them.</summary>
    public void Dispose()
    {
        Colour.Dispose();
        Finish.Dispose();
        Slope.Dispose();
    }

    // The same for every card on the same foil, so the last is kept.
    private static Picture FacetsOf(FoilPattern pattern, PhysicalSize size)
    {
        lock (Kept)
        {
            if (_facets is { } kept && kept.Pattern == pattern && kept.Size == size)
            {
                return kept.Facets;
            }

            var made = MakeFacets(pattern, size);
            _facets = (pattern, size, made);
            return made;
        }
    }

    private static Picture MakeFacets(FoilPattern pattern, PhysicalSize size)
    {
        var pitch = (float)(25.4 / FacetDpi);
        var (wide, high) = ((float)size.Width.Millimetres, (float)size.Height.Millimetres);
        var (width, height) = ((int)MathF.Ceiling(wide / pitch), (int)MathF.Ceiling(high / pitch));
        var pixels = new byte[width * height * 4];
        Bands.For(width, height, (from, to) =>
        {
            for (var y = from; y < to; y++)
            {
                for (var x = 0; x < width; x++)
                {
                    var facet = FoilFacets.At(pattern, ((x + 0.5f) * wide / width) - (wide / 2), ((y + 0.5f) * high / height) - (high / 2));
                    var p = ((y * width) + x) * 4;

                    // Rows run down and the card's up is up.
                    (pixels[p], pixels[p + 1], pixels[p + 2], pixels[p + 3]) = (Level(facet.LeanX), Level(-facet.LeanY), (byte)(255 * facet.Edge), 255);
                }
            }
        });
        return Picture.Of(pixels, width, height);

        static byte Level(float lean) => (byte)Math.Clamp(MathF.Round(128 + (lean * 255)), 0, 255);
    }

    /// <summary>A picture whose numbers reach the shader as they are.</summary>
    internal sealed class Picture : IDisposable
    {
        private static readonly SKSamplingOptions OnGraphicsCard = new(8);
        private static readonly SKSamplingOptions OnProcessor = new(SKFilterMode.Linear);

        private readonly SKImage _image;

        private Picture(SKImage image)
        {
            _image = image;
            Near = image.ToRawShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, OnProcessor);
            Tilted = image.ToRawShader(SKShaderTileMode.Clamp, SKShaderTileMode.Clamp, OnGraphicsCard);
        }

        public float[] Size => [_image.Width, _image.Height];

        /// <summary>For the processor, which can't smooth a picture drawn at a slant.</summary>
        public SKShader Near { get; }

        public SKShader Tilted { get; }

        public static Picture Of(byte[] rgba, int width, int height) => Of<byte>(rgba, width, height, SKColorType.Rgba8888);

        public static Picture Of(Half[] rgba, int width, int height) => Of(rgba, width, height, SKColorType.RgbaF16);

        public static Picture Level() => Of([Half.Zero, Half.Zero, Half.Zero, Half.One], 1, 1);

        public void Dispose()
        {
            Near.Dispose();
            Tilted.Dispose();
            _image.Dispose();
        }

        private static Picture Of<T>(T[] pixels, int width, int height, SKColorType type)
            where T : unmanaged
        {
            var info = new SKImageInfo(width, height, type, SKAlphaType.Opaque);
            var bytes = System.Runtime.InteropServices.MemoryMarshal.AsBytes<T>(pixels);
            return new Picture(SKImage.FromPixelCopy(info, bytes, info.RowBytes));
        }
    }
}
