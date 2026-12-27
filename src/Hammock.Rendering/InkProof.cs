using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model;
using Hammock.Model.Templates;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>A print profile's colour rules, for proofing layers that blend (ADR 0051): what the PDF writes, and how ink looks.</summary>
public interface IInks
{
    /// <summary>The inks <paramref name="colour"/> prints in, each 0 to 1.</summary>
    (double C, double M, double Y, double K) InksOf(Colour colour);

    /// <summary>A picture's sRGB pixels (3 bytes each) as inks (4 bytes each), as the PDF embeds it.</summary>
    void PictureToInks(ReadOnlySpan<byte> rgb, Span<byte> cmyk);

    /// <summary>Inks (4 bytes a pixel) as they look, in sRGB (3 bytes a pixel).</summary>
    void Show(ReadOnlySpan<byte> cmyk, Span<byte> rgb);
}

/// <summary>Which inks a drawing in plates holds.</summary>
internal enum InkPlate
{
    /// <summary>Cyan, magenta and yellow, as the red, green and blue they leave: no ink is white.</summary>
    Colours,

    /// <summary>Black, as grey: no ink is white.</summary>
    Black,
}

/// <summary>
/// Soft-proofs drawing steps that blend. A print PDF mixes layers ink by ink, which can look quite unlike mixing them in RGB
/// (ADR 0051), so they are drawn as inks too: once as the light cyan, magenta and yellow leave, once as the light black
/// leaves. PDF's modes are defined on just those amounts, so Skia's work as they are. The two are then put together and
/// shown through the profile.
/// </summary>
internal static class InkProof
{
    /// <summary>
    /// Draws <paramref name="ops"/> on white paper filling the canvas's clip. <paramref name="plain"/> are the sources
    /// without a proof: pictures in their own colours.
    /// </summary>
    public static void Draw(SKCanvas canvas, IReadOnlyList<DrawOp> ops, IRenderSources plain, IInks inks)
    {
        var clip = canvas.DeviceClipBounds;
        if (clip.Width <= 0 || clip.Height <= 0)
        {
            return;
        }

        using var colours = Plate(InkPlate.Colours);
        using var black = Plate(InkPlate.Black);
        using var shown = Together(colours, black, inks);
        var saved = canvas.Save();
        canvas.ResetMatrix();
        canvas.DrawImage(shown, clip.Left, clip.Top);
        canvas.RestoreToCount(saved);

        SKBitmap Plate(InkPlate plate)
        {
            var bitmap = new SKBitmap(new SKImageInfo(clip.Width, clip.Height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb()));
            using var on = new SKCanvas(bitmap);
            on.Clear(SKColors.White);
            on.SetMatrix(SKMatrix.CreateTranslation(-clip.Left, -clip.Top).PreConcat(canvas.TotalMatrix));

            // Bare paper isn't something to blend with: as on a PDF's page, a layer over it keeps its own colour.
            var card = on.SaveLayer();
            SkiaRenderer.Draw(on, ops, new PlateSources(plain, inks, plate));
            on.RestoreToCount(card);
            return bitmap;
        }
    }

    private static SKImage Together(SKBitmap colours, SKBitmap black, IInks inks)
    {
        var (width, height) = (colours.Width, colours.Height);
        var result = new SKBitmap(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Opaque, SKColorSpace.CreateSrgb()));
        var (from, dark, to) = (colours.GetPixels(), black.GetPixels(), result.GetPixels());
        var (fromRow, darkRow, toRow) = (colours.RowBytes, black.RowBytes, result.RowBytes);
        Parallel.For(0, height, () => (C: new byte[width * 4], K: new byte[width * 4], Ink: new byte[width * 4], Rgb: new byte[width * 3]), (y, _, row) =>
        {
            Marshal.Copy(from + (nint)((long)y * fromRow), row.C, 0, row.C.Length);
            Marshal.Copy(dark + (nint)((long)y * darkRow), row.K, 0, row.K.Length);
            for (var i = 0; i < row.Ink.Length; i += 4)
            {
                row.Ink[i] = (byte)(255 - row.C[i]);
                row.Ink[i + 1] = (byte)(255 - row.C[i + 1]);
                row.Ink[i + 2] = (byte)(255 - row.C[i + 2]);
                row.Ink[i + 3] = (byte)(255 - row.K[i]);
            }

            inks.Show(row.Ink, row.Rgb);
            for (var x = 0; x < width; x++)
            {
                (row.C[x * 4], row.C[(x * 4) + 1], row.C[(x * 4) + 2], row.C[(x * 4) + 3]) = (row.Rgb[x * 3], row.Rgb[(x * 3) + 1], row.Rgb[(x * 3) + 2], 255);
            }

            Marshal.Copy(row.C, 0, to + (nint)((long)y * toRow), row.C.Length);
            return row;
        }, _ => { });
        result.SetImmutable();
        var image = SKImage.FromBitmap(result);
        result.Dispose(); // the picture keeps the pixels it shares
        return image;
    }
}

