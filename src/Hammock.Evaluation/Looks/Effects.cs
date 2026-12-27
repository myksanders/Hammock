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

/// <summary>
/// One of the finishes of the layer's drawing (ADR 0062): how much of it there is at each point, as white with that coverage. No node gives it;
/// it is how a card's own finishes are drawn, kept and measured as looks are.
/// </summary>
public sealed record FinishPicture(Finish Finish) : Effect;

/// <summary>
/// The light a finished card of <see cref="Size"/> mirrors, for showing foil or gloss on a flat screen (ADR 0062). For foil it is what the
/// colours under it are multiplied by, half as bright, so middle grey leaves them as they are and white doubles them; for gloss, the white
/// that lies over them. Endless, and lies the same on the
/// card whatever is foil.
/// </summary>
public sealed record FinishLight(Finish Finish, ProjectFinishes Stock, PhysicalSize Size) : Effect;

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

    HardLight,

    Difference,

    Exclusion,

    Hue,

    Saturation,

    Colour,

    Luminosity,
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
/// A blend from <see cref="Start"/> to <see cref="End"/> across the layer's own box, through <see cref="Between"/>: in a line
/// towards <see cref="Angle"/> degrees (anticlockwise from the right; 90 runs from bottom to top), in circles or diamonds from
/// the box's middle out to its corners, or once around the middle, anticlockwise from the angle. It runs
/// <see cref="Repeat"/> times over that, starting <see cref="Shift"/> of a run in (0 to 1).
/// </summary>
public sealed record GradientEffect(Colour Start, Colour End, double Angle, LookGradient Style) : Effect
{
    /// <summary>The colours between the two ends, each at its place from 0 to 1.</summary>
    public ValueList<PlacedColour> Between { get; init; } = [];

    public double Repeat { get; init; } = 1;

    public double Shift { get; init; }

    /// <summary>Whether this is nothing but one run from one colour to another.</summary>
    public bool IsPlain => Between.IsEmpty && Repeat == 1 && Shift == 0;
}

public enum LookGradient
{
    Linear,
    Radial,
    Around,
    Diamond,
}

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
public sealed record GradientMapEffect(Effect Picture, Colour Shadows, Colour Midtones, Colour Highlights) : Effect
{
    /// <summary>The colours between the shadows' and the highlights', each at its place from 0 to 1. With any, <see cref="Midtones"/> isn't used.</summary>
    public ValueList<PlacedColour> Between { get; init; } = [];

    /// <summary>How many times the colours run from black to white: contour lines over a height, a rainbow over a relief.</summary>
    public double Repeat { get; init; } = 1;

    /// <summary>How far into a run black starts, from 0 to 1.</summary>
    public double Shift { get; init; }

    /// <summary>Whether this is nothing but one run over three colours.</summary>
    public bool IsPlain => Between.IsEmpty && Repeat == 1 && Shift == 0;
}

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
/// Grey noise over the whole area, in card coordinates so screen and print agree: soft blobs (value), cells
/// (cellular), a tangle of paper fibres, or fine scratches, about <see cref="Size"/> across or long, with
/// <see cref="Detail"/> layers of finer noise, laid out by <see cref="Seed"/>.
/// </summary>
public sealed record NoiseEffect(LookNoise Kind, Length Size, int Detail, uint Seed) : Effect
{
    /// <summary>
    /// How many times longer than wide its blobs are, along <see cref="Angle"/>. Fibres and scratches lie every way at 1, and
    /// keep closer to the angle the higher it is.
    /// </summary>
    public double Stretch { get; init; } = 1;

    /// <summary>Degrees, anticlockwise from the right.</summary>
    public double Angle { get; init; }
}

public enum LookNoise
{
    Value,
    Cellular,
    Fibres,
    Scratches,
}

/// <summary>
/// One of the project's pictures over the whole area, laid over the layer's own box as <see cref="PictureLay"/> says. Nothing
/// where the project doesn't have it.
/// </summary>
public sealed record AssetEffect(string Asset, PictureLay Lay) : Effect;

