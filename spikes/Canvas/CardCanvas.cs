using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Rendering.SceneGraph;
using Avalonia.Skia;
using Hammock.Spikes.TextLayout.Render;
using SkiaSharp;

namespace Hammock.Spikes.Canvas;

/// <summary>What part of the card grid is on screen: <see cref="Center"/> in points, <see cref="Zoom"/> in screen units per point.</summary>
public readonly record struct Camera(SKPoint Center, double Zoom);

/// <summary>
/// The card grid. Layout is in physical units (points); the camera maps it to the screen. Drawing happens
/// on Avalonia's render thread straight onto its Skia canvas; the UI thread only moves the camera.
/// </summary>
public sealed class CardCanvas(ThumbnailCache cache, FrameLog log) : Control
{
    private readonly ThumbnailCache _cache = cache;
    private readonly FrameLog _log = log;

    public const int Columns = 20;
    public static readonly float GapPt = 4 * CardTemplate.MmToPt;
    public static readonly SKSize Card = CardTemplate.CardSize;

    private static readonly SKColor Background = new(0x2b, 0x2b, 0x2b);
    private static readonly SKColor Placeholder = new(0x44, 0x44, 0x44);

    public Camera Camera { get; set; }

    /// <summary>Which scenario phase frames belong to (-1 = not measured).</summary>
    public int Phase { get; set; } = -1;

    /// <summary>True if the last frame was drawn by the graphics card (set by the render thread).</summary>
    public bool? GpuAccelerated { get; private set; }

    /// <summary>The graphics backend and chip, e.g. "OpenGL: ANGLE (NVIDIA, …)" (set by the render thread).</summary>
    public string? GpuName { get; private set; }

    /// <summary>Screen pixels per Avalonia unit (Windows display scaling), seen by the render thread.</summary>
    public double PixelScale { get; private set; } = 1;

    public static SKSize WorldSize(int cards)
    {
        var rows = (cards + Columns - 1) / Columns;
        return new SKSize(Columns * (Card.Width + GapPt) - GapPt, rows * (Card.Height + GapPt) - GapPt);
    }

    public static SKPoint CardOrigin(int i) => new(i % Columns * (Card.Width + GapPt), i / Columns * (Card.Height + GapPt));

    public override void Render(DrawingContext context) => context.Custom(new DrawGrid(this, new Rect(Bounds.Size), Camera, Phase));

    private sealed class DrawGrid(CardCanvas owner, Rect bounds, Camera camera, int phase) : ICustomDrawOperation
    {
        public Rect Bounds => bounds;

        public bool HitTest(Point p) => false;

        public bool Equals(ICustomDrawOperation? other) => false;

        public void Dispose()
        {
        }

        public void Render(ImmediateDrawingContext context)
        {
            var lease = context.TryGetFeature<ISkiaSharpApiLeaseFeature>();
            if (lease is null)
            {
                return;
            }

            var start = Stopwatch.GetTimestamp();
            using var skia = lease.Lease();
            var canvas = skia.SkCanvas;
            owner.GpuAccelerated = skia.GrContext is not null;
            if (owner.GpuName is null && skia.GrContext is { } gr)
            {
                owner.GpuName = gr.Backend + (gr.Backend == GRBackend.OpenGL && GpuInfo.OpenGlRenderer() is { } name ? ": " + name : "");
            }

            var pixelScale = canvas.TotalMatrix.ScaleX;
            owner.PixelScale = pixelScale;
            var cache = owner._cache;
            cache.BeginFrame();

            canvas.Save();
            canvas.ClipRect(new SKRect(0, 0, (float)bounds.Width, (float)bounds.Height));
            canvas.Clear(Background);

            var zoom = (float)camera.Zoom;
            var originX = (float)bounds.Width / 2 - camera.Center.X * zoom;
            var originY = (float)bounds.Height / 2 - camera.Center.Y * zoom;
            var cardW = Card.Width * zoom;
            var cardH = Card.Height * zoom;
            var tier = ThumbnailCache.TierFor(cardW * pixelScale);
            var vectors = skia.GrContext is not null && cardW * pixelScale > ThumbnailCache.VectorAbovePx;
            if (vectors)
            {
                tier = ThumbnailCache.VectorStandInTier; // stand-in only; never request huge images
            }
            var strideX = (Card.Width + GapPt) * zoom;
            var strideY = (Card.Height + GapPt) * zoom;

            // Only the cards that intersect the window.
            var rows = (cache.Count + Columns - 1) / Columns;
            var firstCol = Math.Max(0, (int)Math.Floor(-originX / strideX));
            var lastCol = Math.Min(Columns - 1, (int)Math.Floor(((float)bounds.Width - originX) / strideX));
            var firstRow = Math.Max(0, (int)Math.Floor(-originY / strideY));
            var lastRow = Math.Min(rows - 1, (int)Math.Floor(((float)bounds.Height - originY) / strideY));

            using var placeholder = new SKPaint { Color = Placeholder, IsAntialias = true };
            var sampling = new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None);
            int drawn = 0, standIns = 0, blank = 0;
            for (var row = firstRow; row <= lastRow; row++)
            {
                for (var col = firstCol; col <= lastCol; col++)
                {
                    var i = row * Columns + col;
                    if (i >= cache.Count)
                    {
                        break;
                    }

                    var dest = SKRect.Create(originX + col * strideX, originY + row * strideY, cardW, cardH);
                    drawn++;
                    if (vectors && cache.TryDrawVectors(canvas, i, dest, zoom))
                    {
                        continue;
                    }

                    var (image, standIn) = cache.Get(i, tier);
                    standIn |= vectors;
                    if (image is null)
                    {
                        canvas.DrawRoundRect(dest, 3 * CardTemplate.MmToPt * zoom, 3 * CardTemplate.MmToPt * zoom, placeholder);
                        blank++;
                    }
                    else
                    {
                        canvas.DrawImage(image, dest, sampling);
                    }

                    if (standIn)
                    {
                        standIns++;
                    }
                }
            }

            canvas.Restore();
            var now = Stopwatch.GetTimestamp();
            owner._log.Add(new FrameSample(now, phase, FrameLog.Ms(start, now), drawn, standIns, blank));
        }
    }
}
