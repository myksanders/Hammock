using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Looks;

/// <summary>A recipe that comes with Hammock: a key for its name in the user's language, and the recipe.</summary>
public sealed record BuiltInRecipe(string Key, LookRecipe Recipe);

/// <summary>
/// The classic effects (decision B), built only from the catalogue's nodes as groups anyone can open and change
/// (ADR 0045, ADR 0048). Each shows a picture editor's familiar settings on the group itself (colour, opacity, angle,
/// distance, spread, size…) so adding one feels like a panel; what isn't on the group, such as a blend mode, is a
/// node inside it. Those that follow the layer's outline also take its shape (ADR 0061). They are code, as the catalogue is; their names are keys the app shows in the user's language.
/// </summary>
public static class BuiltInRecipes
{
    public const string DropShadow = "drop-shadow";
    public const string InnerShadow = "inner-shadow";
    public const string OuterGlow = "outer-glow";
    public const string InnerGlow = "inner-glow";
    public const string Bevel = "bevel";
    public const string Emboss = "emboss";
    public const string ColourAdjust = "colour-adjust";
    public const string ColourOverlay = "colour-overlay";
    public const string GradientOverlay = "gradient-overlay";
    public const string Outline = "outline";
    public const string InnerOutline = "inner-outline";
    public const string FauxFoil = "faux-foil"; // "foil" is kept for real foil, a printing plate of its own
    public const string Halftone = "halftone";
    public const string WornInk = "worn-ink";
    public const string Letterpress = "letterpress";
    public const string BrushedMetal = "brushed-metal";
    public const string Cloth = "cloth";
    public const string Studs = "studs";
    public const string Sunburst = "sunburst";
    public const string Scatter = "scatter";
    public const string Count = "count";
    public const string RoughEdge = "rough-edge";
    public const string Dashes = "dashes";
    public const string FoilEdge = "foil-edge"; // real foil from here on (ADR 0062)
    public const string FoilSparkle = "foil-sparkle";
    public const string Raised = "raised";

    private static readonly RgbColour Glow = new(0xFF, 0xFF, 0xBE);

    public static IReadOnlyList<BuiltInRecipe> All { get; } =
    [
        new(DropShadow, MakeDropShadow()),
        new(InnerShadow, MakeInner(InnerShadow, RgbColour.Black, Length.Millimetre(0.5m), Length.Millimetre(0.8m))),
        new(OuterGlow, MakeOuterGlow()),
        new(InnerGlow, MakeInner(InnerGlow, Glow, null, Length.Millimetre(1))),
        new(Bevel, MakeBevel(Bevel, LookSide.Inside)),
        new(Emboss, MakeBevel(Emboss, LookSide.Across)),
        new(ColourAdjust, MakeColourAdjust()),
        new(ColourOverlay, MakeColourOverlay()),
        new(GradientOverlay, MakeGradientOverlay()),
        new(Outline, MakeOutline()),
        new(InnerOutline, MakeInnerOutline()),
        new(FauxFoil, MakeFauxFoil()),
        new(Halftone, MakeHalftone()),
        new(WornInk, MakeWornInk()),
        new(Letterpress, MakeLetterpress()),
        new(BrushedMetal, MakeBrushedMetal()),
        new(Cloth, MakeCloth()),
        new(Studs, MakeStuds()),
        new(Sunburst, MakeSunburst()),
        new(Scatter, MakeScatter()),
        new(Count, MakeCount()),
        new(RoughEdge, MakeRoughEdge()),
        new(Dashes, MakeDashes()),
        new(FoilEdge, MakeFoilEdge()),
        new(FoilSparkle, MakeFoilSparkle()),
        new(Raised, MakeRaised()),
    ];

    /// <summary>
    /// A soft shadow behind the layer: its coverage grown by the spread, blurred by the rest of the size, moved away
    /// from the light and filled with a colour, with the layer drawn over it. A normal blend at full strength, so in
    /// print the layer stays sharp and the shadow is in its colour's own inks (ADR 0046).
    /// </summary>
    private static LookRecipe MakeDropShadow()
    {
        var b = new Builder();
        var blurred = b.SpreadAndBlur(b.Add("picture.alpha", 0, 160, b.Picture, "Picture"), 180, 160);
        var moved = b.Add("picture.offset", 540, 160, blurred, "Picture");
        var fill = b.Add("picture.fill", 720, 160, moved, "Picture");
        var blend = b.Blend(fill, b.Picture, 900, "normal");
        b.Expose("Colour", PortType.Colour, new ColourSetting(RgbColour.Black), (fill, "Colour"));
        b.Expose("Opacity", PortType.Number, new NumberSetting(75), (fill, "Opacity"));
        b.Direction(moved, 540, 320, Length.Millimetre(0.7m));
        b.ExposeSpreadAndSize("Spread", Length.Millimetre(0.8m));
        return b.Done(DropShadow, blend);
    }

    /// <summary>
    /// A shadow or glow inside the layer's edge: everything outside the layer, grown in by the choke, blurred by the
    /// rest of the size, moved away from the light when there is a <paramref name="distance"/>, filled with a colour
    /// and kept only inside the layer, over it.
    /// </summary>
    private static LookRecipe MakeInner(string key, Colour colour, Length? distance, Length size)
    {
        var b = new Builder();
        var solid = b.Add("picture.solid", 0, 160, null, null, ("Colour", new ColourSetting(RgbColour.Black)));
        var outside = b.Add("picture.mask", 180, 160, solid, "Picture", ("Invert", new YesNoSetting(true)));
        b.Wire(b.Picture, outside, "Mask");
        var blurred = b.SpreadAndBlur(outside, 360, 160);
        var moved = distance is null ? null : b.Add("picture.offset", 720, 160, blurred, "Picture");
        var last = moved ?? blurred;

        var fill = b.Add("picture.fill", 900, 160, last, "Picture");
        var inside = b.Add("picture.mask", 1080, 160, fill, "Picture");
        b.Wire(b.Picture, inside, "Mask");
        var blend = b.Blend(b.Picture, inside, 1260, "normal");
        b.Expose("Colour", PortType.Colour, new ColourSetting(colour), (fill, "Colour"));
        b.Expose("Opacity", PortType.Number, new NumberSetting(75), (fill, "Opacity"));
        if (moved is not null && distance is { } d)
        {
            b.Direction(moved, 720, 320, d);
        }

        b.ExposeSpreadAndSize("Choke", size);
        return b.Done(key, blend);
    }

    /// <summary>A soft glow round the layer: its coverage grown by the spread, blurred by the rest of the size and filled, under it.</summary>
    private static LookRecipe MakeOuterGlow()
    {
        var b = new Builder();
        var blurred = b.SpreadAndBlur(b.Add("picture.alpha", 0, 160, b.Picture, "Picture"), 180, 160);
        var fill = b.Add("picture.fill", 540, 160, blurred, "Picture");
        var blend = b.Blend(fill, b.Picture, 720, "normal");
        b.Expose("Colour", PortType.Colour, new ColourSetting(Glow), (fill, "Colour"));
        b.Expose("Opacity", PortType.Number, new NumberSetting(75), (fill, "Opacity"));
        b.ExposeSpreadAndSize("Spread", Length.Millimetre(1.5m));
        return b.Done(OuterGlow, blend);
    }