/// <summary>The card's own art, laid over the layer's own box. Nothing when the card has none.</summary>
public sealed record ArtEffect(CardId Card, PictureLay Lay) : Effect;

/// <summary>
/// How a picture lies over a layer's box: covering it, stretched to it, or repeated from the card's corner,
/// <see cref="Size"/> wide each; turned by <see cref="Angle"/> degrees, anticlockwise, and moved by <see cref="X"/> and
/// <see cref="Y"/>. Past the edges of one that doesn't repeat it goes on mirrored, so nothing ends in a line.
/// </summary>
public sealed record PictureLay(LookFit Fit, Length Size, double Angle, Length X, Length Y);

public enum LookFit
{
    Cover,
    Stretch,
    Tile,
}

/// <summary>
/// Each point of <paramref name="Picture"/> moved by how light <paramref name="By"/> is there, up to
/// <paramref name="Amount"/>: white one way, black the other, middle grey (or nothing) not at all.
/// </summary>
public sealed record WarpEffect(Effect Picture, Effect By, Length Amount, LookWarp Way, double Angle) : Effect;

public enum LookWarp
{
    /// <summary>Across and down, each by another part of the picture it is moved by.</summary>
    BothWays,

    /// <summary>Along the angle.</summary>
    AlongAngle,

    /// <summary>The way the picture it is moved by slopes, read as a height: as through uneven glass.</summary>
    BySlope,
}

/// <summary>
/// The picture mirrored, then scaled (<paramref name="Across"/> and <paramref name="Down"/>, 1 for as it was), then turned
/// <paramref name="Turn"/> degrees anticlockwise, all about one point of the layer's own box.
/// </summary>
public sealed record TransformEffect(Effect Picture, double Across, double Down, double Turn, bool MirrorAcross, bool MirrorDown, LookPivot About) : Effect;

public enum LookPivot
{
    Middle,
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
}

/// <summary>
/// White marks on black over the whole area, one every <see cref="Size"/>, turned by <see cref="Angle"/> degrees. They cover
/// <see cref="Thickness"/> of it (0 to 1), times how light <see cref="Tone"/> is where each mark is: a halftone, or an
/// engraving's lines. Crisp, or rounded: grey as high as a round mark is, for a light to fall on.
/// </summary>
public sealed record PatternEffect(LookPattern Kind, Length Size, double Angle, double Thickness, bool Rounded) : Effect
{
    /// <summary>What sets the marks' thickness from place to place; null for the same everywhere.</summary>
    public Effect? Tone { get; init; }
}

public enum LookPattern
{
    Lines,
    Dots,
    Checks,
    Hexagons,
    Rays,
    Weave,
}

/// <summary>
/// The picture smeared over <paramref name="Length"/>: along <paramref name="Angle"/>, around the middle of the layer's box, or
/// out from it. The last two are that long at the box's edge and shorter towards its middle.
/// </summary>
public sealed record StreakBlurEffect(Effect Picture, Length Length, LookStreak Way, double Angle) : Effect;

public enum LookStreak
{
    AlongAngle,
    AroundMiddle,
    OutFromMiddle,
}

/// <summary>
/// Fills a shape with a colour: a picture that is still a vector outline, so it prints as one, in the colour's own ink
/// (Phase 5, decision D).
/// </summary>
public sealed record ShapeFillEffect(LookShape Shape, Colour Colour, double Opacity) : Effect;

/// <summary>
/// The shape at every one of the points, each copy in a colour of its own from <paramref name="Colours"/>, later ones over earlier ones, all of
/// them together at <paramref name="Opacity"/>. Still vectors, each in its colour's own ink.
/// </summary>
public sealed record FillCopiesEffect(LookShape Shape, LookPoints Points, ValueList<PlacedColour> Colours, LookColouring Way, double Opacity, uint Seed) : Effect
{
    /// <summary>The colour of the <paramref name="index"/>th of <paramref name="count"/> copies.</summary>
    public Colour ColourOf(int index, int count)
    {
        if (Colours.IsEmpty)
        {
            return RgbColour.Black;
        }

        return Way switch
        {
            LookColouring.ByChance => Colours[(int)(Seeds.Part(Seed, index, Seeds.Coloured) * Colours.Count)].Colour,
            LookColouring.Blended => ColourMix.Along(Colours, count < 2 ? 0 : index / (count - 1.0)),
            _ => Colours[index % Colours.Count].Colour,
        };
    }
}

