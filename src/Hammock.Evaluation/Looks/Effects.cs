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

    SoftLight,

    ColourDodge,

    ColourBurn,
}

/// <summary>
/// The picture's coverage grown outwards by <paramref name="Amount"/>, or shrunk inwards when it is negative, evenly in
/// every direction, so corners round as they grow. Colours spread from the nearest covered point.
/// </summary>
public sealed record GrowEffect(Effect Picture, Length Amount) : Effect;

/// <summary>
/// How far each point of the picture's shape is from its edge, as grey: black at the edge, white at
/// <paramref name="Range"/> or more, inside the shape. Outside it, white at the edge fading to clear at the range.
/// Across the edge, a slope: black at the range outside, middle grey at the edge, white at the range inside.
/// </summary>
public sealed record DistanceEffect(Effect Picture, Length Range, LookSide Side) : Effect;

public enum LookSide
{
    Inside,
    Outside,
    Across,
}

/// <summary>One colour over the whole area the look is drawn in.</summary>
public sealed record SolidEffect(Colour Colour) : Effect;

/// <summary>
/// A blend from <see cref="Start"/> to <see cref="End"/> across the layer's own box: in a line towards
/// <see cref="Angle"/> degrees (anticlockwise from the right; 90 runs from bottom to top), or in circles from the
/// box's middle out to its corners when <see cref="Radial"/>.
/// </summary>
public sealed record GradientEffect(Colour Start, Colour End, double Angle, bool Radial) : Effect;

/// <summary>The picture's colours turned over: black to white, red to cyan.</summary>
public sealed record InvertEffect(Effect Picture) : Effect;

/// <summary>Each point white where its brightness is at or above <paramref name="Level"/> (0 to 1), black below.</summary>
public sealed record ThresholdEffect(Effect Picture, double Level) : Effect;

/// <summary>
/// Brightness stretched so <paramref name="Black"/> becomes black and <paramref name="White"/> white (0 to 1), with
/// <paramref name="Gamma"/> above 1 lightening the middle and below 1 darkening it, as in Levels in a picture editor.
/// </summary>
public sealed record LevelsEffect(Effect Picture, double Black, double White, double Gamma) : Effect;

/// <summary>
/// A smooth tone curve lifting (above 0) or lowering (below 0) the shadows, midtones and highlights, each from −1 to 1.
/// </summary>
public sealed record CurvesEffect(Effect Picture, double Shadows, double Midtones, double Highlights) : Effect;

/// <summary>
/// Colours turned round the colour wheel by <paramref name="Hue"/> degrees, made more or less vivid by
/// <paramref name="Saturation"/> and lighter or darker by <paramref name="Brightness"/> (each −1 to 1).
/// </summary>
public sealed record HueSaturationEffect(Effect Picture, double Hue, double Saturation, double Brightness) : Effect;

/// <summary>The picture's brightness mapped onto colours: its darks to <paramref name="Shadows"/>, middle greys to <paramref name="Midtones"/>, lights to <paramref name="Highlights"/>.</summary>
public sealed record GradientMapEffect(Effect Picture, Colour Shadows, Colour Midtones, Colour Highlights) : Effect;

/// <summary>
/// The picture kept only where <paramref name="Mask"/> covers it: by the mask's coverage, or its brightness, the other
/// way round with <paramref name="Invert"/>.
/// </summary>
public sealed record MaskEffect(Effect Picture, Effect Mask, bool Brightness, bool Invert) : Effect;

/// <summary>Two pictures put together by where each covers: <paramref name="Picture"/> in front of, behind, inside or outside <paramref name="Other"/>.</summary>
public sealed record CompositeEffect(Effect Picture, Effect Other, LookComposite Mode) : Effect;

/// <summary>How <see cref="CompositeEffect"/> puts two pictures together.</summary>
/// <summary>
/// A picture's brightness read as height, <see cref="Depth"/> from black to white, turned into the way each point faces:
/// a normal map, its red, green and blue the normal's x (right), y (up) and z (towards you), each from −1 at 0 to 1 at 255.
/// </summary>
public sealed record HeightNormalEffect(Effect Picture, Length Depth) : Effect;

/// <summary>
/// A normal map lit from a direction: <see cref="Angle"/> degrees round from the right, anticlockwise, and
/// <see cref="Altitude"/> degrees above the card. Each point is <see cref="Colour"/> as bright as it faces the light;
/// or, for <see cref="Part"/> highlights or shadows, <see cref="Colour"/> as strongly as the point is lit more (or
/// less) than a flat one, so a bevel's light and dark sides can each be coloured and blended in their own way.
/// </summary>
public sealed record LightEffect(Effect Normals, Colour Colour, double Angle, double Altitude, LightPart Part = LightPart.All) : Effect;