    /// <summary>
    /// A raised edge lit by the light: how far each point is from the edge (inside it for a bevel; across it for an
    /// emboss) is its height, softened, turned into slopes and lit. The parts lit more than a flat surface are screened
    /// over the layer in the highlight colour, the parts lit less multiplied in the shadow colour.
    /// </summary>
    private static LookRecipe MakeBevel(string key, LookSide side)
    {
        var b = new Builder();
        var distance = b.Add("picture.distance", 0, 160, b.Picture, "Picture", ("Side", new ChoiceSetting(side.ToString().ToLowerInvariant())));
        var soft = b.Add("picture.blur", 180, 160, distance, "Picture");
        var shaped = soft;
        if (side == LookSide.Inside)
        {
            shaped = b.Add("picture.mask", 360, 160, soft, "Picture");
            b.Wire(b.Picture, shaped, "Mask");
        }

        var normals = b.Add("picture.height-to-normal", 540, 160, shaped, "Picture");
        var depth = b.Add("value.scale-length", 360, 360, null, null);
        b.Wire(depth, "Length", normals, "Depth");
        var high = b.Add(NodeCatalogue.Light, 720, 80, normals, "Normals", ("Part", new ChoiceSetting("highlights")));
        var low = b.Add(NodeCatalogue.Light, 720, 300, normals, "Normals", ("Part", new ChoiceSetting("shadows")));
        var highFaded = b.Add("picture.opacity", 900, 80, high, "Picture");
        var lowFaded = b.Add("picture.opacity", 900, 300, low, "Picture");
        var lit = b.Blend(b.Picture, highFaded, 1080, "screen");
        var shaded = b.Blend(lit, lowFaded, 1260, "multiply");
        b.Expose("Depth", PortType.Number, new NumberSetting(100), (depth, "Percent"));
        b.Expose("Size", PortType.Length, new LengthSetting(Length.Millimetre(1)), (distance, "Range"), (depth, "Length"));
        b.Expose("Soften", PortType.Length, new LengthSetting(Length.Millimetre(0.2m)), (soft, "Radius"));
        b.Expose("Angle", PortType.Number, new NumberSetting(120), (high, "Angle"), (low, "Angle"));
        b.Expose("Altitude", PortType.Number, new NumberSetting(30), (high, "Altitude"), (low, "Altitude"));
        b.Expose("Project light", PortType.YesNo, new YesNoSetting(true), (high, "Project light"), (low, "Project light"));
        b.Expose("Highlight colour", PortType.Colour, new ColourSetting(RgbColour.White), (high, "Colour"));
        b.Expose("Highlight opacity", PortType.Number, new NumberSetting(75), (highFaded, "Opacity"));
        b.Expose("Shadow colour", PortType.Colour, new ColourSetting(RgbColour.Black), (low, "Colour"));
        b.Expose("Shadow opacity", PortType.Number, new NumberSetting(75), (lowFaded, "Opacity"));
        return b.Done(key, shaded);
    }

    private static LookRecipe MakeColourAdjust()
    {
        var b = new Builder();
        var adjust = b.Add("colour.hue-saturation", 0, 0, b.Picture, "Picture");
        b.Expose("Hue", PortType.Number, new NumberSetting(0), (adjust, "Hue"));
        b.Expose("Saturation", PortType.Number, new NumberSetting(0), (adjust, "Saturation"));
        b.Expose("Brightness", PortType.Number, new NumberSetting(0), (adjust, "Brightness"));
        return b.Done(ColourAdjust, adjust);
    }

    private static LookRecipe MakeColourOverlay()
    {
        var b = new Builder();
        var fill = b.Add("picture.fill", 0, 160, b.Picture, "Picture");
        var blend = b.Blend(b.Picture, fill, 180, "normal");
        b.Expose("Colour", PortType.Colour, new ColourSetting(new RgbColour(0xFF, 0, 0)), (fill, "Colour"));
        b.Expose("Opacity", PortType.Number, new NumberSetting(100), (fill, "Opacity"));
        return b.Done(ColourOverlay, blend);
    }

    private static LookRecipe MakeGradientOverlay()
    {
        var b = new Builder();
        var gradient = b.Add("picture.gradient", 0, 160, null, null);
        var inside = b.Add("picture.mask", 180, 160, gradient, "Picture");
        b.Wire(b.Picture, inside, "Mask");
        var faded = b.Add("picture.opacity", 360, 160, inside, "Picture");
        var blend = b.Blend(b.Picture, faded, 540, "normal");
        b.Expose("Start", PortType.Colour, new ColourSetting(RgbColour.Black), (gradient, "Start"));
        b.Expose("End", PortType.Colour, new ColourSetting(RgbColour.White), (gradient, "End"));
        b.Expose("Angle", PortType.Number, new NumberSetting(90), (gradient, "Angle"));
        b.Expose("Opacity", PortType.Number, new NumberSetting(100), (faded, "Opacity"));
        return b.Done(GradientOverlay, blend);
    }

    /// <summary>
    /// A solid line around the layer, following what is see-through in it: its coverage grown by the size and filled,
    /// under it, so the line never covers any of the layer (as around text, ADR 0051).
    /// </summary>
    private static LookRecipe MakeOutline()
    {
        var b = new Builder();
        var grown = b.Add("picture.grow", 180, 160, b.Add("picture.alpha", 0, 160, b.Picture, "Picture"), "Picture");
        var fill = b.Add("picture.fill", 360, 160, grown, "Picture");
        var blend = b.Blend(fill, b.Picture, 540, "normal");
        b.Expose("Colour", PortType.Colour, new ColourSetting(RgbColour.Black), (fill, "Colour"));
        b.Expose("Opacity", PortType.Number, new NumberSetting(100), (fill, "Opacity"));
        b.Expose("Size", PortType.Length, new LengthSetting(Length.Millimetre(0.5m)), (grown, "Amount"));
        return b.Done(Outline, blend);
    }

    /// <summary>A solid line just inside the layer's edge, over it: the layer filled, less itself shrunk by the size.</summary>
    private static LookRecipe MakeInnerOutline()
    {
        var b = new Builder();
        var shrunk = b.Add("picture.shrink", 0, 320, b.Picture, "Picture");
        var fill = b.Add("picture.fill", 0, 160, b.Picture, "Picture");
        var ring = b.Add("picture.mask", 180, 160, fill, "Picture", ("Invert", new YesNoSetting(true)));
        b.Wire(shrunk, ring, "Mask");
        var blend = b.Blend(b.Picture, ring, 360, "normal");
        b.Expose("Colour", PortType.Colour, new ColourSetting(RgbColour.Black), (fill, "Colour"));
        b.Expose("Opacity", PortType.Number, new NumberSetting(100), (fill, "Opacity"));
        b.Expose("Size", PortType.Length, new LengthSetting(Length.Millimetre(0.5m)), (shrunk, "Amount"));
        return b.Done(InnerOutline, blend);
    }

