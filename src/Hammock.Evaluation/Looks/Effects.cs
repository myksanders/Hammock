using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Looks;

/// <summary>
/// A layer's look for one card, worked out from its graph (ADR 0044): what to do to the layer's picture, as a tree of
/// operations in physical units. Rendering turns it into pixels at whatever resolution it draws. Records compare by
/// value, so two cards with the same look share one cached picture.
/// </summary>
public abstract record Effect;

/// <summary>The layer as it draws without a look.</summary>
public sealed record LayerPicture : Effect
{
    public static LayerPicture Instance { get; } = new();
}

/// <summary>Nothing: a transparent picture.</summary>
public sealed record EmptyPicture : Effect
{
    public static EmptyPicture Instance { get; } = new();
}

/// <summary>The picture softened by a blur of <paramref name="Radius"/> (a Gaussian whose spread is half the radius).</summary>
public sealed record BlurEffect(Effect Picture, Length Radius) : Effect;

/// <summary>The picture moved right by <paramref name="X"/> and down by <paramref name="Y"/>.</summary>
public sealed record OffsetEffect(Effect Picture, Length X, Length Y) : Effect;

/// <summary>Only how much the picture covers each point: its coverage, in black.</summary>
public sealed record AlphaEffect(Effect Picture) : Effect;

/// <summary>The picture's coverage filled with one colour at <paramref name="Opacity"/> (0 to 1).</summary>
public sealed record FillEffect(Effect Picture, Colour Colour, double Opacity) : Effect;

/// <summary>The picture made more transparent: <paramref name="Opacity"/> from 0 to 1.</summary>
public sealed record OpacityEffect(Effect Picture, double Opacity) : Effect;

/// <summary><paramref name="Above"/> blended onto <paramref name="Below"/> with a blend mode at <paramref name="Opacity"/> (0 to 1).</summary>
public sealed record BlendEffect(Effect Below, Effect Above, LookBlend Mode, double Opacity) : Effect;

/// <summary>How a picture is blended onto the one below, as in every picture editor.</summary>
public enum LookBlend
{
    Normal,

    Multiply,

    Screen,

    Overlay,

    Darken,

    Lighten,
}

/// <summary>Working out what an effect needs, for whoever draws it.</summary>
public static class EffectMeasure
{
    /// <summary>
    /// How far past the layer's own drawing the effect can reach, on each side, in points: a blur spreads by one and a
    /// half radii (three spreads, where a Gaussian has all but faded), an offset by its distance.
    /// </summary>
    public static (double Left, double Top, double Right, double Bottom) Reach(Effect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        return effect switch
        {
            BlurEffect b => Grow(Reach(b.Picture), b.Radius.Points * 1.5),
            OffsetEffect o => Reach(o.Picture) is var r
                ? (Math.Max(0, r.Left - o.X.Points), Math.Max(0, r.Top - o.Y.Points), Math.Max(0, r.Right + o.X.Points), Math.Max(0, r.Bottom + o.Y.Points))
                : default,
            AlphaEffect a => Reach(a.Picture),
            FillEffect f => Reach(f.Picture),
            OpacityEffect o => Reach(o.Picture),
            BlendEffect b => Widest(Reach(b.Below), Reach(b.Above)),
            _ => default,
        };
    }

    private static (double, double, double, double) Grow((double L, double T, double R, double B) r, double by) =>
        (r.L + Math.Abs(by), r.T + Math.Abs(by), r.R + Math.Abs(by), r.B + Math.Abs(by));

    private static (double, double, double, double) Widest((double L, double T, double R, double B) a, (double L, double T, double R, double B) b) =>
        (Math.Max(a.L, b.L), Math.Max(a.T, b.T), Math.Max(a.R, b.R), Math.Max(a.B, b.B));
}

/// <summary>
/// An effect split for print (decision D): what is drawn under the layer, whether the layer itself is drawn as it is
/// (in vectors), and what is drawn over it. A drop shadow is a soft picture under the layer, and the layer stays sharp.
/// An effect that changes the layer itself can't be split: it is all <see cref="Under"/>, and <see cref="Layer"/> is false.
/// </summary>
public sealed record EffectParts(ValueList<Effect> Under, bool Layer, ValueList<Effect> Over)
{
    public static EffectParts Of(Effect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (effect is LayerPicture)
        {
            return new EffectParts([], true, []);
        }

        // A normal blend at full strength draws its below, then its above: when one side keeps the layer as it is and
        // the other doesn't touch it, that other side is a picture under or over it.
        if (effect is BlendEffect { Mode: LookBlend.Normal, Opacity: >= 1 } blend)
        {
            var (below, above) = (Of(blend.Below), Of(blend.Above));
            if (above.Layer && !below.Layer)
            {
                return above with { Under = [.. below.Under, .. above.Under] };
            }

            if (below.Layer && !above.Layer)
            {
                return below with { Over = [.. below.Over, .. above.Under] };
            }
        }

        return new EffectParts([effect], false, []);
    }
}