public enum LightPart
{
    All,
    Highlights,
    Shadows,
}

/// <summary>
/// Grey noise over the whole area, in card coordinates so screen and print agree: soft blobs (value) or cells
/// (cellular) about <see cref="Size"/> across, with <see cref="Detail"/> layers of finer noise, laid out by <see cref="Seed"/>.
/// </summary>
public sealed record NoiseEffect(LookNoise Kind, Length Size, int Detail, uint Seed) : Effect;

public enum LookNoise
{
    Value,
    Cellular,
}

/// <summary>
/// Fills a shape with a colour: a picture that is still a vector outline, so it prints as one, in the colour's own ink
/// (Phase 5, decision D).
/// </summary>
public sealed record ShapeFillEffect(LookShape Shape, Colour Colour, double Opacity) : Effect;

/// <summary>
/// A shape flowing through a look (ADR 0047): an outline in the layer's points, kept as a description of how it is
/// made from the layer's own outline, so it stays a vector all the way to the PDF.
/// </summary>
public abstract record LookShape;

/// <summary>The layer's own outline: what a shape fills, a text's letters, a picture's frame.</summary>
public sealed record LayerShape : LookShape
{
    public static LayerShape Instance { get; } = new();
}

/// <summary>No shape at all.</summary>
public sealed record EmptyShape : LookShape
{
    public static EmptyShape Instance { get; } = new();
}

/// <summary>The outline moved out evenly by <see cref="Amount"/> (in when negative), its corners rounded as it grows.</summary>
public sealed record OffsetShape(LookShape Shape, Length Amount) : LookShape;

/// <summary>The outline with its sharp corners rounded off to <see cref="Radius"/>.</summary>
public sealed record RoundShape(LookShape Shape, Length Radius) : LookShape;

/// <summary>Two shapes made one: everywhere either covers, the first less the second, or where both cover.</summary>
public sealed record CombineShape(LookShape First, LookShape Second, LookCombine Mode) : LookShape;

/// <summary>The band along the outline, <see cref="Width"/> wide and centred on it, as a shape of its own.</summary>
public sealed record OutlineShape(LookShape Shape, Length Width) : LookShape;

public enum LookCombine
{
    Union,
    Subtract,
    Intersect,
}

public enum LookComposite
{
    /// <summary>The picture over the other.</summary>
    InFront,

    /// <summary>The picture under the other.</summary>
    Behind,

    /// <summary>The picture only where the other covers.</summary>
    Inside,

    /// <summary>The picture only where the other doesn't cover.</summary>
    Outside,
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
            GrowEffect g => g.Amount.Points > 0 ? Grow(Reach(g.Picture), g.Amount.Points) : Reach(g.Picture),
            DistanceEffect d => d.Side != LookSide.Inside ? Grow(Reach(d.Picture), d.Range.Points) : Reach(d.Picture),
            InvertEffect i => Reach(i.Picture),
            ThresholdEffect th => Reach(th.Picture),
            LevelsEffect l => Reach(l.Picture),
            CurvesEffect c => Reach(c.Picture),
            HueSaturationEffect h => Reach(h.Picture),
            GradientMapEffect m => Reach(m.Picture),
            MaskEffect m => Reach(m.Picture),
            HeightNormalEffect n => Reach(n.Picture),
            LightEffect l => Reach(l.Normals),
            ShapeFillEffect s => ShapeReach(s.Shape),
            CompositeEffect c => c.Mode is LookComposite.InFront or LookComposite.Behind ? Widest(Reach(c.Picture), Reach(c.Other)) : Reach(c.Picture),
            _ => default,
        };
    }

    /// <summary>How far a shape can reach past the layer's own outline, in points.</summary>
    public static (double Left, double Top, double Right, double Bottom) ShapeReach(LookShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        return shape switch
        {
            OffsetShape o => o.Amount.Points > 0 ? Grow(ShapeReach(o.Shape), o.Amount.Points) : ShapeReach(o.Shape),
            RoundShape r => ShapeReach(r.Shape),
            CombineShape { Mode: LookCombine.Union } c => Widest(ShapeReach(c.First), ShapeReach(c.Second)),
            CombineShape c => ShapeReach(c.First),
            OutlineShape o => Grow(ShapeReach(o.Shape), o.Width.Points / 2),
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