    /// <summary>
    /// Metal leaf over the layer (plan: nodes-materials). The layer's edge rises over the relief, and how much light each
    /// slope catches runs through a row of metal colours several times over, as leaf mirrors a room. A faint light across the
    /// layer keeps its flat parts from being one colour. The bright parts of the relief shine on top.
    /// </summary>
    private static LookRecipe MakeFauxFoil()
    {
        var b = new Builder();
        var distance = b.Add("picture.distance", 0, 160, b.Picture, "Picture");
        var soft = b.Add("picture.blur", 180, 160, distance, "Picture");
        var height = b.Add("picture.mask", 360, 160, soft, "Picture");
        b.Wire(b.Picture, height, "Mask");
        var slopes = b.Add("picture.height-to-normal", 540, 160, height, "Picture");
        var normals = b.Add("picture.blur", 540, 380, slopes, "Picture", ("Radius", new LengthSetting(Length.Millimetre(0.3m)))); // or tiny steps in the slope show in the colours
        var lit = b.Add(NodeCatalogue.Light, 720, 160, normals, "Normals");
        var room = b.Add("picture.gradient", 720, 380, null, null, ("Angle", new NumberSetting(65)));
        var seen = b.Add("picture.blend", 900, 160, lit, "Below", ("Opacity", new NumberSetting(50)));
        b.Wire(room, seen, "Above");

        LookNode Leaf(decimal y, int repeat, params (double Place, int Colour)[] row) => b.Add(
            "colour.gradient-map", 1080, y, seen, "Picture",
            ("Shadows", Rgb(row[0].Colour)), ("Highlights", Rgb(row[^1].Colour)), ("Repeat", new NumberSetting(repeat)),
            (NodeCatalogue.MoreColours, new ColoursSetting([.. row[1..^1].Select(c => new PlacedColour(c.Place, Rgb(c.Colour).Colour))])));

        var gold = Leaf(160, 3, (0, 0xB9812A), (0.18, 0xE9BE55), (0.32, 0xFFF3C0), (0.45, 0xF0C75C), (0.68, 0x9A6218), (0.84, 0xD9A33D), (1, 0xB9812A));
        var silver = Leaf(400, 3, (0, 0x8E98A3), (0.18, 0xD3DAE0), (0.32, 0xFFFFFF), (0.45, 0xCDD6DE), (0.68, 0x67727E), (0.84, 0xB4BEC8), (1, 0x8E98A3));
        var rainbow = Leaf(640, 3, (0, 0x5CC9C5), (0.17, 0x9BE8B4), (0.33, 0xF7E27E), (0.5, 0xF2A072), (0.67, 0xD487BE), (0.83, 0x9A93DC), (1, 0x5CC9C5));
        var leaf = b.Add("logic.choose-picture", 1260, 160, null, null, ("When 1", new TextSetting("gold")), ("When 2", new TextSetting("silver")), ("When 3", new TextSetting("rainbow")));
        b.Wire(gold, leaf, "Value 1");
        b.Wire(silver, leaf, "Value 2");
        b.Wire(rainbow, leaf, "Value 3");
        b.Wire(gold, leaf, "Otherwise");
        var cut = b.Add("picture.mask", 1440, 160, null, null);
        b.Wire(leaf, "Result", cut, "Picture");
        b.Wire(b.Picture, cut, "Mask");

        var high = b.Add(NodeCatalogue.Light, 1440, 400, normals, "Normals", ("Part", new ChoiceSetting("highlights")));
        var low = b.Add(NodeCatalogue.Light, 1440, 640, normals, "Normals", ("Part", new ChoiceSetting("shadows")), ("Colour", Rgb(0x1C1030)));
        var highFaded = b.Add("picture.opacity", 1620, 400, high, "Picture");
        var lowFaded = b.Add("picture.opacity", 1620, 640, low, "Picture", ("Opacity", new NumberSetting(45)));
        var shaded = b.Blend(cut, lowFaded, 1800, "multiply");
        var shining = b.Blend(shaded, highFaded, 1980, "screen");
        b.Expose("Colours", PortType.Text, new TextSetting("gold"), (leaf, "Key"));
        b.Expose("Shift", PortType.Number, new NumberSetting(0), (gold, "Shift"), (silver, "Shift"), (rainbow, "Shift"));
        b.Expose("Relief", PortType.Length, new LengthSetting(Length.Millimetre(1.5m)), (distance, "Range"), (slopes, "Depth"));
        b.Expose("Soften", PortType.Length, new LengthSetting(Length.Millimetre(0.3m)), (soft, "Radius"));
        b.Expose("Shine", PortType.Number, new NumberSetting(60), (highFaded, "Opacity"));
        b.Lights(120, 40, lit, high, low);
        return b.Done(FauxFoil, shining);
    }

    /// <summary>
    /// Dots of one ink over the layer, thicker where it is darker, as a coarse print screen makes them: the layer turned
    /// over is the tone of a pattern of dots, filled with the ink and kept inside the layer.
    /// </summary>
    private static LookRecipe MakeHalftone()
    {
        var b = new Builder();
        var darkness = b.Add("colour.invert", 0, 160, b.Picture, "Picture");
        var tone = b.Add("colour.levels", 0, 400, darkness, "Picture", ("Black", new NumberSetting(20))); // the lightest parts stay clear
        var white = b.Add("value.map-range", -180, 400, null, null,
            ("From low", new NumberSetting(100)), ("From high", new NumberSetting(200)), ("To low", new NumberSetting(100)), ("To high", new NumberSetting(30)));
        b.Wire(white, "Number", tone, "White");
        var dots = b.Add("picture.pattern", 180, 160, tone, "Tone", ("Kind", new ChoiceSetting("dots")));
        var ink = b.Add("picture.solid", 180, 400, null, null);
        var inked = b.Add("picture.mask", 360, 160, ink, "Picture", ("Use", new ChoiceSetting("brightness")));
        b.Wire(dots, inked, "Mask");
        var inside = b.Add("picture.mask", 540, 160, inked, "Picture");
        b.Wire(b.Picture, inside, "Mask");
        var blend = b.Blend(b.Picture, inside, 720, "normal");
        b.Expose("Ink", PortType.Colour, new ColourSetting(new RgbColour(0x12, 0x13, 0x1A)), (ink, "Colour"));
        b.Expose("Size", PortType.Length, new LengthSetting(Length.Millimetre(1)), (dots, "Size"));
        b.Expose("Angle", PortType.Number, new NumberSetting(20), (dots, "Angle"));
        b.Expose("Strength", PortType.Number, new NumberSetting(100), (dots, "Thickness"), (white, "Number")); // past 100 it darkens the tone instead
        return b.Done(Halftone, blend);
    }

    /// <summary>
    /// Ink that didn't take everywhere, as from a rubber stamp: a noise pushes the edge about, and where two noises
    /// together (large patches and fine grain) are darker than the wear, the ink is missing.
    /// </summary>
    private static LookRecipe MakeWornInk()
    {
        var b = new Builder();
        var rough = b.Add("picture.noise", 0, 160, null, null, ("Size", new LengthSetting(Length.Millimetre(0.5m))), ("Detail", new NumberSetting(2)));
        var warped = b.Add("picture.warp", 180, 0, b.Picture, "Picture");
        b.Wire(rough, warped, "By");
        var patches = b.Add("picture.noise", 0, 420, null, null, ("Size", new LengthSetting(Length.Millimetre(6))), ("Detail", new NumberSetting(2)));
        var grain = b.Add("picture.noise", 180, 420, null, null, ("Detail", new NumberSetting(2)));
        var both = b.Add("picture.blend", 360, 420, patches, "Below", ("Opacity", new NumberSetting(62)));
        b.Wire(grain, both, "Above");
        var gone = b.Add("colour.threshold", 540, 420, both, "Picture");
        var worn = b.Add("picture.mask", 720, 0, warped, "Picture", ("Use", new ChoiceSetting("brightness")));
        b.Wire(gone, worn, "Mask");
        var level = b.Add("value.map-range", 360, 640, null, null, ("From high", new NumberSetting(100)), ("To low", new NumberSetting(15)), ("To high", new NumberSetting(75)));
        b.Wire(level, "Number", gone, "Level");
        b.Expose("Wear", PortType.Number, new NumberSetting(35), (level, "Number"));
        b.Expose("Roughness", PortType.Length, new LengthSetting(Length.Millimetre(0.1m)), (warped, "Amount"));
        b.Expose("Grain", PortType.Length, new LengthSetting(Length.Millimetre(0.3m)), (grain, "Size"));
        b.Expose("Seed", PortType.Number, new NumberSetting(0), (rough, "Seed"), (patches, "Seed"), (grain, "Seed"));
        b.Expose("Per card", PortType.YesNo, new YesNoSetting(true), (rough, "Per card"), (patches, "Per card"), (grain, "Per card"));
        return b.Done(WornInk, worn);
    }

