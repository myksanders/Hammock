using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Draws a look's <see cref="Effect"/> node by node into pictures of one area at one resolution (ADR 0047): each
/// node's inputs are drawn first, then the node works on their pixels, with a Skia filter, an SkSL shader or plain
/// arithmetic. Every picture is the same size, so nodes combine pixel for pixel. Sizes in the effect are points in the
/// layer's space, turned into pixels here, so the same look comes out at every resolution.
/// </summary>
public sealed class EffectRaster : IDisposable
{
    private static readonly SKColorSpace Srgb = SKColorSpace.CreateSrgb();

    private readonly IReadOnlyList<DrawOp> _layer;
    private readonly RectD _area;
    private readonly IRenderSources _sources;
    private readonly Dictionary<Effect, SKImage> _done = [];

    private EffectRaster(IReadOnlyList<DrawOp> layer, RectD area, double pixelsPerPoint, IRenderSources sources)
    {
        _layer = layer;
        _area = area;
        _sources = sources;
        (Width, Height) = EffectPictures.Pixels(area, pixelsPerPoint);

        // The pixel size is whole, so the scale is fitted to it: the picture covers the area exactly.
        (ScaleX, ScaleY) = (Width / area.Width, Height / area.Height);
    }

    /// <summary>The pictures' size in pixels.</summary>
    public int Width { get; }

    public int Height { get; }

    /// <summary>Pixels per point, across and down.</summary>
    public double ScaleX { get; }

    public double ScaleY { get; }

    /// <summary>Pixels per point for sizes that have no direction, such as a blur's radius.</summary>
    public double Scale => Math.Sqrt(ScaleX * ScaleY);

    public IRenderSources Sources => _sources;

    /// <summary>What the layer draws, for nodes that need its outline.</summary>
    public IReadOnlyList<DrawOp> LayerOps => _layer;

    /// <summary>The area the pictures cover, in the layer's points.</summary>
    public RectD Area => _area;

    /// <summary>
    /// <paramref name="layer"/> drawn through <paramref name="effect"/> into a transparent picture of
    /// <paramref name="area"/> (points, in the layer's space) at <paramref name="pixelsPerPoint"/>.
    /// </summary>
    public static SKImage Render(Effect effect, IReadOnlyList<DrawOp> layer, RectD area, double pixelsPerPoint, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(layer);
        ArgumentNullException.ThrowIfNull(sources);
        using var raster = new EffectRaster(layer, area, pixelsPerPoint, sources);

        // Pictures between nodes are half floats, so slopes, blurs and levels don't band; the result is bytes again,
        // as every other picture drawn is.
        var image = raster.Image(effect);
        var info = new SKImageInfo(raster.Width, raster.Height, SKColorType.Rgba8888, SKAlphaType.Premul, Srgb);
        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException($"Can't make a {raster.Width}×{raster.Height} picture.");
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawImage(image, 0, 0);
        return surface.Snapshot();
    }

    public void Dispose()
    {
        foreach (var image in _done.Values)
        {
            image.Dispose();
        }

        _done.Clear();
    }

    /// <summary>The picture <paramref name="effect"/> gives, drawn once however many nodes use it.</summary>
    public SKImage Image(Effect effect)
    {
        if (!_done.TryGetValue(effect, out var image))
        {
            image = EffectNodes.Draw(this, effect);
            _done[effect] = image;
        }

        return image;
    }

    /// <summary>A new picture of the area, drawn by <paramref name="draw"/> on a canvas in pixels, starting transparent.</summary>
    public SKImage Paint(Action<SKCanvas> draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        var info = new SKImageInfo(Width, Height, SKColorType.RgbaF16, SKAlphaType.Premul, Srgb);
        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException($"Can't make a {Width}×{Height} picture.");
        surface.Canvas.Clear(SKColors.Transparent);
        draw(surface.Canvas);
        return surface.Snapshot();
    }

    /// <summary>The layer as it draws without its look.</summary>
    public SKImage Layer() => Paint(canvas =>
    {
        ToPoints(canvas);
        SkiaRenderer.Draw(canvas, _layer, _sources);
    });

    /// <summary>Sets <paramref name="canvas"/> to draw in the layer's points, as the picture's pixels lie over them.</summary>
    public void ToPoints(SKCanvas canvas)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        canvas.Scale((float)ScaleX, (float)ScaleY);
        canvas.Translate((float)-_area.X, (float)-_area.Y);
    }

    /// <summary>The matrix from the layer's points to the picture's pixels.</summary>
    public SKMatrix PointsToPixels =>
        SKMatrix.CreateScale((float)ScaleX, (float)ScaleY).PreConcat(SKMatrix.CreateTranslation((float)-_area.X, (float)-_area.Y));

    /// <summary><paramref name="input"/> drawn through <paramref name="paint"/>, at the same place.</summary>
    public SKImage Through(SKImage input, SKPaint paint) => Paint(canvas => canvas.DrawImage(input, 0, 0, paint));
}
