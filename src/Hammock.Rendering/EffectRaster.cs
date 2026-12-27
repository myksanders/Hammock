using System.Diagnostics;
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
    private readonly Dictionary<Effect, Node> _done = [];
    private IRenderSources _sources;
    private CancellationToken _cancel;
    private readonly Dictionary<Effect, TimeSpan> _elsewhere = [];
    private LayerBoxes? _boxes;
    private long _inputTicks;

    /// <summary>
    /// A raster for <paramref name="layer"/> over <paramref name="area"/>, whose node pictures are kept from one
    /// <see cref="Render(Effect, IRenderSources)"/> to the next: changing a light then draws the light and what follows
    /// it, not the distances before it.
    /// </summary>
    internal EffectRaster(IReadOnlyList<DrawOp> layer, RectD area, double pixelsPerPoint, IRenderSources sources)
    {
        _layer = layer;
        _area = area;
        _sources = SettledSources.Of(sources);
        Geometry = new LookGeometry(layer, sources);
        (Width, Height) = EffectPictures.Pixels(area, pixelsPerPoint);

        // The pixel size is whole, so the scale is fitted to it: the picture covers the area exactly.
        (ScaleX, ScaleY) = (Width / area.Width, Height / area.Height);
    }

    // A raster of the same layer over another area, for a node that looks elsewhere in its input.
    private EffectRaster(EffectRaster from, RectD area, int width, int height)
    {
        _layer = from._layer;
        _area = area;
        _sources = from._sources;
        _cancel = from._cancel;
        _boxes = from._boxes;
        Geometry = from.Geometry;
        (Width, Height) = (width, height);
        (ScaleX, ScaleY) = (width / area.Width, height / area.Height);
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

    /// <summary>The boxes of what the layer draws and of its outline, which gradients, turns and streaks are about.</summary>
    public LayerBoxes Boxes => _boxes ??= EffectPictures.Boxes(_layer, _sources) ?? new LayerBoxes(_area);

    /// <summary>The shapes and points of the look, with those worked out before.</summary>
    internal LookGeometry Geometry { get; }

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
        return raster.Render(effect, sources);
    }

    /// <summary>
    /// The layer drawn through <paramref name="effect"/>, using the node pictures this raster still has. Those the effect
    /// has no use for are freed. <paramref name="sources"/> must draw the layer as the ones before did.
    /// </summary>
    /// <remarks>
    /// Cancelled between nodes: what was drawn by then stays for the next render, so stopping loses little.
    /// </remarks>
    internal SKImage Render(Effect effect, IRenderSources sources, CancellationToken cancel = default)
    {
        _sources = SettledSources.Of(sources);
        Geometry.Sources = sources;
        _cancel = cancel;
        if (_done.Count > 0)
        {
            var wanted = EffectTree.All(effect);
            foreach (var (gone, node) in _done.Where(d => !wanted.Contains(d.Key)).ToList())
            {
                _done.Remove(gone);
                node.Image.Dispose();
            }

            foreach (var gone in _elsewhere.Keys.Where(e => !wanted.Contains(e)).ToList())
            {
                _elsewhere.Remove(gone);
            }
        }

        // Pictures between nodes are half floats, so slopes, blurs and levels don't band; the result is bytes again,
        // as every other picture drawn is, unless someone asked for the finer steps.
        var image = Image(effect);
        var info = new SKImageInfo(Width, Height, sources.InHalfFloats ? SKColorType.RgbaF16 : SKColorType.Rgba8888, SKAlphaType.Premul, Srgb);
        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException($"Can't make a {Width}×{Height} picture.");
        surface.Canvas.Clear(SKColors.Transparent);
        surface.Canvas.DrawImage(image, 0, 0);
        return surface.Snapshot();
    }

    public void Dispose()
    {
        foreach (var node in _done.Values)
        {
            node.Image.Dispose();
        }

        _done.Clear();
    }

    /// <summary>How long each node took to draw its own picture, not counting the nodes before it.</summary>
    internal IReadOnlyDictionary<Effect, TimeSpan> Times
    {
        get
        {
            var times = _done.ToDictionary(d => d.Key, d => d.Value.Time);
            foreach (var (effect, time) in _elsewhere)
            {
                times[effect] = times.GetValueOrDefault(effect) + time;
            }

            return times;
        }
    }

    /// <summary>The memory the kept node pictures take: four half floats a pixel.</summary>
    internal long Bytes => 8L * Width * Height * _done.Count;

    private readonly record struct Node(SKImage Image, TimeSpan Time);

    /// <summary>The picture <paramref name="effect"/> gives, drawn once however many nodes use it.</summary>
    public SKImage Image(Effect effect)
    {
        if (_done.TryGetValue(effect, out var done))
        {
            return done.Image;
        }

        _cancel.ThrowIfCancellationRequested();

        // A node asks for its inputs' pictures while it draws: their time is theirs, not its own.
        var outer = _inputTicks;
        _inputTicks = 0;
        var start = Stopwatch.GetTimestamp();
        SKImage image;
        try
        {
            image = EffectNodes.Draw(this, effect);
        }
        catch (OperationCanceledException)
        {
            _inputTicks = 0;
            throw;
        }

        var total = Stopwatch.GetTimestamp() - start;
        _done[effect] = new Node(image, Stopwatch.GetElapsedTime(0, total - _inputTicks));
        _inputTicks = outer + total;
        return image;
    }

    /// <summary>
    /// The picture <paramref name="effect"/> gives over another area, <paramref name="width"/> × <paramref name="height"/> pixels:
    /// for a node whose result here takes from elsewhere in its input. What a node gives then never depends on how much of the
    /// layer is being drawn. The caller disposes it; it isn't kept, but the time it takes counts for the nodes that drew it.
    /// </summary>
    public SKImage Elsewhere(Effect effect, RectD area, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var start = Stopwatch.GetTimestamp();
        try
        {
            using var other = new EffectRaster(this, area, width, height);
            var image = other.Image(effect);
            foreach (var (drawn, time) in other.Times)
            {
                _elsewhere[drawn] = _elsewhere.GetValueOrDefault(drawn) + time;
            }

            other._done.Remove(effect);
            return image;
        }
        finally
        {
            _inputTicks += Stopwatch.GetTimestamp() - start;
        }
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

    /// <summary>As <see cref="Paint"/>, in bytes: several times as fast for much drawing that later nodes don't take apart.</summary>
    public SKImage PaintBytes(Action<SKCanvas> draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        using var surface = SKSurface.Create(new SKImageInfo(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul, Srgb))
            ?? throw new InvalidOperationException($"Can't make a {Width}×{Height} picture.");
        surface.Canvas.Clear(SKColors.Transparent);
        draw(surface.Canvas);
        return surface.Snapshot();
    }

    /// <summary>
    /// As <see cref="Paint"/>, for work where each pixel depends only on the same pixel of the inputs: the rows are shared
    /// between cores, each drawing <paramref name="draw"/> on its own band. It may be called on several threads at once.
    /// </summary>
    public SKImage PaintPixels(Action<SKCanvas> draw)
    {
        ArgumentNullException.ThrowIfNull(draw);
        var info = new SKImageInfo(Width, Height, SKColorType.RgbaF16, SKAlphaType.Premul, Srgb);
        using var pixels = SKData.Create(info.BytesSize64);
        var start = pixels.Data;
        Bands.For(Width, Height, (from, to) =>
        {
            using var surface = SKSurface.Create(info.WithSize(Width, to - from), start + (nint)((long)from * info.RowBytes), info.RowBytes)
                ?? throw new InvalidOperationException($"Can't make a {Width}×{Height} picture.");
            surface.Canvas.Clear(SKColors.Transparent);
            surface.Canvas.Translate(0, -from);
            draw(surface.Canvas);
        });
        return SKImage.FromPixels(info, pixels, info.RowBytes) ?? throw new InvalidOperationException($"Can't make a {Width}×{Height} picture.");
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