/// <summary>Which of a row of colours each of many copies has.</summary>
public enum LookColouring
{
    /// <summary>One after the other, over and over.</summary>
    InTurn,

    /// <summary>Any of them, each on its own.</summary>
    ByChance,

    /// <summary>From the row's start to its end over all the copies, with the colours between mixed.</summary>
    Blended,
}

/// <summary>The picture at every one of the points, later ones over earlier ones, held and turned as <see cref="CopiesShape"/> does a shape.</summary>
public sealed record PictureCopiesEffect(Effect Picture, LookPoints Points) : Effect;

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

/// <summary>
/// A shape made from nothing, <paramref name="Size"/> across, about the middle of the layer's own box, where copies are held by
/// (ADR 0061). <paramref name="Sides"/> are a polygon's sides, a star's points, or how many rays go round; <paramref name="Inner"/>
/// (0 to 1) is how deep a star is cut, or how wide a rectangle's other side, a drop, a leaf or a ray is.
/// </summary>
public sealed record MadeShape(LookMade Kind, Length Size, int Sides, double Inner) : LookShape;

public enum LookMade
{
    Circle,
    Rectangle,
    Polygon,
    Star,
    Drop,
    Leaf,

    /// <summary>Widening from its tip in the middle upwards: a set of them round one point makes a sunburst.</summary>
    Ray,
}

/// <summary>
/// The shape mirrored, scaled (<paramref name="Across"/> and <paramref name="Down"/>, 1 for as it was) and turned <paramref name="Turn"/> degrees
/// anticlockwise about the middle of the layer's own box, then moved.
/// </summary>
public sealed record TransformShape(LookShape Shape, double Across, double Down, double Turn, bool MirrorAcross, bool MirrorDown, Length X, Length Y) : LookShape
{
    /// <summary>What it does to a point, for a layer whose box has its middle at <paramref name="middle"/>.</summary>
    public Affine MatrixAbout(PointD middle) => Affine.Translation(-middle.X, -middle.Y)
        .Then(Affine.Scale(Across * (MirrorAcross ? -1 : 1), Down * (MirrorDown ? -1 : 1)))
        .Then(Affine.Rotation(-Turn))
        .Then(Affine.Translation(middle.X + X.Points, middle.Y + Y.Points));
}

/// <summary>
/// The outline made uneven, up to <paramref name="Amount"/> in or out, with a bump about every <paramref name="Size"/>: ragged as torn paper, or
/// in straight snips as if cut by hand.
/// </summary>
public sealed record RoughShape(LookShape Shape, Length Amount, Length Size, bool IsCut, uint Seed) : LookShape;

/// <summary>
/// Dashes along the outline as a shape: each <paramref name="Dash"/> long, a <paramref name="Gap"/> after it and <paramref name="Width"/> wide, all made a
/// little longer or shorter so that a whole number fits. Round ends lie past the dash's length, as a pen's do.
/// </summary>
public sealed record DashShape(LookShape Shape, Length Dash, Length Gap, Length Width, bool IsRound) : LookShape;

/// <summary>
/// The mark a point is shown by where a look is looked into: a dot at the middle of the layer's box and a stem up from it. Its size goes by
/// the layer's, so it is as easy to see on a large one as on a small one.
/// </summary>
public sealed record MarkShape : LookShape
{
    public static MarkShape Instance { get; } = new();

    /// <summary>How long the stem is, as a part of the longer side of the layer's box, and how thick the dot and the stem are for that length.</summary>
    public const double Stem = 0.075, Dot = 0.62, Line = 0.26;
}

/// <summary>
/// The shape at every one of the points, as one shape: the middle of the layer's own box is what lands on each point, turned and
/// sized as the point says.
/// </summary>
public sealed record CopiesShape(LookShape Shape, LookPoints Points) : LookShape;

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

    /// <summary>The picture over the other, and only where that covers: clipped to it, so its edge stays as clean as it was.</summary>
    Onto,
}

