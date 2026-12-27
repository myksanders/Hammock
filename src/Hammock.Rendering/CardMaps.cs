using System.Numerics;
using System.Runtime.InteropServices;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>Which way green leans in a normal map: the two habits differ in nothing else.</summary>
public enum NormalStyle
{
    /// <summary>Green is up: Blender, Maya, Cinema 4D, Unity and glTF.</summary>
    OpenGl,

    /// <summary>Green is down: Unreal Engine and 3ds Max.</summary>
    DirectX,
}

/// <summary>
/// One side of a card as a material (ADR 0063): its colours without any light, and how much foil, gloss and height it has at each
/// point, all cut to the card's size and lined up to the pixel. From these follow the pictures a 3D program takes, worked out when asked for.
/// Rows run from the top, as in a picture file.
/// </summary>
public sealed class CardMaps
{
    /// <summary>How rough card stock is, from 0 (a mirror) to 1 (chalk): coated card with a silk finish.</summary>
    public const float PaperRoughness = 0.55f;

    /// <summary>How rough foil is: it mirrors a room softly, as hot-stamped foil does.</summary>
    public const float FoilRoughness = 0.2f;

    /// <summary>How rough varnish is.</summary>
    public const float GlossRoughness = 0.06f;

    private const float PointsPerMillimetre = 72 / 25.4f;
    private const float Rounding = 0.0002f;

    private readonly byte[] _colour;
    private readonly byte[]? _foil;
    private readonly byte[]? _gloss;
    private readonly float[]? _relief;

    private CardMaps(DisplayList list, double dpi, int width, int height, byte[] colour, byte[]? foil, byte[]? gloss, float[]? relief)
    {
        (Size, Dpi, Width, Height) = (list.Size, dpi, width, height);
        Stock = list.Finishes?.Stock ?? ProjectFinishes.Default;
        (_colour, _foil, _gloss, _relief) = (colour, foil, gloss, relief);
    }

    /// <summary>The card's cut size. The pictures start at its top-left corner and may end within a pixel past it.</summary>
    public PhysicalSize Size { get; }

    public double Dpi { get; }

    public int Width { get; }

    public int Height { get; }

    /// <summary>The foil and height the card is finished with.</summary>
    public ProjectFinishes Stock { get; }

    public bool HasFoil => _foil is not null;

    public bool HasGloss => _gloss is not null;

    public bool HasRelief => _relief is not null;

    /// <summary>Whether the foil is one that breaks the light up, so <see cref="FoilPattern"/> and leaning normals say how.</summary>
    public bool HasPattern => HasFoil && Stock.Foil == FoilKind.Holographic;

    /// <summary>Its colours as printed, before any metal tints them.</summary>
    internal byte[] Ink => _colour;