    /// <summary>
    /// The layer pressed into thick paper: its coverage is a hollow that is shaded inside along the near edge and
    /// catches the light just past the far one, and the paper's fibres show through the ink. A layer larger than the card has no
    /// edge to see, and becomes the paper.
    /// </summary>
    private static LookRecipe MakeLetterpress()
    {
        var b = new Builder();
        var fibres = b.Add("picture.noise", 0, 420, null, null, ("Kind", new ChoiceSetting("fibres")), ("Size", new LengthSetting(Length.Millimetre(1.2m))), ("Detail", new NumberSetting(3)), ("Per card", new YesNoSetting(false)));
        var paper = b.Add("picture.height-to-normal", 180, 420, fibres, "Picture");
        var grainDepth = b.Add("value.scale-length", 0, 640, null, null, ("Length", new LengthSetting(Length.Millimetre(0.1m))));
        b.Wire(grainDepth, "Length", paper, "Depth");
        var grainHigh = b.Add(NodeCatalogue.Light, 360, 420, paper, "Normals", ("Part", new ChoiceSetting("highlights")));
        var grainLow = b.Add(NodeCatalogue.Light, 360, 640, paper, "Normals", ("Part", new ChoiceSetting("shadows")), ("Colour", Rgb(0x2A1C10)));
        var lightOn = b.Add("picture.mask", 540, 420, grainHigh, "Picture");
        b.Wire(b.Picture, lightOn, "Mask");
        var darkOn = b.Add("picture.mask", 540, 640, grainLow, "Picture");
        b.Wire(b.Picture, darkOn, "Mask");

        var coverage = b.Add("picture.fill", 0, 900, b.Picture, "Picture", ("Colour", Rgb(0xFFFFFF)));
        var wall = b.Add("picture.blur", 180, 900, coverage, "Picture");
        var walls = b.Add("picture.height-to-normal", 360, 900, wall, "Picture");
        var press = b.Add("value.scale-length", 180, 1120, null, null, ("Percent", new NumberSetting(-150)));
        b.Wire(press, "Length", walls, "Depth");
        var wallHigh = b.Add(NodeCatalogue.Light, 540, 900, walls, "Normals", ("Part", new ChoiceSetting("highlights")));
        var wallLow = b.Add(NodeCatalogue.Light, 540, 1120, walls, "Normals", ("Part", new ChoiceSetting("shadows")), ("Colour", Rgb(0x120C08)));

        var one = b.Blend(b.Picture, darkOn, 720, "multiply", 60);
        var two = b.Blend(one, lightOn, 900, "screen");
        var shade = b.Add("picture.mask", 720, 1120, wallLow, "Picture");
        b.Wire(b.Picture, shade, "Mask");
        var lip = b.Add("picture.mask", 720, 900, wallHigh, "Picture", ("Invert", new YesNoSetting(true)));
        b.Wire(b.Picture, lip, "Mask");
        var three = b.Blend(two, shade, 1080, "multiply", 60);
        var four = b.Blend(three, lip, 1260, "normal");
        b.Expose("Depth", PortType.Length, new LengthSetting(Length.Millimetre(0.4m)), (wall, "Radius"), (press, "Length"));
        b.Expose("Paper grain", PortType.Number, new NumberSetting(50), (grainDepth, "Percent"));
        b.Lights(120, 45, grainHigh, grainLow, wallHigh, wallLow);
        return b.Done(Letterpress, four);
    }

    /// <summary>
    /// The layer cut from sheet metal: fine marks all one way (or in rings), the soft bands of light that brushing gives, and
    /// a narrow edge catching the light.
    /// </summary>
    private static LookRecipe MakeBrushedMetal()
    {
        var b = new Builder();
        var colour = b.Add("picture.solid", 0, 160, null, null);
        var grain = b.Add("picture.noise", 0, 420, null, null, ("Size", new LengthSetting(Length.Millimetre(0.25m))), ("Detail", new NumberSetting(3)), ("Per card", new YesNoSetting(false)));
        var along = b.Add("picture.streak-blur", 180, 420, grain, "Picture", ("Length", new LengthSetting(Length.Millimetre(14))));
        var round = b.Add("picture.streak-blur", 180, 640, grain, "Picture", ("Length", new LengthSetting(Length.Millimetre(14))), ("Way", new ChoiceSetting("around-middle")));
        ColoursSetting Bands(params (double Place, int Colour)[] row) => new([.. row.Select(c => new PlacedColour(c.Place, Rgb(c.Colour).Colour))]);
        var sheen = b.Add("picture.gradient", 180, 860, null, null, ("Start", Rgb(0x707070)), ("End", Rgb(0x686868)), ("Angle", new NumberSetting(75)),
            (NodeCatalogue.MoreColours, Bands((0.22, 0xD8D8D8), (0.42, 0x747474), (0.6, 0xB8B8B8), (0.78, 0x909090))));
        var cone = b.Add("picture.gradient", 180, 1080, null, null, ("Start", Rgb(0xD8D8D8)), ("End", Rgb(0xD8D8D8)), ("Style", new ChoiceSetting("around")), ("Angle", new NumberSetting(35)),
            (NodeCatalogue.MoreColours, Bands((0.13, 0x585858), (0.26, 0xB4B4B4), (0.38, 0x7C7C7C), (0.52, 0xE4E4E4), (0.65, 0x585858), (0.78, 0xACACAC), (0.89, 0x787878))));
        LookNode Pick(decimal y, LookNode ifRound, LookNode ifStraight)
        {
            var pick = b.Add("logic.choose-picture", 360, y, ifStraight, "Value 1", ("When 1", new TextSetting("straight")), ("When 2", new TextSetting("round")));
            b.Wire(ifRound, pick, "Value 2");
            b.Wire(ifStraight, pick, "Otherwise");
            return pick;
        }

        var marks = Pick(420, round, along);
        var light = Pick(860, cone, sheen);
        var sharp = b.Add("colour.levels", 540, 420, null, null, ("Black", new NumberSetting(38)), ("White", new NumberSetting(62)));
        b.Wire(marks, "Result", sharp, "Picture");
        var shone = b.Add("picture.blend", 540, 160, colour, "Below", ("Mode", new ChoiceSetting("hard-light")), ("Opacity", new NumberSetting(80)));
        b.Wire(light, "Result", shone, "Above");
        var brushed = b.Add("picture.blend", 720, 160, shone, "Below", ("Mode", new ChoiceSetting("overlay")));
        b.Wire(sharp, brushed, "Above");
        var cut = b.Add("picture.mask", 900, 160, brushed, "Picture");
        b.Wire(b.Picture, cut, "Mask");

        var distance = b.Add("picture.distance", 540, 700, b.Picture, "Picture");
        var normals = b.Add("picture.height-to-normal", 720, 700, distance, "Picture");
        var high = b.Add(NodeCatalogue.Light, 900, 700, normals, "Normals", ("Part", new ChoiceSetting("highlights")));
        var low = b.Add(NodeCatalogue.Light, 900, 920, normals, "Normals", ("Part", new ChoiceSetting("shadows")), ("Colour", Rgb(0x181C22)));
        var highIn = b.Add("picture.mask", 1080, 700, high, "Picture");
        b.Wire(b.Picture, highIn, "Mask");
        var lowIn = b.Add("picture.mask", 1080, 920, low, "Picture");
        b.Wire(b.Picture, lowIn, "Mask");
        var lowFaded = b.Add("picture.opacity", 1260, 920, lowIn, "Picture", ("Opacity", new NumberSetting(50)));
        var shaded = b.Blend(cut, lowFaded, 1260, "multiply");
        var edged = b.Blend(shaded, highIn, 1440, "screen");
        b.Expose("Colour", PortType.Colour, new ColourSetting(new RgbColour(0xA9, 0xB4, 0xBF)), (colour, "Colour"));
        b.Expose("Grain", PortType.Number, new NumberSetting(35), (brushed, "Opacity"));
        b.Expose("Brushing", PortType.Text, new TextSetting("straight"), (marks, "Key"), (light, "Key"));
        b.Expose("Edge", PortType.Length, new LengthSetting(Length.Millimetre(0.6m)), (distance, "Range"), (normals, "Depth"));
        b.Lights(120, 40, high, low);
        return b.Done(BrushedMetal, edged);
    }