/// <summary>
/// The boxes a look is measured against, in the layer's points: what the layer draws, and its own outline, which gradients and
/// turning are about. The outline's is worked out only when something asks.
/// </summary>
public sealed class LayerBoxes(RectD drawn, Func<RectD> outline)
{
    private readonly Lazy<RectD> _outline = new(outline);

    /// <summary>A layer whose outline and drawing fill the same box.</summary>
    public LayerBoxes(RectD box)
        : this(box, () => box)
    {
    }

    public RectD Drawn { get; } = drawn;

    public RectD Outline => _outline.Value;
}

/// <summary>Working out what an effect needs, for whoever draws it.</summary>
public static class EffectMeasure
{
    /// <summary>
    /// How far past the layer's own drawing the effect can reach, on each side, in points: a blur spreads by one and a
    /// half radii (three spreads, where a Gaussian has all but faded), an offset by its distance. What turns or grows about the
    /// layer's middle reaches further the larger the layer is: <paramref name="boxes"/> say.
    /// </summary>
    public static (double Left, double Top, double Right, double Bottom) Reach(Effect effect, LayerBoxes boxes)
    {
        ArgumentNullException.ThrowIfNull(effect);
        ArgumentNullException.ThrowIfNull(boxes);
        (double Left, double Top, double Right, double Bottom) Reach(Effect e) => EffectMeasure.Reach(e, boxes);
        return effect switch
        {
            BlurEffect b => Grow(Reach(b.Picture), b.Radius.Points * 1.5),
            WarpEffect or TransformEffect or StreakBlurEffect when IsEndless(effect) => Reach(EffectTree.Inputs(effect)[0]), // no edge to move
            WarpEffect w => Grow(Reach(w.Picture), w.Amount.Points),
            TransformEffect t => Past(boxes.Drawn, Transformed(t, boxes)),
            StreakBlurEffect s => Streaked(s, boxes, Reach(s.Picture)),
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
            MaskEffect m => IsEndless(m.Picture) && !m.Invert ? Reach(m.Mask) : Reach(m.Picture),
            HeightNormalEffect n => Reach(n.Picture),
            LightEffect l => Reach(l.Normals),
            ShapeFillEffect s => ShapeMeasure.Box(s.Shape, boxes) is { } box ? Past(boxes.Drawn, box) : default,
            FillCopiesEffect f => ShapeMeasure.Box(new CopiesShape(f.Shape, f.Points), boxes) is { } box ? Past(boxes.Drawn, box) : default,
            PictureCopiesEffect p => ShapeMeasure.Copies(Held(p.Picture, boxes) ?? boxes.Drawn, p.Points, boxes) is { } box ? Past(boxes.Drawn, box) : default,
            CompositeEffect c => c.Mode is LookComposite.InFront or LookComposite.Behind ? Widest(Reach(c.Picture), Reach(c.Other))
                : c.Mode == LookComposite.Onto || (c.Mode == LookComposite.Inside && IsEndless(c.Picture)) ? Reach(c.Other) : Reach(c.Picture),
            _ => default,
        };
    }

    /// <summary>
    /// Whether the effect goes on for ever, as a noise or a picture laid over the card does, rather than ending somewhere past
    /// the layer. It is drawn as far as whatever else the look draws.
    /// </summary>
    public static bool IsEndless(Effect effect) => effect switch
    {
        SolidEffect or GradientEffect or NoiseEffect or PatternEffect or AssetEffect or ArtEffect or FinishLight => true,
        DistanceEffect { Side: LookSide.Across } => true, // black out to nowhere
        BlendEffect b => IsEndless(b.Below) || IsEndless(b.Above),
        MaskEffect m => IsEndless(m.Picture) && (m.Invert || IsEndless(m.Mask)),
        CompositeEffect { Mode: LookComposite.Inside } c => IsEndless(c.Picture) && IsEndless(c.Other),
        CompositeEffect { Mode: LookComposite.Outside } c => IsEndless(c.Picture),
        CompositeEffect { Mode: LookComposite.Onto } c => IsEndless(c.Other),
        CompositeEffect c => IsEndless(c.Picture) || IsEndless(c.Other),
        WarpEffect w => IsEndless(w.Picture),
        ShapeFillEffect or FillCopiesEffect or PictureCopiesEffect => false, // whatever picture is copied or steers the points
        _ => EffectTree.Inputs(effect) is [var only] && IsEndless(only),
    };

