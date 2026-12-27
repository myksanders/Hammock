using Hammock.Evaluation;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering;

/// <summary>
/// Shows a card's finishes on screen (ADR 0062): over its colours, foil as metal, raised parts lit from the project's light and gloss as a
/// shine; or one finish alone in grey, as a picture editor shows a channel. Each part is a look's picture of the whole card, so it is kept
/// between redraws and drawn in the background as looks are.
/// </summary>
internal static class FinishSheen
{
    public static void Draw(SKCanvas canvas, DisplayList list, FinishView shown, IRenderSources sources)
    {
        if (shown == FinishView.InkOnly || (shown == FinishView.All && list.Finishes is null))
        {
            return;
        }

        var steps = FinishPictures.Steps(list);
        if (shown != FinishView.All)
        {
            var bleed = (float)list.Bleed.Points;
            using var black = new SKPaint { Color = SKColors.Black };
            canvas.DrawRect(-bleed, -bleed, (float)list.Size.Width.Points + (2 * bleed), (float)list.Size.Height.Points + (2 * bleed), black);
            var finish = shown switch
            {
                FinishView.Foil => Finish.Foil,
                FinishView.Gloss => Finish.Gloss,
                _ => Finish.Height,
            };
            if (list.Finishes is not null)
            {
                Lay(new FinishPicture(finish));
            }

            return;
        }

        var (stock, light) = list.Finishes!;
        if (Brings(list.Ops, Finish.Foil))
        {
            Mirror(Finish.Foil);
        }

        if (Brings(list.Ops, Finish.Height))
        {
            // Lit as a bevel is, and steeper than it stands, as it would hardly show from straight above. On flat grey ground, so the slope up from nothing is as strong at its foot.
            var height = new BlendEffect(new SolidEffect(RgbColour.Black), new FinishPicture(Finish.Height), LookBlend.Normal, 1);
            var facing = new HeightNormalEffect(height, Length.Point((decimal)(stock.Height.Points * 1.5)));
            var (angle, altitude) = ((double)light.Angle, (double)light.Altitude);
            Lay(new BlendEffect(
                new OpacityEffect(new LightEffect(facing, RgbColour.Black, angle, altitude, LightPart.Shadows), 0.55),
                new OpacityEffect(new LightEffect(facing, RgbColour.White, angle, altitude, LightPart.Highlights), 0.7),
                LookBlend.Normal,
                1));
        }

        if (Brings(list.Ops, Finish.Gloss))
        {
            Mirror(Finish.Gloss);
        }

        void Mirror(Finish finish)
        {
            using var blender = finish == Finish.Foil ? ColourShaders.Lit() : null;
            Lay(new MaskEffect(new FinishLight(finish, stock, list.Size), new FinishPicture(finish), Brightness: false, Invert: false), blender);
        }

        void Lay(Effect effect, SKBlender? blender = null) => SkiaRenderer.DrawThrough(canvas, effect, steps, sources, inOwnColours: false, blender);
    }

    private static bool Brings(IEnumerable<DrawOp> ops, Finish finish) =>
        ops.Any(o => o.Opacity > 0 && (o.Finish?.Of(finish) is not null || o switch
        {
            GroupOp g => Brings(g.Children, finish),
            EffectOp e => Brings(e.Children, finish),
            _ => false,
        }));
}