    /// <summary>
    /// The layer printed on cloth: a weave of rounded threads and large soft folds, both lit, over the layer's own colours
    /// tinted by the cloth's.
    /// </summary>
    private static LookRecipe MakeCloth()
    {
        var b = new Builder();
        var dye = b.Add("picture.fill", 0, 160, b.Picture, "Picture");
        var dyed = b.Blend(b.Picture, dye, 180, "multiply");
        var weave = b.Add("picture.pattern", 0, 420, null, null, ("Kind", new ChoiceSetting("weave")), ("Edge", new ChoiceSetting("rounded")), ("Thickness", new NumberSetting(85)));
        var threads = b.Add("picture.height-to-normal", 180, 420, weave, "Picture");
        var threadDepth = b.Add("value.scale-length", 0, 700, null, null, ("Percent", new NumberSetting(22)));
        b.Wire(threadDepth, "Length", threads, "Depth");
        var folds = b.Add("picture.noise", 0, 900, null, null, ("Size", new LengthSetting(Length.Millimetre(9))), ("Stretch", new NumberSetting(3)), ("Angle", new NumberSetting(62)), ("Per card", new YesNoSetting(false)));
        var drape = b.Add("picture.height-to-normal", 180, 900, folds, "Picture");
        var foldDepth = b.Add("value.scale-length", 0, 1160, null, null, ("Length", new LengthSetting(Length.Millimetre(3.5m))));
        b.Wire(foldDepth, "Length", drape, "Depth");
        var between = b.Add("picture.mask", 180, 200, weave, "Picture");
        b.Wire(b.Picture, between, "Mask");
        var last = b.Blend(dyed, between, 360, "multiply", 18);
        var lights = new List<LookNode>();
        foreach (var (normals, y, opacity) in new[] { (threads, 420m, 70), (drape, 900m, 75) })
        {
            foreach (var (part, mode, down, colour) in new[] { ("shadows", "multiply", 0m, 0x4A3420), ("highlights", "screen", 220m, 0xE8DCC8) })
            {
                var light = b.Add(NodeCatalogue.Light, 360, y + down, normals, "Normals", ("Part", new ChoiceSetting(part)), ("Colour", Rgb(colour)));
                var inside = b.Add("picture.mask", 540, y + down, light, "Picture");
                b.Wire(b.Picture, inside, "Mask");
                last = b.Blend(last, inside, 720 + (lights.Count * 180), mode, opacity);
                lights.Add(light);
            }
        }

        b.Expose("Colour", PortType.Colour, new ColourSetting(RgbColour.White), (dye, "Colour"));
        b.Expose("Weave size", PortType.Length, new LengthSetting(Length.Millimetre(0.6m)), (weave, "Size"), (threadDepth, "Length"));
        b.Expose("Folds", PortType.Number, new NumberSetting(100), (foldDepth, "Percent"));
        b.Lights(120, 45, [.. lights]);
        return b.Done(Cloth, last);
    }

    /// <summary>
    /// Round studs along the layer's edge (plan: nodes-geometry), lit by the project's light. Each is four discs at one point: a shadow moved away
    /// from the light, a dark rim, the stud a little towards the light, and a shine further towards it. All stay sharp shapes in print.
    /// </summary>
    private static LookRecipe MakeStuds()
    {
        var b = new Builder(roomy: true);
        var edge = b.Add("points.edge", 0, 160, null, null, ("Space by", new ChoiceSetting("spacing")), ("Facing", new ChoiceSetting("upright")));
        b.Wire(b.Picture, "Shape", edge, "Shape");
        var disc = b.Add("shape.make", 0, 520, null, null);
        var rim = b.Add("value.mix-colours", 0, 760, null, null, ("B", Rgb(0x2E1200)), ("Amount", new NumberSetting(72)));
        var (away, direction) = (new List<LookNode>(), new List<LookNode>());

        // One of the discs at every point, a share of the stud's size across and moved by a share of it.
        LookNode Discs(int row, int size, int distance, LookValue? colour, int opacity)
        {
            var (y, from) = (160m + (row * 260), disc);
            if (size != 100 || distance != 0)
            {
                away.Add(b.Add("value.scale-length", 200, y, null, null, ("Percent", new NumberSetting(distance))));
                direction.Add(b.Add(NodeCatalogue.Direction, 400, y, null, null));
                b.Wire(away[^1], "Length", direction[^1], "Distance");
                from = b.Add("shape.transform", 600, y, null, null, ("Scale across", new NumberSetting(size)), ("Scale down", new NumberSetting(size)));
                b.Wire(disc, "Shape", from, "Shape");
                b.Wire(direction[^1], "X", from, "X");
                b.Wire(direction[^1], "Y", from, "Y");
            }

            var copies = b.Add("shape.copies", 800, y, null, null);
            b.Wire(from, "Shape", copies, "Shape");
            b.Wire(edge, "Points", copies, "Points");
            var fill = b.Add("shape.fill", 1000, y, null, null, [.. colour is null ? [] : new[] { ("Colour", colour) }, ("Opacity", new NumberSetting(opacity))]);
            b.Wire(copies, "Shape", fill, "Shape");
            return fill;
        }

        var shadow = Discs(0, 112, 15, Rgb(0x000000), 38);
        var rims = Discs(1, 100, 0, null, 100);
        var tops = Discs(2, 84, -7, null, 100);
        var shine = Discs(3, 26, -21, Rgb(0xFFFFFF), 92);
        b.Wire(rim, "Colour", rims, "Colour");
        var last = b.Blend(b.Picture, shadow, 1200, "normal");
        last = b.Blend(last, rims, 1400, "normal");
        last = b.Blend(last, tops, 1600, "normal");
        last = b.Blend(last, shine, 1800, "normal");
        b.ShapeInput();
        b.Expose("Size", PortType.Length, new LengthSetting(Length.Millimetre(2)), [(disc, "Size"), .. away.Select(a => (a, "Length"))]);
        b.Expose("Spacing", PortType.Length, new LengthSetting(Length.Millimetre(4)), (edge, "Spacing"));
        b.Expose("Inset", PortType.Length, new LengthSetting(Length.Millimetre(1.8m)), (edge, "Inset"));
        b.Expose("On corners", PortType.YesNo, new YesNoSetting(true), (edge, "On corners"));
        b.Expose("Colour", PortType.Colour, new ColourSetting(new RgbColour(0xF3, 0xD4, 0x7C)), (tops, "Colour"), (rim, "A"));
        b.Expose("Angle", PortType.Number, new NumberSetting(120), [.. direction.Select(d => (d, "Angle"))]);
        b.Expose("Project light", PortType.YesNo, new YesNoSetting(true), [.. direction.Select(d => (d, "Project light"))]);
        return b.Done(Studs, last);
    }

    /// <summary>Rays from the layer's middle to its edge: one ray, copied round a point, and what of them lies in the layer's shape.</summary>
    private static LookRecipe MakeSunburst()
    {
        var b = new Builder(roomy: true);
        var ray = b.Add("shape.make", 0, 160, null, null, ("Kind", new ChoiceSetting("ray")), ("Size", new LengthSetting(Length.Millimetre(500)))); // past any card's edge
        var round = b.Add("points.circle", 0, 420, null, null, ("Radius", new LengthSetting(Length.Zero)));
        var rays = b.Add("shape.copies", 200, 160, null, null);
        b.Wire(ray, "Shape", rays, "Shape");
        b.Wire(round, "Points", rays, "Points");
        var turned = b.Add("shape.transform", 400, 160, null, null);
        b.Wire(rays, "Shape", turned, "Shape");
        var inside = b.Add("shape.combine", 600, 160, null, null, ("Mode", new ChoiceSetting("intersect")));
        b.Wire(turned, "Shape", inside, "First");
        b.Wire(b.Picture, "Shape", inside, "Second");
        var fill = b.Add("shape.fill", 800, 160, null, null);
        b.Wire(inside, "Shape", fill, "Shape");
        var blend = b.Blend(b.Picture, fill, 1000, "normal");
        b.ShapeInput();
        b.Expose("Rays", PortType.Number, new NumberSetting(24), (ray, "Sides"), (round, "Count"));
        b.Expose("Colour", PortType.Colour, new ColourSetting(RgbColour.White), (fill, "Colour"));
        b.Expose("Opacity", PortType.Number, new NumberSetting(30), (fill, "Opacity"));
        b.Expose("Spread", PortType.Number, new NumberSetting(50), (ray, "Inner"));
        b.Expose("Turn", PortType.Number, new NumberSetting(0), (turned, "Turn"));
        return b.Done(Sunburst, blend);
    }