    /// <summary>The box the effect paints in, in the layer's points; null when it <see cref="IsEndless"/>.</summary>
    public static RectD? Painted(Effect effect, LayerBoxes boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        if (IsEndless(effect))
        {
            return null;
        }

        var (left, top, right, bottom) = Reach(effect, boxes);
        var d = boxes.Drawn;
        return new RectD(d.X - left, d.Y - top, d.Width + left + right, d.Height + top + bottom);
    }

    /// <summary>
    /// The box all that the effect draws is held in; null when it <see cref="IsEndless"/>. Unlike <see cref="Painted"/>, which always has the layer's own
    /// box in it, this is as small as a small shape drawn alone: what is copied many times shouldn't carry an empty layer along.
    /// </summary>
    public static RectD? Held(Effect effect, LayerBoxes boxes)
    {
        ArgumentNullException.ThrowIfNull(boxes);
        if (IsEndless(effect))
        {
            return null;
        }

        var nothing = new RectD(boxes.Outline.Centre.X, boxes.Outline.Centre.Y, 0, 0);
        RectD Of(Effect e) => Held(e, boxes) ?? boxes.Drawn;
        static RectD Wider(RectD r, double by) => new(r.X - by, r.Y - by, r.Width + (2 * by), r.Height + (2 * by));
        return effect switch
        {
            LayerPicture => boxes.Drawn,
            ShapeFillEffect s => ShapeMeasure.Box(s.Shape, boxes) ?? nothing,
            FillCopiesEffect f => ShapeMeasure.Box(new CopiesShape(f.Shape, f.Points), boxes) ?? nothing,
            PictureCopiesEffect p => ShapeMeasure.Copies(Of(p.Picture), p.Points, boxes) ?? nothing,
            FillEffect f => Of(f.Picture),
            OpacityEffect o => Of(o.Picture),
            HueSaturationEffect h => Of(h.Picture),
            BlurEffect b => Wider(Of(b.Picture), b.Radius.Points * 1.5),
            GrowEffect g => Wider(Of(g.Picture), Math.Max(0, g.Amount.Points)),
            OffsetEffect o => Of(o.Picture) is var r ? new RectD(r.X + o.X.Points, r.Y + o.Y.Points, r.Width, r.Height) : default,
            TransformEffect t => Transformed(t, Of(t.Picture), boxes.Outline),
            BlendEffect b when (Of(b.Below), Of(b.Above)) is var (x, y) =>
                RectD.FromCorners(Math.Min(x.X, y.X), Math.Min(x.Y, y.Y), Math.Max(x.Right, y.Right), Math.Max(x.Bottom, y.Bottom)),
            MaskEffect { Invert: false } m when !IsEndless(m.Picture) => Of(m.Picture),
            _ => Painted(effect, boxes),
        };
    }

    /// <summary>What a transform does to a point, in the layer's points: about its point of the layer's own box.</summary>
    public static Affine MatrixOf(TransformEffect transform, RectD outline)
    {
        ArgumentNullException.ThrowIfNull(transform);
        var about = transform.About switch
        {
            LookPivot.TopLeft => new PointD(outline.X, outline.Y),
            LookPivot.TopRight => new PointD(outline.Right, outline.Y),
            LookPivot.BottomLeft => new PointD(outline.X, outline.Bottom),
            LookPivot.BottomRight => new PointD(outline.Right, outline.Bottom),
            _ => outline.Centre,
        };
        return Affine.Translation(-about.X, -about.Y)
            .Then(Affine.Scale(transform.Across * (transform.MirrorAcross ? -1 : 1), transform.Down * (transform.MirrorDown ? -1 : 1)))
            .Then(Affine.Rotation(-transform.Turn))
            .Then(Affine.Translation(about.X, about.Y));
    }

