using System.Runtime.InteropServices;
using SkiaSharp;

namespace Hammock.Rendering.Space;

/// <summary>
/// Pictures of a card in 3D for a file (ADR 0064): drawn twice as large and shrunk, so that glitter and slanted lines stay clean, a tile at a time,
/// so that a large one needs no large surface and no single long wait for a graphics card.
/// </summary>
public static class CardPictures
{
    private const int TileOnGraphicsCard = 512;
    private const int RowsOnProcessor = 24;

    /// <summary>
    /// Draws a picture on the processor, all of its cores: four bytes a pixel, red first, colours already dimmed by see-through.
    /// </summary>
    /// <param name="finer">How many times as large it is drawn before it is shrunk; 1 is quickest.</param>
    public static byte[] Draw(CardView view, SKSizeI size, CardBody card, int finer = 2, CancellationToken cancel = default)
    {
        Check(size);
        var pixels = new byte[size.Width * size.Height * 4];
        var bands = (size.Height + RowsOnProcessor - 1) / RowsOnProcessor;
        Parallel.For(0, bands, new ParallelOptions { CancellationToken = cancel }, band =>
        {
            var top = band * RowsOnProcessor;
            DrawTile(null, view, size, card, SKRectI.Create(0, top, size.Width, Math.Min(RowsOnProcessor, size.Height - top)), finer, pixels);
        });
        return pixels;
    }

    /// <summary>Draws the same on a graphics card, on the thread that may use <paramref name="graphics"/>.</summary>
    public static byte[] Draw(GRContext graphics, CardView view, SKSizeI size, CardBody card, int finer = 2)
    {
        var tiles = new Tiles(view, size, card, finer);
        while (tiles.DrawNext(graphics))
        {
        }

        return tiles.Pixels;
    }

    /// <summary>A picture that a graphics card draws a tile at a time, so that the window it also draws keeps moving meanwhile.</summary>
    public sealed class Tiles
    {
        private readonly CardView _view;
        private readonly SKSizeI _size;
        private readonly CardBody _card;
        private readonly int _finer;
        private int _next;

        public Tiles(CardView view, SKSizeI size, CardBody card, int finer = 2)
        {
            Check(size);
            (_view, _size, _card, _finer) = (view, size, card, finer);
            Pixels = new byte[size.Width * size.Height * 4];
        }

        /// <summary>What is drawn so far: four bytes a pixel, red first, colours already dimmed by see-through.</summary>
        public byte[] Pixels { get; }

        /// <summary>Draws one more tile; false once there was none left.</summary>
        public bool DrawNext(GRContext graphics)
        {
            ArgumentNullException.ThrowIfNull(graphics);
            var across = (_size.Width + TileOnGraphicsCard - 1) / TileOnGraphicsCard;
            var (left, top) = (_next % across * TileOnGraphicsCard, _next / across * TileOnGraphicsCard);
            if (top >= _size.Height)
            {
                return false;
            }

            DrawTile(graphics, _view, _size, _card, SKRectI.Create(left, top, Math.Min(TileOnGraphicsCard, _size.Width - left), Math.Min(TileOnGraphicsCard, _size.Height - top)), _finer, Pixels);
            _next++;
            return true;
        }
    }

    private static void Check(SKSizeI size)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
    }

    private static void DrawTile(GRContext? graphics, CardView view, SKSizeI size, CardBody card, SKRectI tile, int finer, byte[] pixels)
    {
        var info = new SKImageInfo(tile.Width, tile.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var fine = Surface(info.WithSize(tile.Width * finer, tile.Height * finer));
        fine.Canvas.Clear(SKColors.Transparent);
        fine.Canvas.Translate(-tile.Left * finer, -tile.Top * finer);
        CardSpace.Draw(fine.Canvas, new SKSizeI(size.Width * finer, size.Height * finer), view, card, graphics is not null, forFile: true);
        using var drawn = fine.Snapshot();

        // Read half way between two pixels each way, so all four count the same.
        using var shrunk = Surface(info);
        using var over = new SKPaint { BlendMode = SKBlendMode.Src };
        shrunk.Canvas.DrawImage(drawn, SKRect.Create(tile.Width, tile.Height), new SKSamplingOptions(SKFilterMode.Linear), over);
        var pin = GCHandle.Alloc(pixels, GCHandleType.Pinned);
        try
        {
            var stride = size.Width * 4;
            if (!shrunk.ReadPixels(info, pin.AddrOfPinnedObject() + (tile.Top * stride) + (tile.Left * 4), stride, 0, 0))
            {
                throw new InvalidOperationException("The picture couldn't be read back.");
            }
        }
        finally
        {
            pin.Free();
        }

        SKSurface Surface(SKImageInfo wanted) =>
            (graphics is null ? SKSurface.Create(wanted) : SKSurface.Create(graphics, false, wanted)) ?? throw new InvalidOperationException($"Can't make a {wanted.Width}×{wanted.Height} picture.");
    }
}