    /// <summary>
    /// Leaves, dots, stars or confetti strewn over the layer, each in a colour from a row and turned any way. With Show layer off they stand in for the
    /// layer: a tree's crown that is nothing but its leaves.
    /// </summary>
    private static LookRecipe MakeScatter()
    {
        var b = new Builder(roomy: true);
        var places = b.Add("points.scatter", 0, 160, null, null);
        b.Wire(b.Picture, "Shape", places, "Shape");
        var varied = b.Add("points.vary", 200, 160, null, null, ("Turn to", new NumberSetting(360)));
        b.Wire(places, "Points", varied, "Points");
        var marks = b.Marks(200, 480, ("leaf", "leaf", 5, 48), ("dot", "circle", 5, 50), ("star", "star", 5, 45), ("confetti", "rectangle", 5, 55));
        var copies = b.Add("shape.fill-copies", 400, 160, null, null, ("Colour by", new ChoiceSetting("by-chance")));
        b.Wire(marks.Shape, "Result", copies, "Shape");
        b.Wire(varied, "Points", copies, "Points");
        var layer = b.Add("logic.switch-picture", 400, 0, b.Picture, "Then");
        var blend = b.Add("picture.blend", 600, 0, copies, "Above");
        b.Wire(layer, "Result", blend, "Below");
        b.ShapeInput();
        b.Expose("Mark", PortType.Text, new TextSetting("leaf"), (marks.Shape, "Key"));
        b.Expose("Count", PortType.Number, new NumberSetting(60), (places, "Count"));
        b.Expose("Size", PortType.Length, new LengthSetting(Length.Millimetre(3)), [.. marks.Made.Select(m => (m, "Size"))]);
        b.Expose("Smallest", PortType.Number, new NumberSetting(60), (varied, "Size from"));
        b.Expose("Colours", PortType.Colours, new ColoursSetting(
            [new(0, Rgb(0xD9402B).Colour), new(0.25, Rgb(0xF07F2A).Colour), new(0.5, Rgb(0xF5B83D).Colour), new(0.75, Rgb(0xA8B23C).Colour), new(1, Rgb(0xA3243B).Colour)]), (copies, "Colours"));
        b.Expose("Seed", PortType.Number, new NumberSetting(0), (places, "Seed"), (varied, "Seed"), (copies, "Seed"));
        b.Expose("Per card", PortType.YesNo, new YesNoSetting(true), (places, "Per card"), (varied, "Per card"), (copies, "Per card"));
        b.Expose("Show layer", PortType.YesNo, new YesNoSetting(true), (layer, "If"));
        return b.Done(Scatter, blend);
    }

    /// <summary>
    /// As many marks as a number says, a card's cost in stars: in a ring about the layer's middle, or in a row. A single one is in the middle itself.
    /// </summary>
    private static LookRecipe MakeCount()
    {
        var b = new Builder(roomy: true);
        var one = b.Add("logic.compare", 0, 160, null, null, ("B", new NumberSetting(1.5m)), ("Test", new ChoiceSetting("less")));
        var radius = b.Add("logic.switch-length", 200, 160, null, null);
        b.Wire(one, "Yes/No", radius, "If");
        var ring = b.Add("points.circle", 400, 160, null, null);
        b.Wire(radius, "Result", ring, "Radius");
        var apart = b.Add("value.scale-length", 200, 460, null, null, ("Percent", new NumberSetting(125)));
        var row = b.Add("points.grid", 400, 460, null, null, ("Down", new NumberSetting(1)), ("Spread", new ChoiceSetting("apart")));
        b.Wire(apart, "Length", row, "Apart");
        var layout = b.Add("logic.choose-points", 600, 160, null, null, ("When 1", new TextSetting("ring")), ("When 2", new TextSetting("row")));
        b.Wire(ring, "Points", layout, "Value 1");
        b.Wire(row, "Points", layout, "Value 2");
        b.Wire(ring, "Points", layout, "Otherwise");
        var marks = b.Marks(400, 760, ("star", "star", 5, 45), ("dot", "circle", 5, 50), ("diamond", "polygon", 4, 50), ("drop", "drop", 5, 62));
        var copies = b.Add("shape.copies", 800, 160, null, null);
        b.Wire(marks.Shape, "Result", copies, "Shape");
        b.Wire(layout, "Result", copies, "Points");
        var fill = b.Add("shape.fill", 1000, 160, null, null);
        b.Wire(copies, "Shape", fill, "Shape");
        var blend = b.Blend(b.Picture, fill, 1200, "normal");
        b.Expose("Number", PortType.Number, new NumberSetting(5), (one, "A"), (ring, "Count"), (row, "Across"));
        b.Expose("Mark", PortType.Text, new TextSetting("star"), (marks.Shape, "Key"));
        b.Expose("Layout", PortType.Text, new TextSetting("ring"), (layout, "Key"));
        b.Expose("Size", PortType.Length, new LengthSetting(Length.Millimetre(4)), [.. marks.Made.Select(m => (m, "Size")), (apart, "Length")]);
        b.Expose("Radius", PortType.Length, new LengthSetting(Length.Millimetre(6)), (radius, "Else"));
        b.Expose("Colour", PortType.Colour, new ColourSetting(new RgbColour(0xFF, 0xCB, 0x3D)), (fill, "Colour"));
        return b.Done(Count, blend);
    }

    /// <summary>
    /// The layer torn along its edge: cut to its own outline, drawn in and made ragged. Under it a little more of a paler sheet shows, uneven in width, as the
    /// fibres of torn paper do. The layer stays in vectors, and the torn outline goes on to the next effect.
    /// </summary>
    private static LookRecipe MakeRoughEdge()
    {
        var b = new Builder(roomy: true);
        var room = b.Add("value.scale-length", 0, 420, null, null, ("Percent", new NumberSetting(-100)));
        var smaller = b.Add("shape.offset", 200, 160, null, null);
        b.Wire(b.Picture, "Shape", smaller, "Shape");
        b.Wire(room, "Length", smaller, "Amount");
        var torn = b.Add("shape.roughen", 400, 160, null, null);
        b.Wire(smaller, "Shape", torn, "Shape");
        var paper = b.Add("shape.fill", 1000, 160, null, null);
        b.Wire(torn, "Shape", paper, "Shape");

        var within = b.Add("value.scale-length", 200, 680, null, null, ("Percent", new NumberSetting(-100)));
        var top = b.Add("shape.offset", 400, 460, null, null);
        b.Wire(smaller, "Shape", top, "Shape");
        b.Wire(within, "Length", top, "Amount");
        var tornToo = b.Add("shape.roughen", 600, 460, null, null);
        b.Wire(top, "Shape", tornToo, "Shape");
        var uneven = b.Add("shape.roughen", 800, 460, null, null, ("Size", new LengthSetting(Length.Millimetre(1.3m))));
        b.Wire(tornToo, "Shape", uneven, "Shape");
        var cover = b.Add("shape.fill", 1000, 460, null, null);
        b.Wire(uneven, "Shape", cover, "Shape");
        var cut = b.Add("picture.mask", 1200, 160, b.Picture, "Picture");
        b.Wire(cover, cut, "Mask");
        var blend = b.Blend(paper, cut, 1400, "normal");
        b.ShapeInput();
        b.Expose("Amount", PortType.Length, new LengthSetting(Length.Millimetre(0.6m)), (room, "Length"), (torn, "Amount"), (tornToo, "Amount"));
        b.Expose("Size", PortType.Length, new LengthSetting(Length.Millimetre(4)), (torn, "Size"), (tornToo, "Size"));
        b.Expose("Rim", PortType.Length, new LengthSetting(Length.Millimetre(0.35m)), (within, "Length"), (uneven, "Amount"));
        b.Expose("Rim colour", PortType.Colour, new ColourSetting(new RgbColour(0xFF, 0xFA, 0xEE)), (paper, "Colour"));
        b.Expose("Seed", PortType.Number, new NumberSetting(0), (torn, "Seed"), (tornToo, "Seed"), (uneven, "Seed"));
        b.Expose("Per card", PortType.YesNo, new YesNoSetting(true), (torn, "Per card"), (tornToo, "Per card"), (uneven, "Per card"));
        return b.Done(RoughEdge, blend, torn);
    }