/// <summary>Sources that give every colour and picture as one plate's inks.</summary>
internal sealed class PlateSources(IRenderSources plain, IInks inks, InkPlate plate) : IRenderSources, IColourProof
{
    // Pictures as inks, kept while the picture and the profile are: card art is big, and the canvas redraws often.
    private static readonly ConditionalWeakTable<IInks, ConditionalWeakTable<SourceImage, SourceImage>[]> Kept = [];

    private readonly ConditionalWeakTable<SourceImage, SourceImage> _pictures = Kept.GetValue(inks, _ => [[], []])[(int)plate];

    /// <summary>The same sources in the colours the design has.</summary>
    public IRenderSources Plain => plain;

    public InkPlate Plate => plate;

    public IColourProof Proof => this;

    public LaidOutText? Text(TextOp text) => plain.Text(text);

    public SourceImage? Asset(string asset) => Inked(plain.Asset(asset));

    public SourceImage? Art(CardId card) => Inked(plain.Art(card));

    public SKColorF Show(Colour colour, double opacity = 1)
    {
        var (c, m, y, k) = inks.InksOf(colour);
        var a = (float)Math.Clamp(opacity, 0, 1);
        return plate == InkPlate.Colours
            ? new SKColorF((float)(1 - c), (float)(1 - m), (float)(1 - y), a)
            : new SKColorF((float)(1 - k), (float)(1 - k), (float)(1 - k), a);
    }

    private SourceImage? Inked(SourceImage? picture) =>
        picture is null ? null : _pictures.GetValue(picture, p => p with { Image = Inked(p.Image) });

    /// <summary>A picture in its own colours, as this plate's inks.</summary>
    public SKImage Inked(SKImage picture)
    {
        var info = new SKImageInfo(picture.Width, picture.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
        using var bitmap = new SKBitmap(info);
        if (!picture.ReadPixels(info, bitmap.GetPixels(), info.RowBytes, 0, 0))
        {
            throw new InvalidOperationException($"Can't read the pixels of a {picture.Width}×{picture.Height} picture.");
        }

        var pixels = bitmap.GetPixelSpan();
        var (rgb, ink) = (new byte[info.Width * 3], new byte[info.Width * 4]);
        for (var y = 0; y < info.Height; y++)
        {
            var row = pixels.Slice(y * info.RowBytes, info.Width * 4);
            for (var x = 0; x < info.Width; x++)
            {
                row.Slice(x * 4, 3).CopyTo(rgb.AsSpan(x * 3, 3));
            }

            inks.PictureToInks(rgb, ink);
            for (var i = 0; i < row.Length; i += 4)
            {
                if (plate == InkPlate.Colours)
                {
                    (row[i], row[i + 1], row[i + 2]) = ((byte)(255 - ink[i]), (byte)(255 - ink[i + 1]), (byte)(255 - ink[i + 2]));
                }
                else
                {
                    row[i] = row[i + 1] = row[i + 2] = (byte)(255 - ink[i + 3]);
                }
            }
        }

        return SKImage.FromBitmap(bitmap);
    }

    /// <summary>
    /// A layer through its look, in the parts the PDF writes it in: what is one colour in that colour's inks, the layer
    /// as it is, and anything else worked out in the design's colours and turned into inks as a picture.
    /// </summary>
    public void DrawLook(SKCanvas canvas, Effect effect, IReadOnlyList<DrawOp> layer)
    {
        var parts = EffectParts.Of(effect);
        foreach (var under in parts.Under)
        {
            Soft(under);
        }

        if (parts.Layer)
        {
            var saved = canvas.Save();
            if (parts.Clip is { } cut)
            {
                using var path = LookShapes.Path(cut, layer, this);
                canvas.ClipPath(path, antialias: true);
            }

            SkiaRenderer.DrawWhole(canvas, layer, this);
            canvas.RestoreToCount(saved);
        }

        foreach (var over in parts.Over)
        {
            Soft(over);
        }

        void Soft(Effect part) => SkiaRenderer.DrawThrough(canvas, part, layer, this, inOwnColours: part is not FillEffect && !EffectParts.IsShapes(part));
    }
}
