using SkiaSharp;

namespace Hammock.Spikes.Canvas;

/// <summary>One scripted stretch of camera movement. <c>Move</c> maps progress 0–1 to a camera.</summary>
public sealed record Phase(string Name, string Description, double Seconds, Func<double, Camera> Move);

/// <summary>
/// The scripted pan-and-zoom run, identical on every machine so results compare. Zoom levels are
/// relative to the window, so a 4K screen and a laptop see the same cards.
/// </summary>
public static class Scenario
{
    public static IReadOnlyList<Phase> Build(int cards, double viewWidth, double viewHeight, double durationScale)
    {
        var world = CardCanvas.WorldSize(cards);
        var mid = new SKPoint(world.Width / 2, world.Height / 2);
        var fit = Math.Min(viewWidth / world.Width, viewHeight / world.Height) * 0.95;
        var threeAcross = viewWidth / (3 * (CardCanvas.Card.Width + CardCanvas.GapPt));
        var oneCard = viewHeight / CardCanvas.Card.Height * 0.9;
        var near = new SKPoint(world.Width * 0.3f, world.Height * 0.3f);

        // A slow figure-of-eight across the whole grid.
        SKPoint Tour(double t) => new(
            (float)(world.Width * (0.5 + 0.4 * Math.Sin(2 * Math.PI * t))),
            (float)(world.Height * (0.5 + 0.4 * Math.Sin(4 * Math.PI * t))));

        static double Smooth(double t) => t * t * (3 - 2 * t);
        static double Between(double a, double b, double t) => a * Math.Pow(b / a, t); // zoom feels even when exponential
        static SKPoint Lerp(SKPoint a, SKPoint b, double t) => new((float)(a.X + (b.X - a.X) * t), (float)(a.Y + (b.Y - a.Y) * t));

        return
        [
            new("Overview", $"All {cards} cards on screen, drifting and breathing", 8 * durationScale,
                t => new Camera(new SKPoint(mid.X + (float)(world.Width * 0.03 * Math.Sin(2 * Math.PI * t)), mid.Y + (float)(world.Height * 0.03 * Math.Cos(2 * Math.PI * t))),
                    fit * (1 + 0.15 * Math.Sin(2 * Math.PI * t)))),
            new("Zoom in", "From the whole set to three cards across", 3 * durationScale,
                t => new Camera(Lerp(mid, near, Smooth(t)), Between(fit, threeAcross, Smooth(t)))),
            new("Pan close up", "Three cards across, touring the whole set", 8 * durationScale,
                t => new Camera(Lerp(near, Tour(t), Smooth(Math.Min(1, t * 8))), threeAcross)),
            new("Fast zoom", "In and out between the whole set and one card, every 2 seconds", 8 * durationScale,
                t => new Camera(Tour(0.5 + t * 0.25), Between(fit, oneCard, 0.5 - 0.5 * Math.Cos(2 * Math.PI * t * 4)))),
            new("One card", "A single card filling the window", 4 * durationScale,
                t => new Camera(Lerp(Tour(0.75), Tour(0.8), t), oneCard)),
        ];
    }
}