    /// <summary>The layer's outline as dashes with round ends: stitches inside a frame, or a path in place of a plain line.</summary>
    private static LookRecipe MakeDashes()
    {
        var b = new Builder(roomy: true);
        var inwards = b.Add("value.scale-length", 0, 420, null, null, ("Percent", new NumberSetting(-100)));
        var moved = b.Add("shape.offset", 200, 160, null, null);
        b.Wire(b.Picture, "Shape", moved, "Shape");
        b.Wire(inwards, "Length", moved, "Amount");
        var dashes = b.Add("shape.dashes", 400, 160, null, null, ("Ends", new ChoiceSetting("round")));
        b.Wire(moved, "Shape", dashes, "Shape");
        var fill = b.Add("shape.fill", 600, 160, null, null);
        b.Wire(dashes, "Shape", fill, "Shape");
        var layer = b.Add("logic.switch-picture", 600, 0, b.Picture, "Then");
        var blend = b.Add("picture.blend", 800, 0, fill, "Above");
        b.Wire(layer, "Result", blend, "Below");
        b.ShapeInput();
        b.Expose("Dash", PortType.Length, new LengthSetting(Length.Millimetre(2)), (dashes, "Dash"));
        b.Expose("Gap", PortType.Length, new LengthSetting(Length.Millimetre(1.2m)), (dashes, "Gap"));
        b.Expose("Width", PortType.Length, new LengthSetting(Length.Millimetre(0.6m)), (dashes, "Width"));
        b.Expose("Inset", PortType.Length, new LengthSetting(Length.Millimetre(1.5m)), (inwards, "Length"));
        b.Expose("Colour", PortType.Colour, new ColourSetting(RgbColour.White), (fill, "Colour"));
        b.Expose("Show layer", PortType.YesNo, new YesNoSetting(true), (layer, "If"));
        return b.Done(Dashes, blend);
    }

    /// <summary>
    /// A rim of real foil just inside the layer's edge (ADR 0062). Its ink is white, which leaves the metal bare, or a colour that tints it.
    /// </summary>
    private static LookRecipe MakeFoilEdge()
    {
        var b = new Builder(roomy: true);
        var shrunk = b.Add("picture.shrink", 0, 160, b.Picture, "Picture");
        var white = b.Add("picture.solid", 0, 420, null, null, ("Colour", new ColourSetting(RgbColour.White)));
        var beyond = b.Add("picture.mask", 200, 160, white, "Picture", ("Invert", new YesNoSetting(true)));
        b.Wire(shrunk, beyond, "Mask");
        var ink = b.Add("picture.fill", 400, 160, beyond, "Picture");
        var onto = b.Onto(b.Picture, ink, 600);
        var rim = b.Add("picture.composite", 400, 420, beyond, "Picture", ("Mode", new ChoiceSetting("inside")));
        b.Wire(b.Picture, rim, "Other");
        b.Expose("Width", PortType.Length, new LengthSetting(Length.Millimetre(1)), (shrunk, "Amount"));
        b.Expose("Colour", PortType.Colour, new ColourSetting(RgbColour.White), (ink, "Colour"));
        b.Finish("Foil", rim, 600, 420, "normal");
        return b.Done(FoilEdge, onto);
    }

    /// <summary>
    /// Four-pointed stars and fine dust of real foil strewn over the layer (ADR 0062), cut off at its edge. Their ink is white, which leaves the metal bare,
    /// or a colour that tints it.
    /// </summary>
    private static LookRecipe MakeFoilSparkle()
    {
        var b = new Builder(roomy: true);
        var white = ("Colours", (LookValue)new ColoursSetting([new PlacedColour(0, RgbColour.White)]));
        var random = new List<LookNode>();
        (LookNode Places, LookNode Varied, LookNode Copies) Strewn(LookNode mark, decimal y)
        {
            var places = b.Add("points.scatter", 200, y, null, null);
            b.Wire(b.Picture, "Shape", places, "Shape");

            // Varied twice, so that most are small and only a few large, as glitter is.
            var varied = b.Add("points.vary", 400, y, null, null, ("Size from", new NumberSetting(20)));
            b.Wire(places, "Points", varied, "Points");
            var again = b.Add("points.vary", 600, y, null, null, ("Size from", new NumberSetting(50)));
            b.Wire(varied, "Points", again, "Points");
            var copies = b.Add("shape.fill-copies", 800, y, null, null, white);
            b.Wire(mark, "Shape", copies, "Shape");
            b.Wire(again, "Points", copies, "Points");
            random.AddRange([places, varied, again]);
            return (places, varied, copies);
        }

        var star = b.Add("shape.make", 400, 420, null, null, ("Kind", new ChoiceSetting("star")), ("Sides", new NumberSetting(4)), ("Inner", new NumberSetting(14)));
        var stars = Strewn(star, 160);

        // The dust: eight specks for every star, less than a tenth of its size.
        var speck = b.Add("value.scale-length", 200, 940, null, null, ("Percent", new NumberSetting(9)));
        var dot = b.Add("shape.make", 400, 940, null, null, ("Kind", new ChoiceSetting("circle")));
        b.Wire(speck, "Length", dot, "Size");
        var many = b.Add("value.math", 0, 680, null, null, ("Operation", new ChoiceSetting("multiply")), ("B", new NumberSetting(8)));
        var apart = b.Add("value.math", 0, 940, null, null, ("B", new NumberSetting(1)));
        var dust = Strewn(dot, 680);
        b.Wire(many, "Result", dust.Places, "Count");
        b.Wire(apart, "Result", dust.Places, "Seed");

        var all = b.Add("picture.blend", 1000, 160, dust.Copies, "Below");
        b.Wire(stars.Copies, all, "Above");
        var ink = b.Add("picture.fill", 1200, 160, all, "Picture");
        var onto = b.Onto(b.Picture, ink, 1400);
        var inside = b.Add("picture.composite", 1200, 420, all, "Picture", ("Mode", new ChoiceSetting("inside")));
        b.Wire(b.Picture, inside, "Other");
        b.ShapeInput();
        b.Expose("Count", PortType.Number, new NumberSetting(24), (stars.Places, "Count"), (many, "A"));
        b.Expose("Size", PortType.Length, new LengthSetting(Length.Millimetre(4)), (star, "Size"), (speck, "Length"));
        b.Expose("Smallest", PortType.Number, new NumberSetting(20), (stars.Varied, "Size from"));
        b.Expose("Colour", PortType.Colour, new ColourSetting(RgbColour.White), (ink, "Colour"));
        b.Expose("Seed", PortType.Number, new NumberSetting(0), [.. random.Where(n => n != dust.Places).Select(n => (n, "Seed")), (apart, "A")]);
        b.Expose("Per card", PortType.YesNo, new YesNoSetting(true), [.. random.Select(n => (n, "Per card"))]);
        b.Finish("Foil", inside, 1400, 420, "normal");
        return b.Done(FoilSparkle, onto);
    }

    /// <summary>
    /// The layer standing up from the card (ADR 0062), coming up from its edge over a width of one's choosing. Its colours stay as they are, so it prints as
    /// before. On something raised already it stands higher still.
    /// </summary>
    private static LookRecipe MakeRaised()
    {
        var b = new Builder(roomy: true);
        var slope = b.Add("picture.distance", 0, 160, b.Picture, "Picture");
        var soft = b.Add("picture.blur", 200, 160, slope, "Picture");
        var height = b.Add("picture.opacity", 400, 160, soft, "Picture");
        b.Expose("Width", PortType.Length, new LengthSetting(Length.Millimetre(0.8m)), (slope, "Range"));
        b.Expose("Amount", PortType.Number, new NumberSetting(50), (height, "Opacity"));
        b.Expose("Soften", PortType.Length, new LengthSetting(Length.Millimetre(0.25m)), (soft, "Radius"));
        b.Finish("Height", height, 600, 160, "screen");
        return b.Done(Raised, b.Picture);
    }

    private static ColourSetting Rgb(int hex) => new(new RgbColour((byte)(hex >> 16), (byte)(hex >> 8), (byte)hex));

    // Builds a recipe's inside: nodes left to right, a group input whose first port is the picture, and the group's
    // own settings for the ports it shows.
    private sealed class Builder
    {
        private readonly List<LookNode> _nodes = [];
        private readonly List<LookLink> _links = [];
        private readonly List<GroupPort> _ports = [new("Picture", PortType.Picture, PortDirection.Input)];
        private readonly List<NodeSetting> _settings = [];
        private readonly List<(string Name, LookNode Picture)> _finishes = [];
        private (LookNode Grown, LookNode Blurred, decimal X, decimal Y)? _spread;

        private readonly decimal _across;