    // Where the picture of a transform ends up.
    private static RectD Transformed(TransformEffect t, LayerBoxes boxes) => Transformed(t, Painted(t.Picture, boxes)!.Value, boxes.Outline);

    private static RectD Transformed(TransformEffect t, RectD from, RectD outline)
    {
        var m = MatrixOf(t, outline);
        return RectD.Around([m.Apply(new(from.X, from.Y)), m.Apply(new(from.Right, from.Y)), m.Apply(new(from.X, from.Bottom)), m.Apply(new(from.Right, from.Bottom))]);
    }

    private static (double, double, double, double) Past(RectD box, RectD to) =>
        (Math.Max(0, box.X - to.X), Math.Max(0, box.Y - to.Y), Math.Max(0, to.Right - box.Right), Math.Max(0, to.Bottom - box.Bottom));

    /// <summary>
    /// How far from a layer's middle a streak around or out from it is as long as asked: half the box's longer side.
    /// </summary>
    public static double StreakRadius(RectD outline) => Math.Max(Math.Max(outline.Width, outline.Height) / 2, 0.01);

    // Half the streak each way, longer beyond the box's edge as it is shorter within it.
    private static (double, double, double, double) Streaked(StreakBlurEffect s, LayerBoxes boxes, (double L, double T, double R, double B) from)
    {
        var half = Math.Abs(s.Length.Points) / 2;
        if (s.Way == LookStreak.AlongAngle)
        {
            var a = s.Angle * Math.PI / 180;
            var (x, y) = (Math.Abs(Math.Cos(a)) * half, Math.Abs(Math.Sin(a)) * half);
            return (from.L + x, from.T + y, from.R + x, from.B + y);
        }

        var (d, middle) = (boxes.Drawn, boxes.Outline.Centre);
        var x0 = Math.Max(Math.Abs(d.X - from.L - middle.X), Math.Abs(d.Right + from.R - middle.X));
        var y0 = Math.Max(Math.Abs(d.Y - from.T - middle.Y), Math.Abs(d.Bottom + from.B - middle.Y));
        var share = half / StreakRadius(boxes.Outline);
        var furthest = Math.Sqrt((x0 * x0) + (y0 * y0));
        return Grow(from, furthest * (s.Way == LookStreak.OutFromMiddle ? Math.Exp(share) - 1 : Math.Min(share, 2)));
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
    /// <summary>The outline the layer is cut to, a torn edge say; null for the layer as it is. Cut, it is still drawn in vectors.</summary>
    public LookShape? Clip { get; init; }

    /// <summary>Whether a part is only shapes, each filled with one colour: print keeps it in vectors, in those colours' own inks.</summary>
    public static bool IsShapes(Effect part) => part is ShapeFillEffect or FillCopiesEffect;

    public static EffectParts Of(Effect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (effect is LayerPicture)
        {
            return new EffectParts([], true, []);
        }

        if (effect is EmptyPicture)
        {
            return new EffectParts([], false, []);
        }

        if (effect is MaskEffect { Picture: LayerPicture, Mask: ShapeFillEffect { Opacity: >= 1 } cut, Brightness: false, Invert: false })
        {
            return new EffectParts([], true, []) { Clip = cut.Shape };
        }

        // What is laid onto the layer is over it, cut to where it covers; one colour stays one colour, for its own ink.
        if (effect is CompositeEffect { Mode: LookComposite.Onto } onto && Of(onto.Other) is { Layer: true } beneath)
        {
            Effect kept = onto.Picture is FillEffect fill
                ? fill with { Picture = new CompositeEffect(fill.Picture, onto.Other, LookComposite.Inside) }
                : new CompositeEffect(onto.Picture, onto.Other, LookComposite.Inside);
            return beneath with { Over = [.. beneath.Over, kept] };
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

            // Shapes over shapes are the same drawn one after the other.
            if (!below.Layer && !above.Layer && below.Under.All(IsShapes) && above.Under.All(IsShapes))
            {
                return below with { Under = [.. below.Under, .. above.Under] };
            }
        }

        return new EffectParts([effect], false, []);
    }
}