    /// <summary>Draws <paramref name="list"/> at <paramref name="dpi"/> as an export of the card without its bleed is.</summary>
    public static CardMaps Draw(DisplayList list, double dpi, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        using var ink = SkiaRenderer.Render(list, dpi, withBleed: false, new Plain(sources, false));
        var (width, height) = (ink.Width, ink.Height);
        var rgba = Read<byte>(ink, SKColorType.Rgba8888, 4);
        var colour = new byte[width * height * 3];
        Bands.For(width, height, (from, to) =>
        {
            for (var i = from * width; i < to * width; i++)
            {
                (colour[i * 3], colour[(i * 3) + 1], colour[(i * 3) + 2]) = (rgba[i * 4], rgba[(i * 4) + 1], rgba[(i * 4) + 2]);
            }
        });

        var steps = list.Finishes is null ? null : FinishPictures.Steps(list);
        return new CardMaps(list, dpi, width, height, colour, Mask(Finish.Foil), Mask(Finish.Gloss), Relief());

        byte[]? Mask(Finish finish)
        {
            if (steps is null || !FinishPictures.Brings(list.Ops, finish))
            {
                return null;
            }

            using var picture = Finished(finish, SKColorType.Rgba8888, new Plain(sources, false));
            var pixels = Read<byte>(picture, SKColorType.Rgba8888, 4);
            var mask = new byte[width * height];
            for (var i = 0; i < mask.Length; i++)
            {
                mask[i] = pixels[(i * 4) + 3];
            }

            return mask;
        }

        float[]? Relief()
        {
            if (steps is null || !FinishPictures.Brings(list.Ops, Finish.Height))
            {
                return null;
            }

            using var picture = Finished(Finish.Height, SKColorType.RgbaF16, new Plain(sources, true));
            var amounts = Read<Half>(picture, SKColorType.AlphaF16, 1);
            var relief = new float[width * height];
            for (var i = 0; i < relief.Length; i++)
            {
                relief[i] = Math.Clamp((float)amounts[i], 0, 1);
            }

            return relief;
        }

        SKImage Finished(Finish finish, SKColorType type, IRenderSources plain)
        {
            var info = new SKImageInfo(width, height, type, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
            using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException($"Can't make a {width}×{height} picture.");
            surface.Canvas.Clear(SKColors.Transparent);
            surface.Canvas.Scale((float)(dpi / 72));
            FinishPictures.Draw(surface.Canvas, steps, finish, plain);
            return surface.Snapshot();
        }
    }

    /// <summary>
    /// The card's colours, three bytes a pixel, tinted by the foil's metal where it is foil: what is printed over foil is the colour the metal
    /// mirrors in. <paramref name="withPattern"/> tints holographic foil with its rainbow too.
    /// </summary>
    public byte[] BaseColour(bool withPattern)
    {
        if (_foil is null || (Stock.Foil == FoilKind.Holographic && !withPattern))
        {
            return _colour;
        }

        var colour = new byte[_colour.Length];
        var metal = FinishLights.Metal(Stock);
        var pattern = withPattern && HasPattern;
        EachPixel((i, mm, reach) =>
        {
            var tint = _foil[i] == 0 ? Vector3.One : Vector3.Lerp(Vector3.One, pattern ? Rainbow(mm, reach) : metal, _foil[i] / 255f);
            for (var c = 0; c < 3; c++)
            {
                colour[(i * 3) + c] = (byte)MathF.Round(_colour[(i * 3) + c] * tint[c]);
            }
        });
        return colour;
    }

    /// <summary>How much of the card is metal, a byte a pixel.</summary>
    public byte[] Metallic() => _foil ?? new byte[Width * Height];

    /// <summary>How much clear, shiny varnish it has, a byte a pixel.</summary>
    public byte[] ClearCoat() => _gloss ?? new byte[Width * Height];

    /// <summary>
    /// How rough it is, a byte a pixel. <paramref name="withGloss"/> has varnish in it, for a material without a clear coat of its own; without,
    /// it is what lies under the varnish.
    /// </summary>
    public byte[] Roughness(bool withGloss)
    {
        var rough = new byte[Width * Height];
        var cracks = HasPattern && Stock.Pattern == Model.Templates.FoilPattern.Cracked;
        EachPixel((i, mm, _) =>
        {
            var foil = _foil is null ? 0 : _foil[i] / 255f;
            var level = float.Lerp(PaperRoughness, FoilRoughness, foil);
            if (cracks && foil > 0)
            {
                level += 0.25f * foil * FacetAt(mm).Edge;
            }

            level = float.Lerp(level, GlossRoughness, withGloss && _gloss is not null ? _gloss[i] / 255f : 0);
            rough[i] = (byte)MathF.Round(255 * level);
        });
        return rough;
    }

    /// <summary>How far it stands up, from flat to the project's full height, in 65,536 steps, so slopes don't show as stairs.</summary>
    public ushort[] Relief()
    {
        var steps = new ushort[Width * Height];
        if (_relief is not null)
        {
            for (var i = 0; i < steps.Length; i++)
            {
                steps[i] = (ushort)MathF.Round(_relief[i] * ushort.MaxValue);
            }
        }

        return steps;
    }

    /// <summary>
    /// Which way each point faces, three bytes a pixel: the slopes of the relief at its real height, and with
    /// <paramref name="withPattern"/> the way each facet of holographic foil leans, which is what makes it glitter.
    /// </summary>
    public byte[] Normals(NormalStyle style, bool withPattern)
    {
        var normals = new byte[Width * Height * 3];
        var facets = withPattern && HasPattern;
        var steep = (float)(Stock.Height.Millimetres * Dpi / 25.4); // a full rise from one pixel to the next, as a slope
        EachPixel((i, mm, _) =>
        {
            var lean = _relief is null ? Vector2.Zero : steep * Slope(_relief, i % Width, i / Width);
            if (facets && _foil![i] > 0)
            {
                var facet = FacetAt(mm);
                lean += _foil[i] / 255f * new Vector2(facet.LeanX, facet.LeanY);
            }

            // Uphill to the right faces left. Rows run down, so uphill along them faces up.
            var normal = Vector3.Normalize(new Vector3(-lean.X, style == NormalStyle.OpenGl ? lean.Y : -lean.Y, 1));
            for (var c = 0; c < 3; c++)
            {
                normals[(i * 3) + c] = (byte)MathF.Round(((normal[c] / 2) + 0.5f) * 255, MidpointRounding.AwayFromZero);
            }
        });
        return normals;
    }

    /// <summary>
    /// How steeply the relief rises to the right and upwards at each point, exact enough for varnish to mirror: red and green of four numbers a pixel.
    /// The relief is softened by <paramref name="softness"/> first, as no die presses a perfectly sharp edge; a mirror would show every step of the drawing.
    /// Blue is how many millimetres it lies below what is <paramref name="around"/> it, less than nothing where it stands out: hollows get less light.
    /// </summary>
    internal Half[] Slopes(Length softness, Length around)
    {
        var slopes = new Half[Width * Height * 4];
        var relief = _relief is null ? null : Softened(_relief, softness.Millimetres * Dpi / 25.4);
        var level = _relief is null ? null : Softened(_relief, around.Millimetres * Dpi / 25.4);
        var steep = (float)(Stock.Height.Millimetres * Dpi / 25.4);
        EachPixel((i, _, _) =>
        {
            // Heights come in steps of a two-thousandth. A slope no steeper than those is a flat place, not a scratch.
            var rise = relief is null ? Vector2.Zero : Slope(relief, i % Width, i / Width);
            var lean = steep * new Vector2(MathF.CopySign(MathF.Max(MathF.Abs(rise.X) - Rounding, 0), rise.X), MathF.CopySign(MathF.Max(MathF.Abs(rise.Y) - Rounding, 0), rise.Y));
            var hollow = relief is null ? 0 : (level![i] - relief[i]) * (float)Stock.Height.Millimetres;
            (slopes[i * 4], slopes[(i * 4) + 1], slopes[(i * 4) + 2], slopes[(i * 4) + 3]) = ((Half)lean.X, (Half)(-lean.Y), (Half)hollow, Half.One);
        });
        return slopes;
    }

    private float[] Softened(float[] relief, double sigma)
    {
        if (sigma < 0.3)
        {
            return relief;
        }

        // What lies outside the card counts for nothing, rather than as flat: the second number is how much was inside.
        var pixels = new Vector4[relief.Length];
        for (var i = 0; i < pixels.Length; i++)
        {
            pixels[i] = new Vector4(relief[i], 1, 0, 0);
        }

        FineBlur.Apply(pixels, Width, Height, sigma, sigma);
        var soft = new float[relief.Length];
        for (var i = 0; i < soft.Length; i++)
        {
            soft[i] = pixels[i].X / pixels[i].Y;
        }

        return soft;
    }

    /// <summary>The rainbow of holographic foil, three bytes a pixel: what to tint its metal with.</summary>
    public byte[] FoilPattern()
    {
        var pattern = new byte[Width * Height * 3];
        EachPixel((i, mm, reach) =>
        {
            var tint = HasPattern ? Rainbow(mm, reach) : Vector3.One;
            for (var c = 0; c < 3; c++)
            {
                pattern[(i * 3) + c] = (byte)MathF.Round(tint[c] * 255);
            }
        });
        return pattern;
    }

    /// <summary><paramref name="corners"/>, or as round as a card of <paramref name="size"/> can be.</summary>
    public static Length Radius(PhysicalSize size, Length corners)
    {
        var most = Length.FromEmu((size.Width < size.Height ? size.Width : size.Height).Emu / 2);
        return corners > most ? most : corners < Length.Zero ? Length.Zero : corners;
    }

    /// <summary>White on the card and black outside its corners, cut to <paramref name="radius"/>, a byte a pixel.</summary>
    public byte[] Outline(Length radius)
    {
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Gray8, SKAlphaType.Opaque)) ?? throw new InvalidOperationException($"Can't make a {Width}×{Height} picture.");
        surface.Canvas.Clear(SKColors.Black);
        surface.Canvas.Scale((float)(Dpi / 72));
        using var white = new SKPaint { Color = SKColors.White, IsAntialias = true };
        var round = (float)Radius(Size, radius).Points;

