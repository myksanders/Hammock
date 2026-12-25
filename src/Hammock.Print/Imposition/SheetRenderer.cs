using Hammock.Evaluation;
using Hammock.Rendering;
using SkiaSharp;

namespace Hammock.Print.Imposition;

/// <summary>
/// Draws a sheet as the screen shows it, from the same layout the PDF is written from: Print Setup's preview and the
/// golden pictures of sheets.
/// </summary>
public static class SheetRenderer
{
    /// <summary>
    /// The sheet as a picture at <paramref name="dpi"/>, on white: each card drawn by <paramref name="drawing"/> (null
    /// leaves its place empty), clipped to its trim and the bleed that shows, then the crop marks in black.
    /// </summary>
    public static SKImage Render(Sheet sheet, Func<int, DisplayList?> drawing, IRenderSources sources, double dpi, DisplayList? slug = null)
    {
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(drawing);
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        var scale = dpi / 72;
        var width = Math.Max(1, (int)Math.Ceiling((sheet.Size.Width.Points * scale) - 1e-9));
        var height = Math.Max(1, (int)Math.Ceiling((sheet.Size.Height.Points * scale) - 1e-9));
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul, SKColorSpace.CreateSrgb());
        using var surface = SKSurface.Create(info) ?? throw new InvalidOperationException($"Can't make a {width}×{height} image.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        canvas.Scale((float)scale);
        foreach (var slot in sheet.Slots)
        {
            if (drawing(slot.Card) is not { } card)
            {
                continue;
            }

            var shown = slot.Printed;
            var saved = canvas.Save();
            canvas.ClipRect(SKRect.Create((float)shown.X.Points, (float)shown.Y.Points, (float)shown.Width.Points, (float)shown.Height.Points), antialias: true);
            var m = slot.Placement;
            canvas.Concat(new SKMatrix((float)m.M11, (float)m.M21, (float)m.Dx, (float)m.M12, (float)m.M22, (float)m.Dy, 0, 0, 1));
            SkiaRenderer.Draw(canvas, card, sources);
            canvas.RestoreToCount(saved);
        }

        using var marks = new SKPaint { Color = SKColors.Black, IsStroke = true, StrokeWidth = (float)sheet.MarkWeight.Points, IsAntialias = true };
        foreach (var mark in sheet.Marks)
        {
            canvas.DrawLine((float)mark.X1.Points, (float)mark.Y1.Points, (float)mark.X2.Points, (float)mark.Y2.Points, marks);
        }

        if (slug is not null && sheet.SlugArea is { } area)
        {
            canvas.Translate((float)area.X.Points, (float)area.Y.Points);
            SkiaRenderer.Draw(canvas, slug, sources);
        }

        return surface.Snapshot();
    }
}
