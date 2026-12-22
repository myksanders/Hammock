using Hammock.App.Controls;
using Hammock.App.Drawing;
using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.App.Tests;

/// <summary>What lies outside the card shows faded around it on the Design canvas, and nowhere else (canvas batch, step 1).</summary>
public sealed class PasteboardTests
{
    private static readonly Length Bleed = Length.Millimetre(3);

    // A red square from the middle of the card out past its right edge, painted as the canvas would, 1 px a point.
    private static SKColor[] Row(bool pasteboard)
    {
        var size = PhysicalSize.Cards.Poker;
        var square = new ShapeOp(Transform.At(Length.Point(150), Length.Point(100)), 1,
            new RectangleOutline(Length.Point(100), Length.Point(40), Length.Zero), new SolidPaint(new RgbColour(255, 0, 0)), null);
        var drawing = new DisplayList(size, Bleed, [square]);
        using var surface = SKSurface.Create(new SKImageInfo(400, 300));
        surface.Canvas.Clear(SKColors.Black);
        surface.Canvas.Translate(20, 20);
        CardCanvas.Paint(surface.Canvas, drawing, CardSources.None, SKColors.White, pasteboard);
        using var image = surface.Snapshot();
        using var bitmap = SKBitmap.FromImage(image);
        return [.. Enumerable.Range(0, 400).Select(x => bitmap.GetPixel(x, 20 + 120))];
    }

    [Fact]
    public void Outside_the_card_a_layer_shows_faded_on_the_pasteboard_and_inside_at_full_strength()
    {
        var edge = 20 + (int)Math.Round(PhysicalSize.Cards.Poker.Width.Points + Bleed.Points);
        var row = Row(pasteboard: true);

        Assert.Equal(new SKColor(255, 0, 0), row[edge - 5]);
        var faded = row[edge + 20];
        Assert.InRange(faded.Red, (int)(255 * CardCanvas.PasteboardOpacity) - 3, (int)(255 * CardCanvas.PasteboardOpacity) + 3);
        Assert.Equal((0, 0), (faded.Green, faded.Blue));
        Assert.Equal(SKColors.Black, row[20 + 150 + 100 + 10]); // past the square's own end
    }

    [Fact]
    public void Without_the_pasteboard_the_card_stops_at_the_bleed_as_it_exports()
    {
        var edge = 20 + (int)Math.Round(PhysicalSize.Cards.Poker.Width.Points + Bleed.Points);

        Assert.Equal(SKColors.Black, Row(pasteboard: false)[edge + 20]);
    }
}