        // Straight sides to the end of the last pixel, which the card may not fill, or a line of grey would edge it.
        var (right, bottom) = ((float)(Width * 72 / Dpi), (float)(Height * 72 / Dpi));
        surface.Canvas.DrawRoundRect(SKRect.Create(right, bottom), round, round, white);
        using var picture = surface.Snapshot();
        return Read<byte>(picture, SKColorType.Gray8, 1);
    }

    // How much higher the next pixel is, right and down.
    private Vector2 Slope(float[] relief, int x, int y)
    {
        var (left, right) = (Math.Max(x - 1, 0), Math.Min(x + 1, Width - 1));
        var (up, down) = (Math.Max(y - 1, 0), Math.Min(y + 1, Height - 1));
        return new Vector2(
            right > left ? (relief[(y * Width) + right] - relief[(y * Width) + left]) / (right - left) : 0,
            down > up ? (relief[(down * Width) + x] - relief[(up * Width) + x]) / (down - up) : 0);
    }

    // The foil at a point, in millimetres from the card's middle: averaged over its pixel when it is finer.
    private Facet FacetAt(Vector2 mm)
    {
        var pitch = (float)(25.4 / Dpi);
        var samples = FoilFacets.Samples(Stock.Pattern, 1 / pitch);
        if (samples == 1)
        {
            return FoilFacets.At(Stock.Pattern, mm.X, mm.Y);
        }

        var (leanX, leanY, edge) = (0f, 0f, 0f);
        for (var part = 0; part < samples * samples; part++)
        {
            var facet = FoilFacets.At(Stock.Pattern, mm.X + (pitch * Within(part % samples)), mm.Y + (pitch * Within(part / samples)));
            (leanX, leanY, edge) = (leanX + facet.LeanX, leanY + facet.LeanY, edge + facet.Edge);
        }

        var all = samples * samples;
        return new Facet(0, leanX / all, leanY / all, edge / all);

        float Within(int sample) => ((sample + 0.5f) / samples) - 0.5f;
    }

    private Vector3 Rainbow(Vector2 mm, float reach)
    {
        var pitch = (float)(25.4 / Dpi);
        var samples = FoilFacets.Samples(Stock.Pattern, 1 / pitch);
        var tint = Vector3.Zero;
        for (var part = 0; part < samples * samples; part++)
        {
            var at = mm + (pitch * new Vector2((((part % samples) + 0.5f) / samples) - 0.5f, (((part / samples) + 0.5f) / samples) - 0.5f));
            tint += FinishLights.Holographic(Stock.Pattern, FoilFacets.At(Stock.Pattern, at.X, at.Y), at, reach);
        }

        return tint / (samples * samples);
    }

    // Each pixel with where its middle lies, in millimetres from the card's, and how far that is from the corners.
    private void EachPixel(Action<int, Vector2, float> draw)
    {
        var middle = new Vector2((float)Size.Width.Points, (float)Size.Height.Points) / (2 * PointsPerMillimetre);
        var (reach, pitch) = (middle.Length(), (float)(25.4 / Dpi));
        Bands.For(Width, Height, (from, to) =>
        {
            for (var y = from; y < to; y++)
            {
                for (var x = 0; x < Width; x++)
                {
                    draw((y * Width) + x, (pitch * new Vector2(x + 0.5f, y + 0.5f)) - middle, reach);
                }
            }
        });
    }

    private static T[] Read<T>(SKImage image, SKColorType type, int channels)
        where T : struct
    {
        var pixels = new T[image.Width * image.Height * channels];
        var info = new SKImageInfo(image.Width, image.Height, type, type == SKColorType.Gray8 ? SKAlphaType.Opaque : SKAlphaType.Premul, type == SKColorType.Gray8 ? null : SKColorSpace.CreateSrgb());
        var handle = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            return image.ReadPixels(info, handle.AddrOfPinnedObject(), info.RowBytes, 0, 0) ? pixels : throw new InvalidOperationException("Can't read a card's picture.");
        }
        finally
        {
            handle.Free();
        }
    }

    // The card's own colours and pictures, without a proof or a sheen.
    private sealed class Plain(IRenderSources sources, bool fine) : IRenderSources
    {
        public LaidOutText? Text(TextOp text) => sources.Text(text);

        public SourceImage? Asset(string asset) => sources.Asset(asset);

        public SourceImage? Art(CardId card) => sources.Art(card);

        // Kept looks are bytes.
        public LookPictures? Looks => fine ? null : sources.Looks;

        public bool InHalfFloats => fine;
    }
}