        /// <param name="roomy">Sets the nodes further apart, so that the pictures on the wires between them have room.</param>
        public Builder(bool roomy = false)
        {
            _across = roomy ? 1.4m : 1;
            Picture = new LookNode(NodeId.New(), LookGraph.GroupInputKind, new PanelPoint(roomy ? -300 : -240, 0), []);
            _nodes.Add(Picture);
        }

        /// <summary>The group's input node, whose "Picture" output is the picture coming in.</summary>
        public LookNode Picture { get; }

        public LookNode Add(string kind, decimal x, decimal y, LookNode? from, string? input, params (string Name, LookValue Value)[] settings)
        {
            var node = new LookNode(NodeId.New(), kind, new PanelPoint(x * _across, y), [.. settings.Select(s => new NodeSetting(s.Name, s.Value))]);
            _nodes.Add(node);
            if (from is not null && input is not null)
            {
                Wire(from, node, input);
            }

            return node;
        }

        // A node's picture output (or the group's incoming picture) into another's input.
        public void Wire(LookNode from, LookNode to, string input) => Wire(from, "Picture", to, input);

        public void Wire(LookNode from, string output, LookNode to, string input) => _links.Add(new LookLink(from.Id, output, to.Id, input));

        public LookNode Blend(LookNode below, LookNode above, decimal x, string mode, int opacity = 100)
        {
            var blend = Add("picture.blend", x, 0, below, "Below", [("Mode", new ChoiceSetting(mode)), .. opacity == 100 ? [] : new[] { ("Opacity", (LookValue)new NumberSetting(opacity)) }]);
            Wire(above, blend, "Above");
            return blend;
        }

        /// <summary>Lays <paramref name="above"/> on <paramref name="below"/> and clips it to it.</summary>
        public LookNode Onto(LookNode below, LookNode above, decimal x)
        {
            var onto = Add("picture.composite", x, 0, above, "Picture", ("Mode", new ChoiceSetting("onto")));
            Wire(below, onto, "Other");
            return onto;
        }

        /// <summary>
        /// Shapes to copy, chosen by a word: each a word, what is made for it, its sides and its inner size. Returns what is chosen, and the shapes that are made.
        /// The first is also for any other word.
        /// </summary>
        public (LookNode Shape, LookNode[] Made) Marks(decimal x, decimal y, params (string Word, string Kind, int Sides, int Inner)[] marks)
        {
            var chosen = Add("logic.choose-shape", x + 200, y, null, null, [.. marks.Select((m, i) => ($"When {i + 1}", (LookValue)new TextSetting(m.Word)))]);
            var made = marks.Select((m, i) => Add(
                "shape.make", x - (200 * (i % 2)), y + (i / 2 * 240), null, null, ("Kind", new ChoiceSetting(m.Kind)), ("Sides", new NumberSetting(m.Sides)), ("Inner", new NumberSetting(m.Inner)))).ToArray();
            for (var i = 0; i < made.Length; i++)
            {
                Wire(made[i], "Shape", chosen, $"Value {i + 1}");
            }

            Wire(made[0], "Shape", chosen, "Otherwise");
            return (chosen, made);
        }

        /// <summary>
        /// A port for the layer's shape, which its outline follows. Whoever adds the effect wires it from the same layer; it has no setting of its own.
        /// </summary>
        public void ShapeInput() => _ports.Add(new GroupPort("Shape", PortType.Shape, PortDirection.Input));

        /// <summary>A port on the group, set to <paramref name="value"/>, wired inside to each of <paramref name="to"/>.</summary>
        public void Expose(string name, PortType type, LookValue value, params (LookNode Node, string Input)[] to)
        {
            _ports.Add(new GroupPort(name, type, PortDirection.Input));
            _settings.Add(new NodeSetting(name, value));
            foreach (var (node, input) in to)
            {
                _links.Add(new LookLink(Picture.Id, name, node.Id, input));
            }
        }

        /// <summary>
        /// A grow then a blur after <paramref name="from"/>, the grow at (<paramref name="x"/>, <paramref name="y"/>):
        /// a picture editor's spread (or choke) is the share of the size that grows the edge, while the rest blurs it.
        /// <see cref="ExposeSpreadAndSize"/> wires their amounts. Returns the blur.
        /// </summary>
        public LookNode SpreadAndBlur(LookNode from, decimal x, decimal y)
        {
            var grown = Add("picture.grow", x, y, from, "Picture");
            var blurred = Add("picture.blur", x + 180, y, grown, "Picture");
            _spread = (grown, blurred, x, y);
            return blurred;
        }

        /// <summary>The spread (or choke) and size ports, wired into the <see cref="SpreadAndBlur"/>.</summary>
        public void ExposeSpreadAndSize(string spread, Length size)
        {
            var (grown, blurred, x, y) = _spread ?? throw new InvalidOperationException("No spread and blur to expose.");
            var grow = Add("value.scale-length", x, y + 200, null, null);
            var rest = Add("value.math", x + 90, y + 360, null, null, ("A", new NumberSetting(100)), ("Operation", new ChoiceSetting("subtract")));
            var blur = Add("value.scale-length", x + 180, y + 200, null, null);
            Wire(grow, "Length", grown, "Amount");
            Wire(rest, "Result", blur, "Percent");
            Wire(blur, "Length", blurred, "Radius");
            Expose(spread, PortType.Number, new NumberSetting(0), (grow, "Percent"), (rest, "B"));
            Expose("Size", PortType.Length, new LengthSetting(size), (grow, "Length"), (blur, "Length"));
        }

        /// <summary>The angle, project light and distance ports, moving <paramref name="moved"/> away from the light.</summary>
        public void Direction(LookNode moved, decimal x, decimal y, Length distance)
        {
            var direction = Add(NodeCatalogue.Direction, x, y, null, null);
            Wire(direction, "X", moved, "X");
            Wire(direction, "Y", moved, "Y");
            Expose("Angle", PortType.Number, new NumberSetting(120), (direction, "Angle"));
            Expose("Project light", PortType.YesNo, new YesNoSetting(true), (direction, "Project light"));
            Expose("Distance", PortType.Length, new LengthSetting(distance), (direction, "Distance"));
        }

        /// <summary>The project light, and the angle and altitude used without it, for each of <paramref name="lights"/>.</summary>
        public void Lights(int angle, int altitude, params LookNode[] lights)
        {
            Expose("Angle", PortType.Number, new NumberSetting(angle), [.. lights.Select(l => (l, "Angle"))]);
            Expose("Altitude", PortType.Number, new NumberSetting(altitude), [.. lights.Select(l => (l, "Altitude"))]);
            Expose("Project light", PortType.YesNo, new YesNoSetting(true), [.. lights.Select(l => (l, "Project light"))]);
        }

        /// <summary>
        /// Gives one of the card's finishes beside the picture (ADR 0062): <paramref name="from"/>, laid over what an effect before this one gives of it, which
        /// comes in under the same name. Both are wired for whoever adds the effect.
        /// </summary>
        public void Finish(string name, LookNode from, decimal x, decimal y, string mode)
        {
            _ports.Add(new GroupPort(name, PortType.Picture, PortDirection.Input));
            var both = Add("picture.blend", x, y, from, "Above", ("Mode", new ChoiceSetting(mode)));
            Wire(Picture, name, both, "Below");
            _finishes.Add((name, both));
        }

        /// <summary>The recipe that gives the picture of <paramref name="last"/>, and the outline of <paramref name="shape"/> if there is one.</summary>
        public LookRecipe Done(string key, LookNode last, LookNode? shape = null)
        {
            var output = Add(LookGraph.GroupOutputKind, (_nodes.Max(n => n.Position.X) / _across) + 180, 0, last, "Picture");
            _ports.Add(new GroupPort("Picture", PortType.Picture, PortDirection.Output));
            if (shape is not null)
            {
                _ports.Add(new GroupPort("Shape", PortType.Shape, PortDirection.Output));
                Wire(shape, "Shape", output, "Shape");
            }

            foreach (var (name, picture) in _finishes)
            {
                _ports.Add(new GroupPort(name, PortType.Picture, PortDirection.Output));
                Wire(picture, "Picture", output, name);
            }

            return new LookRecipe(key, new LookGraph([.. _nodes], [.. _links]) { Ports = [.. _ports] }) { Settings = [.. _settings] };
        }
    }
}
