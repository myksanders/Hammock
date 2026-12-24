using Avalonia.Media.Imaging;
using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Rendering;
using SkiaSharp;

namespace Hammock.App.Drawing;

/// <summary>
/// The small pictures on a look's picture wires (Phase 5, step 2's live previews): the layer, drawn alone for the
/// preview card, through the effect that flows along each wire, cut to what that effect reaches.
/// </summary>
internal static class WirePictures
{
    /// <summary>The most a wire's picture can be across and down, in pixels.</summary>
    public const int Wide = 96, High = 64;

    /// <summary>
    /// <paramref name="alone"/>, the card with only the looked layer showing, with <paramref name="effect"/> in place of the
    /// layer's look. Null when it draws nothing, or can't be drawn.
    /// </summary>
    public static Bitmap? Draw(DisplayList alone, Effect effect, IRenderSources sources)
    {
        ArgumentNullException.ThrowIfNull(alone);
        ArgumentNullException.ThrowIfNull(effect);
        var ops = alone.Ops.Select(op => Through(op, effect)).ToList();
        return EffectPictures.Bounds(ops, sources) is { Width: > 0, Height: > 0 } area ? Draw(ops, area, sources) : null;
    }

    // The layer's look swapped for the wire's effect, wherever in its groups it is.
    private static DrawOp Through(DrawOp op, Effect effect) => op switch
    {
        EffectOp e => e with { Effect = effect },
        GroupOp g => g with { Children = [.. g.Children.Select(c => Through(c, effect))] },
        _ => op,
    };

    private static Bitmap? Draw(IReadOnlyList<DrawOp> ops, RectD area, IRenderSources sources)
    {
        try
        {
            var scale = Math.Min(Wide / area.Width, High / area.Height);
            using var image = Render(ops, area, scale, sources);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = data.AsStream();
            return new Bitmap(stream);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            return null;
        }
    }

    private static SKImage Render(IReadOnlyList<DrawOp> ops, RectD area, double scale, IRenderSources sources)
    {
        var (width, height) = EffectPictures.Pixels(area, scale);
        using var surface = SKSurface.Create(new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Premul))
            ?? throw new InvalidOperationException("Can't make a wire's picture.");
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        canvas.Scale((float)scale);
        canvas.Translate((float)-area.X, (float)-area.Y);
        SkiaRenderer.Draw(canvas, ops, sources);
        return surface.Snapshot();
    }
}
