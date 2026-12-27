using System.Collections.Frozen;
using System.Globalization;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Looks;

/// <summary>A value on a wire while a graph is worked out for a card.</summary>
public abstract record Flow
{
    public abstract PortType Type { get; }
}

public sealed record PictureFlow(Effect Picture) : Flow
{
    public override PortType Type => PortType.Picture;
}

public sealed record ShapeFlow(LookShape Shape) : Flow
{
    public override PortType Type => PortType.Shape;
}

public sealed record NumberFlow(double Number) : Flow
{
    public override PortType Type => PortType.Number;
}

public sealed record LengthFlow(Length Length) : Flow
{
    public override PortType Type => PortType.Length;
}

public sealed record ColourFlow(Colour Colour) : Flow
{
    public override PortType Type => PortType.Colour;
}

public sealed record YesNoFlow(bool Value) : Flow
{
    public override PortType Type => PortType.YesNo;
}

public sealed record TextFlow(string Text) : Flow
{
    public override PortType Type => PortType.Text;
}

public sealed record PointsFlow(LookPoints Points) : Flow
{
    public override PortType Type => PortType.Points;
}

public sealed record ColoursFlow(ValueList<PlacedColour> Row) : Flow
{
    public override PortType Type => PortType.Colours;
}

/// <summary>An input or output of a kind of node. An input's <see cref="Default"/> is used while nothing is wired to it and the node has no setting for it.</summary>
public sealed record PortInfo(string Name, PortType Type, LookValue? Default = null);

/// <summary>What an option holds.</summary>
public enum OptionType
{
    /// <summary>One of a list of names.</summary>
    Choice,

    /// <summary>A card field.</summary>
    Field,

    /// <summary>A row of colours, each at its place (<see cref="ColoursSetting"/>).</summary>
    Colours,

    /// <summary>One of the project's pictures (<see cref="AssetSetting"/>).</summary>
    Asset,
}

/// <summary>A setting of a node that isn't a wire: a blend mode, a unit, the card field to read, a row of colours.</summary>
public sealed record OptionInfo(string Name, OptionType Type, ValueList<string> Choices = default)
{
    public string? Default => Choices.IsEmpty ? null : Choices[0];
}

/// <summary>Why a node couldn't do its work for a card, so it passed its input through (ADR 0044).</summary>
public enum LookProblemKind
{
    /// <summary>A kind of node this Hammock doesn't know, perhaps from a newer one.</summary>
    UnknownKind,

    /// <summary>No card field is chosen, or the field is gone.</summary>
    NoField,

    /// <summary>An output has no value for this card, such as a number from a field that holds words.</summary>
    NoValue,

    /// <summary>A sum with no answer, such as dividing by zero.</summary>
    NoAnswer,

    /// <summary>An option names a choice the kind doesn't have.</summary>
    UnknownChoice,

    /// <summary>A wire brings the wrong type of value, so the input uses its own value.</summary>
    WrongType,

    /// <summary>A group's inner graph doesn't give a value for one of its outputs.</summary>
    GroupOutputMissing,

    /// <summary>Two colours of different kinds (RGB and CMYK) can't be mixed without a print profile.</summary>
    MixedColourKinds,

    /// <summary>No picture is chosen.</summary>
    NoPicture,

    /// <summary>The project doesn't have the picture that is chosen, perhaps as the look came from another project.</summary>
    PictureMissing,

    /// <summary>More points were asked for than there can be (<see cref="LookPoints.Most"/>), so there are the first ones.</summary>
    TooManyPoints,
}

/// <summary>A node that passed its input through for a card, and why. <see cref="Path"/> leads through groups to its graph.</summary>
public sealed record LookProblem(ValueList<NodeId> Path, NodeId Node, LookProblemKind Kind);

/// <summary>Thrown by a node's work when it can't be done; the engine passes the node's input through.</summary>
public sealed class NodeFailedException(LookProblemKind kind) : Exception(kind.ToString())
{
    public LookProblemKind Kind { get; } = kind;
}

/// <summary>What a node's work can ask for: its inputs' values (wired, set or default), its options, and the card.</summary>
public interface INodeInputs
{
    Card Card { get; }

    Schema Schema { get; }

    string Format(FieldValue value);

    /// <summary>The project's light.</summary>
    GlobalLight Light => GlobalLight.Default;

    /// <summary>The layer whose look this is, as it is on the card; null when it isn't known.</summary>
    Layer? Layer => null;

    /// <summary>Whether the project has the picture of this name.</summary>
    bool HasPicture(string asset) => true;

    Flow Input(string name);

    LookValue? Setting(string name);

    Effect Picture(string name) => ((PictureFlow)Input(name)).Picture;

    LookShape Shape(string name) => ((ShapeFlow)Input(name)).Shape;

    double Number(string name) => ((NumberFlow)Input(name)).Number;

    Length Length(string name) => ((LengthFlow)Input(name)).Length;

    Colour Colour(string name) => ((ColourFlow)Input(name)).Colour;

    bool YesNo(string name) => ((YesNoFlow)Input(name)).Value;

    string Text(string name) => ((TextFlow)Input(name)).Text;

    LookPoints Points(string name) => ((PointsFlow)Input(name)).Points;

    ValueList<PlacedColour> Colours(string name) => ((ColoursFlow)Input(name)).Row;

    /// <summary>Tells of a problem without giving up: the node did what it could.</summary>
    void Note(LookProblemKind kind)
    {
    }

    /// <summary>The colours of an option's row, in order; none when it isn't set.</summary>
    ValueList<PlacedColour> Row(string name) => Setting(name) is ColoursSetting row ? row.Row : [];

    /// <summary>The option's choice, or its first when unset; a choice the kind doesn't have fails the node.</summary>
    string Choice(string name);
}

/// <summary>
/// A kind of node: its inputs, outputs and options, and the work that turns inputs into outputs. The work is pure: the
/// same inputs and card give the same outputs. An output it leaves out has no value for the card.
/// </summary>
public sealed record NodeKind(
    string Kind,
    ValueList<PortInfo> Inputs,
    ValueList<PortInfo> Outputs,
    ValueList<OptionInfo> Options,
    Func<INodeInputs, IReadOnlyDictionary<string, Flow>> Work)
{
    public PortInfo? Input(string name) => Inputs.FirstOrDefault(p => p.Name == name);

    public PortInfo? Output(string name) => Outputs.FirstOrDefault(p => p.Name == name);
}

/// <summary>
/// Every kind of node Hammock knows, registered in code (ADR 0044). Kinds are named "family.name"; a graph refers to
/// them by that name, and port and option names are the kinds' own, never shown text.
/// </summary>
public static class NodeCatalogue
{
    public const string LayerIn = "layer.in";

    /// <summary>The light node, which can use the project's light.</summary>
    public const string Light = "picture.light";
    public const string LookOut = "look.out";

    /// <summary>The direction node: an angle and a distance as a move across and down, following the project light.</summary>
    public const string Direction = "value.direction";

    /// <summary>The option holding the colours between a gradient's ends.</summary>
    public const string MoreColours = "More colours";

    /// <summary>The colour inputs <see cref="MoreColours"/> go between, and the one between them it replaces, if any.</summary>
    public static (string Start, string? Middle, string End) EndsOf(string kind) =>
        kind == "colour.gradient-map" ? ("Shadows", "Midtones", "Highlights") : ("Start", null, "End");

    /// <summary>
    /// Whether a node uses the colours of a row each by itself rather than running from one into the next: unless it blends them, so also where only
    /// what they are wired to could tell.
    /// </summary>
    public static bool UsesColoursOneByOne(LookNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        return node.SettingOf("Colour by") is not ChoiceSetting { Choice: "blended" };
    }

    private static readonly NumberSetting Hundred = new(100);

    private static readonly FrozenDictionary<string, LookBlend> Blends = new Dictionary<string, LookBlend>
    {
        ["normal"] = LookBlend.Normal,
        ["multiply"] = LookBlend.Multiply,
        ["screen"] = LookBlend.Screen,
        ["overlay"] = LookBlend.Overlay,
        ["darken"] = LookBlend.Darken,
        ["lighten"] = LookBlend.Lighten,
        ["soft-light"] = LookBlend.SoftLight,
        ["colour-dodge"] = LookBlend.ColourDodge,
        ["colour-burn"] = LookBlend.ColourBurn,
        ["hard-light"] = LookBlend.HardLight,
        ["difference"] = LookBlend.Difference,
        ["exclusion"] = LookBlend.Exclusion,
        ["hue"] = LookBlend.Hue,
        ["saturation"] = LookBlend.Saturation,
        ["colour"] = LookBlend.Colour,
        ["luminosity"] = LookBlend.Luminosity,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookComposite> Composites = new Dictionary<string, LookComposite>
    {
        ["in-front"] = LookComposite.InFront,
        ["behind"] = LookComposite.Behind,
        ["inside"] = LookComposite.Inside,
        ["outside"] = LookComposite.Outside,
        ["onto"] = LookComposite.Onto,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookSide> Sides = new Dictionary<string, LookSide>
    {
        ["inside"] = LookSide.Inside,
        ["outside"] = LookSide.Outside,
        ["across"] = LookSide.Across,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LightPart> LightParts = new Dictionary<string, LightPart>
    {
        ["all"] = LightPart.All,
        ["highlights"] = LightPart.Highlights,
        ["shadows"] = LightPart.Shadows,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookNoise> Noises = new Dictionary<string, LookNoise>
    {
        ["value"] = LookNoise.Value,
        ["cellular"] = LookNoise.Cellular,
        ["fibres"] = LookNoise.Fibres,
        ["scratches"] = LookNoise.Scratches,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookGradient> Gradients = new Dictionary<string, LookGradient>
    {
        ["linear"] = LookGradient.Linear,
        ["radial"] = LookGradient.Radial,
        ["around"] = LookGradient.Around,
        ["diamond"] = LookGradient.Diamond,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookFit> Fits = new Dictionary<string, LookFit>
    {
        ["cover"] = LookFit.Cover,
        ["stretch"] = LookFit.Stretch,
        ["tile"] = LookFit.Tile,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookWarp> Warps = new Dictionary<string, LookWarp>
    {
        ["both-ways"] = LookWarp.BothWays,
        ["along-angle"] = LookWarp.AlongAngle,
        ["by-slope"] = LookWarp.BySlope,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookPivot> Pivots = new Dictionary<string, LookPivot>
    {
        ["middle"] = LookPivot.Middle,
        ["top-left"] = LookPivot.TopLeft,
        ["top-right"] = LookPivot.TopRight,
        ["bottom-left"] = LookPivot.BottomLeft,
        ["bottom-right"] = LookPivot.BottomRight,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookPattern> Patterns = new Dictionary<string, LookPattern>
    {
        ["lines"] = LookPattern.Lines,
        ["dots"] = LookPattern.Dots,
        ["checks"] = LookPattern.Checks,
        ["hexagons"] = LookPattern.Hexagons,
        ["rays"] = LookPattern.Rays,
        ["weave"] = LookPattern.Weave,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookStreak> Streaks = new Dictionary<string, LookStreak>
    {
        ["along-angle"] = LookStreak.AlongAngle,
        ["around-middle"] = LookStreak.AroundMiddle,
        ["out-from-middle"] = LookStreak.OutFromMiddle,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookMade> Mades = new Dictionary<string, LookMade>
    {
        ["circle"] = LookMade.Circle,
        ["rectangle"] = LookMade.Rectangle,
        ["polygon"] = LookMade.Polygon,
        ["star"] = LookMade.Star,
        ["drop"] = LookMade.Drop,
        ["leaf"] = LookMade.Leaf,
        ["ray"] = LookMade.Ray,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookVary> Varies = new Dictionary<string, LookVary>
    {
        ["by-chance"] = LookVary.ByChance,
        ["in-order"] = LookVary.InOrder,
        ["by-brightness"] = LookVary.ByBrightness,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LookColouring> Colourings = new Dictionary<string, LookColouring>
    {
        ["in-turn"] = LookColouring.InTurn,
        ["by-chance"] = LookColouring.ByChance,
        ["blended"] = LookColouring.Blended,
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, LengthUnit> Units = new Dictionary<string, LengthUnit>
    {
        ["mm"] = LengthUnit.Millimetre,
        ["pt"] = LengthUnit.Point,
        ["in"] = LengthUnit.Inch,
    }.ToFrozenDictionary();

    public static IReadOnlyList<NodeKind> All { get; } =
    [
        // Ends: where the layer comes in and where its look goes out.
        Kind(
            LayerIn,
            [],
            [Picture("Picture"), new PortInfo("Shape", PortType.Shape), .. LayerValues.All.Select(v => new PortInfo(v.Name, v.Type))],
            [],
            ReadLayer),
        Kind(LookOut, [Picture("Look"), Picture("Foil"), Picture("Gloss"), Picture("Height")], [], [], _ => new Dictionary<string, Flow>()),

        // Pictures.
        Kind("picture.alpha", [Picture("Picture")], [Picture("Picture")], [], i => Pic(new AlphaEffect(i.Picture("Picture")))),
        Kind(
            "picture.blur",
            [Picture("Picture"), new PortInfo("Radius", PortType.Length, new LengthSetting(Length.Millimetre(1)))],
            [Picture("Picture")],
            [],
            i => Pic(new BlurEffect(i.Picture("Picture"), Length.Max(Length.Zero, i.Length("Radius"))))),
        Kind(
            "picture.offset",
            [Picture("Picture"), new PortInfo("X", PortType.Length, new LengthSetting(Length.Millimetre(1))), new PortInfo("Y", PortType.Length, new LengthSetting(Length.Millimetre(1)))],
            [Picture("Picture")],
            [],
            i => Pic(new OffsetEffect(i.Picture("Picture"), i.Length("X"), i.Length("Y")))),
        Kind(
            "picture.fill",
            [Picture("Picture"), new PortInfo("Colour", PortType.Colour, new ColourSetting(RgbColour.Black)), new PortInfo("Opacity", PortType.Number, Hundred)],
            [Picture("Picture")],
            [],
            i => Pic(new FillEffect(i.Picture("Picture"), i.Colour("Colour"), Percent(i.Number("Opacity"))))),
        Kind(
            "picture.opacity",
            [Picture("Picture"), new PortInfo("Opacity", PortType.Number, Hundred)],
            [Picture("Picture")],
            [],
            i => Pic(new OpacityEffect(i.Picture("Picture"), Percent(i.Number("Opacity"))))),
        Kind(
            "picture.blend",
            [Picture("Below"), Picture("Above"), new PortInfo("Opacity", PortType.Number, Hundred)],
            [Picture("Picture")],
            [Choice("Mode", Blends)],
            i => Pic(new BlendEffect(i.Picture("Below"), i.Picture("Above"), Blends[i.Choice("Mode")], Percent(i.Number("Opacity"))))),

        Kind(
            "picture.grow",
            [Picture("Picture"), new PortInfo("Amount", PortType.Length, new LengthSetting(Length.Millimetre(0.5m)))],
            [Picture("Picture")],
            [],
            i => Pic(new GrowEffect(i.Picture("Picture"), Length.Max(Length.Zero, i.Length("Amount"))))),
        Kind(
            "picture.shrink",
            [Picture("Picture"), new PortInfo("Amount", PortType.Length, new LengthSetting(Length.Millimetre(0.5m)))],
            [Picture("Picture")],
            [],
            i => Pic(new GrowEffect(i.Picture("Picture"), -Length.Max(Length.Zero, i.Length("Amount"))))),
        Kind(
            "picture.distance",
            [Picture("Picture"), new PortInfo("Range", PortType.Length, new LengthSetting(Length.Millimetre(1)))],
            [Picture("Picture")],
            [new OptionInfo("Side", OptionType.Choice, ["inside", "outside", "across"])],
            i => Pic(new DistanceEffect(i.Picture("Picture"), Length.Max(Length.Point(0.01m), i.Length("Range")), Sides[i.Choice("Side")]))),
        Kind(
            "picture.mask",
            [Picture("Picture"), Picture("Mask"), new PortInfo("Invert", PortType.YesNo, new YesNoSetting(false))],
            [Picture("Picture")],
            [new OptionInfo("Use", OptionType.Choice, ["coverage", "brightness"])],
            i => Pic(new MaskEffect(i.Picture("Picture"), i.Picture("Mask"), i.Choice("Use") == "brightness", i.YesNo("Invert")))),
        Kind(
            "picture.composite",
            [Picture("Picture"), Picture("Other")],
            [Picture("Picture")],
            [Choice("Mode", Composites)],
            i => Pic(new CompositeEffect(i.Picture("Picture"), i.Picture("Other"), Composites[i.Choice("Mode")]))),

        // Colours.
        Kind("colour.invert", [Picture("Picture")], [Picture("Picture")], [], i => Pic(new InvertEffect(i.Picture("Picture")))),
        Kind(
            "colour.threshold",
            [Picture("Picture"), new PortInfo("Level", PortType.Number, new NumberSetting(50))],
            [Picture("Picture")],
            [],
            i => Pic(new ThresholdEffect(i.Picture("Picture"), Percent(i.Number("Level"))))),
        Kind(
            "colour.levels",
            [Picture("Picture"), new PortInfo("Black", PortType.Number, new NumberSetting(0)), new PortInfo("White", PortType.Number, Hundred), new PortInfo("Gamma", PortType.Number, new NumberSetting(1))],
            [Picture("Picture")],
            [],
            i => Pic(new LevelsEffect(i.Picture("Picture"), Percent(i.Number("Black")), Percent(i.Number("White")), Math.Clamp(Finite(i.Number("Gamma")), 0.1, 10)))),
        Kind(
            "colour.curves",
            [Picture("Picture"), Signed("Shadows"), Signed("Midtones"), Signed("Highlights")],
            [Picture("Picture")],
            [],
            i => Pic(new CurvesEffect(i.Picture("Picture"), Plus(i.Number("Shadows")), Plus(i.Number("Midtones")), Plus(i.Number("Highlights"))))),
        Kind(
            "colour.hue-saturation",
            [Picture("Picture"), new PortInfo("Hue", PortType.Number, new NumberSetting(0)), Signed("Saturation"), Signed("Brightness")],
            [Picture("Picture")],
            [],
            i => Pic(new HueSaturationEffect(i.Picture("Picture"), Finite(i.Number("Hue")) % 360, Plus(i.Number("Saturation")), Plus(i.Number("Brightness"))))),
        Kind(
            "colour.gradient-map",
            [
                Picture("Picture"),
                new PortInfo("Shadows", PortType.Colour, new ColourSetting(RgbColour.Black)),
                new PortInfo("Midtones", PortType.Colour, new ColourSetting(new RgbColour(0x80, 0x80, 0x80))),
                new PortInfo("Highlights", PortType.Colour, new ColourSetting(RgbColour.White)),
                Repeat,
                Shift,
            ],
            [Picture("Picture")],
            [new OptionInfo(MoreColours, OptionType.Colours)],
            i => Pic(new GradientMapEffect(i.Picture("Picture"), i.Colour("Shadows"), i.Colour("Midtones"), i.Colour("Highlights"))
            {
                Between = i.Row(MoreColours),
                Repeat = Runs(i),
                Shift = PartOfRun(i),
            })),

        // Shapes: outlines that stay vectors to the PDF.
        Kind(
            "shape.offset",
            [ShapePort("Shape"), new PortInfo("Amount", PortType.Length, new LengthSetting(Length.Millimetre(1)))],
            [ShapePort("Shape")],
            [],
            i => Shaped(new OffsetShape(i.Shape("Shape"), i.Length("Amount")))),
        Kind(
            "shape.round-corners",
            [ShapePort("Shape"), new PortInfo("Radius", PortType.Length, new LengthSetting(Length.Millimetre(1)))],
            [ShapePort("Shape")],
            [],
            i => Shaped(new RoundShape(i.Shape("Shape"), Length.Max(Length.Zero, i.Length("Radius"))))),
        Kind(
            "shape.combine",
            [ShapePort("First"), ShapePort("Second")],
            [ShapePort("Shape")],
            [new OptionInfo("Mode", OptionType.Choice, ["union", "subtract", "intersect"])],
            i => Shaped(new CombineShape(i.Shape("First"), i.Shape("Second"), i.Choice("Mode") switch
            {
                "subtract" => LookCombine.Subtract,
                "intersect" => LookCombine.Intersect,
                _ => LookCombine.Union,
            }))),
        Kind(
            "shape.outline",
            [ShapePort("Shape"), new PortInfo("Width", PortType.Length, new LengthSetting(Length.Millimetre(0.5m)))],
            [ShapePort("Shape")],
            [],
            i => Shaped(new OutlineShape(i.Shape("Shape"), Length.Max(Length.Point(0.01m), i.Length("Width"))))),
        Kind(
            "shape.fill",
            [
                ShapePort("Shape"),
                new PortInfo("Colour", PortType.Colour, new ColourSetting(RgbColour.Black)),
                new PortInfo("Opacity", PortType.Number, new NumberSetting(100)),
            ],
            [Picture("Picture")],
            [],
            i => Pic(new ShapeFillEffect(i.Shape("Shape"), i.Colour("Colour"), Math.Clamp(i.Number("Opacity") / 100, 0, 1)))),

        Kind(
            "shape.make",
            [
                new PortInfo("Size", PortType.Length, new LengthSetting(Length.Millimetre(3))),
                new PortInfo("Sides", PortType.Number, new NumberSetting(5)),
                new PortInfo("Inner", PortType.Number, new NumberSetting(50)),
            ],
            [ShapePort("Shape")],
            [Choice("Kind", Mades)],
            i => Shaped(new MadeShape(
                Mades[i.Choice("Kind")],
                Length.Max(Length.Point(0.01m), i.Length("Size")),
                (int)Math.Clamp(Math.Round(Finite(i.Number("Sides"))), 1, 360),
                Percent(i.Number("Inner"))))),

        Kind(
            "shape.transform",
            [
                ShapePort("Shape"),
                new PortInfo("Scale across", PortType.Number, Hundred),
                new PortInfo("Scale down", PortType.Number, Hundred),
                new PortInfo("Turn", PortType.Number, new NumberSetting(0)),
                new PortInfo("X", PortType.Length, new LengthSetting(Length.Zero)),
                new PortInfo("Y", PortType.Length, new LengthSetting(Length.Zero)),
            ],
            [ShapePort("Shape")],
            [new OptionInfo("Mirror", OptionType.Choice, ["none", "across", "down", "both"])],
            i => Shaped(new TransformShape(
                i.Shape("Shape"),
                Math.Clamp(Finite(i.Number("Scale across")) / 100, 0.001, 100),
                Math.Clamp(Finite(i.Number("Scale down")) / 100, 0.001, 100),
                Finite(i.Number("Turn")) % 360,
                i.Choice("Mirror") is "across" or "both",
                i.Choice("Mirror") is "down" or "both",
                i.Length("X"),
                i.Length("Y")))),
        Kind(
            "shape.roughen",
            [
                ShapePort("Shape"),
                new PortInfo("Amount", PortType.Length, new LengthSetting(Length.Millimetre(0.5m))),
                new PortInfo("Size", PortType.Length, new LengthSetting(Length.Millimetre(3))),
                Seed,
                PerCard,
            ],
            [ShapePort("Shape")],
            [new OptionInfo("Style", OptionType.Choice, ["torn", "cut"])],
            i => Shaped(new RoughShape(
                i.Shape("Shape"),
                Length.Max(Length.Zero, i.Length("Amount")),
                Length.Max(Length.Point(0.5m), i.Length("Size")),
                i.Choice("Style") == "cut",
                SeedOf(i)))),
        Kind(
            "shape.dashes",
            [
                ShapePort("Shape"),
                new PortInfo("Dash", PortType.Length, new LengthSetting(Length.Millimetre(2.5m))),
                new PortInfo("Gap", PortType.Length, new LengthSetting(Length.Millimetre(1.5m))),
                new PortInfo("Width", PortType.Length, new LengthSetting(Length.Millimetre(0.6m))),
            ],
            [ShapePort("Shape")],
            [new OptionInfo("Ends", OptionType.Choice, ["flat", "round"])],
            i => Shaped(new DashShape(
                i.Shape("Shape"),
                Length.Max(Length.Point(0.05m), i.Length("Dash")),
                Length.Max(Length.Zero, i.Length("Gap")),
                Length.Max(Length.Point(0.01m), i.Length("Width")),
                i.Choice("Ends") == "round"))),

        // Many from one: where, and what goes there (ADR 0061).
        Kind(
            "points.edge",
            [
                ShapePort("Shape"),
                new PortInfo("Count", PortType.Number, new NumberSetting(24)),
                new PortInfo("Spacing", PortType.Length, new LengthSetting(Length.Millimetre(4))),
                new PortInfo("Inset", PortType.Length, new LengthSetting(Length.Zero)),
                Shift,
                new PortInfo("On corners", PortType.YesNo, new YesNoSetting(false)),
            ],
            [PointsPort("Points")],
            [new OptionInfo("Space by", OptionType.Choice, ["count", "spacing"]), new OptionInfo("Facing", OptionType.Choice, ["outwards", "upright"])],
            i => Placed((i.Choice("Space by") == "count"
                ? new EdgePoints(i.Shape("Shape"), CountOf(i, "Count"), Length.Zero)
                : new EdgePoints(i.Shape("Shape"), null, Length.Max(Length.Point(0.1m), i.Length("Spacing")))) with
            {
                Inset = i.Length("Inset"),
                OnCorners = i.YesNo("On corners"),
                Upright = i.Choice("Facing") == "upright",
                Shift = PartOfRun(i),
            })),
        Kind(
            "points.circle",
            [
                new PortInfo("Count", PortType.Number, new NumberSetting(12)),
                new PortInfo("Radius", PortType.Length, new LengthSetting(Length.Millimetre(10))),
                new PortInfo("Start", PortType.Number, new NumberSetting(90)),
                new PortInfo("Sweep", PortType.Number, new NumberSetting(360)),
            ],
            [PointsPort("Points")],
            [new OptionInfo("Facing", OptionType.Choice, ["outwards", "upright"])],
            i => Placed(new CirclePoints(
                CountOf(i, "Count"), i.Length("Radius"), Finite(i.Number("Start")) % 360, Math.Clamp(Finite(i.Number("Sweep")), -360, 360), i.Choice("Facing") == "upright"))),
        Kind(
            "points.grid",
            [
                new PortInfo("Across", PortType.Number, new NumberSetting(5)),
                new PortInfo("Down", PortType.Number, new NumberSetting(5)),
                new PortInfo("Apart", PortType.Length, new LengthSetting(Length.Millimetre(5))),
                new PortInfo("Shift rows", PortType.YesNo, new YesNoSetting(false)),
            ],
            [PointsPort("Points")],
            [new OptionInfo("Spread", OptionType.Choice, ["over-layer", "apart"])],
            i =>
            {
                var (across, down) = (CountOf(i, "Across"), CountOf(i, "Down"));
                if (across <= LookPoints.Most && down <= LookPoints.Most && across * down > LookPoints.Most)
                {
                    i.Note(LookProblemKind.TooManyPoints);
                }

                return Placed(new GridPoints(across, down, i.Choice("Spread") == "apart" ? i.Length("Apart") : null, i.YesNo("Shift rows")));
            }),
        Kind(
            "points.scatter",
            [
                ShapePort("Shape"),
                new PortInfo("Count", PortType.Number, new NumberSetting(40)),
                new PortInfo("Apart", PortType.Length, new LengthSetting(Length.Zero)),
                Seed,
                PerCard,
            ],
            [PointsPort("Points")],
            [],
            i => Placed(new ScatterPoints(i.Shape("Shape"), CountOf(i, "Count"), Length.Max(Length.Zero, i.Length("Apart")), SeedOf(i)))),
        Kind(
            "points.vary",
            [
                PointsPort("Points"),
                new PortInfo("Size from", PortType.Number, new NumberSetting(50)),
                new PortInfo("Size to", PortType.Number, Hundred),
                new PortInfo("Turn from", PortType.Number, new NumberSetting(0)),
                new PortInfo("Turn to", PortType.Number, new NumberSetting(0)),
                new PortInfo("Move from", PortType.Length, new LengthSetting(Length.Zero)),
                new PortInfo("Move to", PortType.Length, new LengthSetting(Length.Zero)),
                Picture("By"),
                Seed,
                PerCard,
            ],
            [PointsPort("Points")],
            [Choice("Vary", Varies)],
            i =>
            {
                static double Size(double percent) => Math.Clamp(Finite(percent), 0, 10000) / 100;
                var how = Varies[i.Choice("Vary")];
                return Placed(new VariedPoints(
                    i.Points("Points"),
                    how,
                    new FromTo(Size(i.Number("Size from")), Size(i.Number("Size to"))),
                    new FromTo(Finite(i.Number("Turn from")), Finite(i.Number("Turn to"))),
                    new FromTo(i.Length("Move from").Points, i.Length("Move to").Points),
                    how == LookVary.ByChance ? SeedOf(i) : 0)
                {
                    By = how == LookVary.ByBrightness && i.Picture("By") is var by and not EmptyPicture ? by : null,
                });
            }),
        Kind(
            "shape.copies",
            [ShapePort("Shape"), PointsPort("Points")],
            [ShapePort("Shape")],
            [],
            i => Shaped(new CopiesShape(i.Shape("Shape"), i.Points("Points")))),
        Kind(
            "shape.fill-copies",
            [
                ShapePort("Shape"),
                PointsPort("Points"),
                new PortInfo("Colours", PortType.Colours, SomeColours),
                new PortInfo("Opacity", PortType.Number, Hundred),
                Seed,
                PerCard,
            ],
            [Picture("Picture")],
            [Choice("Colour by", Colourings)],
            i =>
            {
                var (way, colours) = (Colourings[i.Choice("Colour by")], i.Colours("Colours"));
                if (way == LookColouring.Blended && ColourMix.CannotMix(colours))
                {
                    i.Note(LookProblemKind.MixedColourKinds);
                }

                return Pic(new FillCopiesEffect(i.Shape("Shape"), i.Points("Points"), colours, way, Percent(i.Number("Opacity")), way == LookColouring.ByChance ? SeedOf(i) : 0));
            }),
        Kind(
            "picture.copies",
            [Picture("Picture"), PointsPort("Points")],
            [Picture("Picture")],
            [],
            i => Pic(new PictureCopiesEffect(i.Picture("Picture"), i.Points("Points")))),

        // Light and texture.
        Kind(
            "picture.height-to-normal",
            [Picture("Picture"), new PortInfo("Depth", PortType.Length, new LengthSetting(Length.Millimetre(0.5m)))],
            [Picture("Picture")],
            [],
            i => Pic(new HeightNormalEffect(i.Picture("Picture"), i.Length("Depth")))),
        Kind(
            Light,
            [
                Picture("Normals"),
                new PortInfo("Colour", PortType.Colour, new ColourSetting(RgbColour.White)),
                new PortInfo("Project light", PortType.YesNo, new YesNoSetting(true)),
                new PortInfo("Angle", PortType.Number, new NumberSetting(120)),
                new PortInfo("Altitude", PortType.Number, new NumberSetting(30)),
            ],
            [Picture("Picture")],
            [new OptionInfo("Part", OptionType.Choice, ["all", "highlights", "shadows"])],
            i =>
            {
                var (angle, altitude) = i.YesNo("Project light")
                    ? ((double)i.Light.Angle, (double)i.Light.Altitude)
                    : (i.Number("Angle"), Math.Clamp(i.Number("Altitude"), 0, 90));
                return Pic(new LightEffect(i.Picture("Normals"), i.Colour("Colour"), angle, altitude, LightParts[i.Choice("Part")]));
            }),
        Kind("picture.solid", [new PortInfo("Colour", PortType.Colour, new ColourSetting(RgbColour.Black))], [Picture("Picture")], [], i => Pic(new SolidEffect(i.Colour("Colour")))),
        Kind(
            "picture.gradient",
            [
                new PortInfo("Start", PortType.Colour, new ColourSetting(RgbColour.Black)),
                new PortInfo("End", PortType.Colour, new ColourSetting(RgbColour.White)),
                new PortInfo("Angle", PortType.Number, new NumberSetting(90)),
                Repeat,
                Shift,
            ],
            [Picture("Picture")],
            [Choice("Style", Gradients), new OptionInfo(MoreColours, OptionType.Colours)],
            i => Pic(new GradientEffect(i.Colour("Start"), i.Colour("End"), Finite(i.Number("Angle")) % 360, Gradients[i.Choice("Style")])
            {
                Between = i.Row(MoreColours),
                Repeat = Runs(i),
                Shift = PartOfRun(i),
            })),
        Kind(
            "picture.noise",
            [
                new PortInfo("Size", PortType.Length, new LengthSetting(Length.Millimetre(2))),
                new PortInfo("Detail", PortType.Number, new NumberSetting(1)),
                new PortInfo("Seed", PortType.Number, new NumberSetting(0)),
                new PortInfo("Per card", PortType.YesNo, new YesNoSetting(true)),
                new PortInfo("Stretch", PortType.Number, new NumberSetting(1)),
                new PortInfo("Angle", PortType.Number, new NumberSetting(0)),
            ],
            [Picture("Picture")],
            [Choice("Kind", Noises)],
            i => Pic(new NoiseEffect(
                Noises[i.Choice("Kind")],
                Length.Max(Length.Point(0.1m), i.Length("Size")),
                (int)Math.Clamp(Math.Round(i.Number("Detail")), 1, 8),
                Seeds.Of(i.YesNo("Per card") ? i.Card.Id.ToString() : "", i.Number("Seed")))
            {
                Stretch = Math.Clamp(Finite(i.Number("Stretch")), 1, 1000),
                Angle = Finite(i.Number("Angle")) % 360,
            })),
        Kind(
            "picture.pattern",
            [
                new PortInfo("Size", PortType.Length, new LengthSetting(Length.Millimetre(1.5m))),
                new PortInfo("Angle", PortType.Number, new NumberSetting(45)),
                new PortInfo("Thickness", PortType.Number, new NumberSetting(50)),
                Picture("Tone"),
            ],
            [Picture("Picture")],
            [Choice("Kind", Patterns), new OptionInfo("Edge", OptionType.Choice, ["crisp", "rounded"])],
            i => Pic(new PatternEffect(
                Patterns[i.Choice("Kind")],
                Length.Max(Length.Point(0.1m), i.Length("Size")),
                Finite(i.Number("Angle")) % 360,
                Percent(i.Number("Thickness")),
                i.Choice("Edge") == "rounded")
            {
                Tone = i.Picture("Tone") is var tone and not EmptyPicture ? tone : null,
            })),

        // Pictures from outside the look.
        Kind(
            "picture.file",
            Laid,
            [Picture("Picture")],
            [new OptionInfo("File", OptionType.Asset), Choice("Fit", Fits)],
            i => i.Setting("File") is not AssetSetting { Asset: var asset } ? throw new NodeFailedException(LookProblemKind.NoPicture)
                : !i.HasPicture(asset) ? throw new NodeFailedException(LookProblemKind.PictureMissing)
                : Pic(new AssetEffect(asset, LayOf(i)))),
        Kind("picture.art", Laid, [Picture("Picture")], [Choice("Fit", Fits)], i => Pic(new ArtEffect(i.Card.Id, LayOf(i)))),

        // Moving a picture's points about.
        Kind(
            "picture.warp",
            [Picture("Picture"), Picture("By"), new PortInfo("Amount", PortType.Length, new LengthSetting(Length.Millimetre(1))), new PortInfo("Angle", PortType.Number, new NumberSetting(0))],
            [Picture("Picture")],
            [Choice("Way", Warps)],
            i => Pic(new WarpEffect(i.Picture("Picture"), i.Picture("By"), i.Length("Amount"), Warps[i.Choice("Way")], Finite(i.Number("Angle")) % 360))),
        Kind(
            "picture.transform",
            [
                Picture("Picture"),
                new PortInfo("Scale across", PortType.Number, Hundred),
                new PortInfo("Scale down", PortType.Number, Hundred),
                new PortInfo("Turn", PortType.Number, new NumberSetting(0)),
            ],
            [Picture("Picture")],
            [new OptionInfo("Mirror", OptionType.Choice, ["none", "across", "down", "both"]), Choice("About", Pivots)],
            i => Pic(new TransformEffect(
                i.Picture("Picture"),
                Math.Clamp(Finite(i.Number("Scale across")) / 100, 0.001, 100),
                Math.Clamp(Finite(i.Number("Scale down")) / 100, 0.001, 100),
                Finite(i.Number("Turn")) % 360,
                i.Choice("Mirror") is "across" or "both",
                i.Choice("Mirror") is "down" or "both",
                Pivots[i.Choice("About")]))),
        Kind(
            "picture.streak-blur",
            [Picture("Picture"), new PortInfo("Length", PortType.Length, new LengthSetting(Length.Millimetre(3))), new PortInfo("Angle", PortType.Number, new NumberSetting(0))],
            [Picture("Picture")],
            [Choice("Way", Streaks)],
            i => Pic(new StreakBlurEffect(i.Picture("Picture"), Length.Max(Length.Zero, i.Length("Length")), Streaks[i.Choice("Way")], Finite(i.Number("Angle")) % 360))),

        // Values.
        Kind("value.number", [new PortInfo("Number", PortType.Number, new NumberSetting(0))], [new PortInfo("Number", PortType.Number)], [], i => Out("Number", i.Input("Number"))),
        Kind("value.length", [new PortInfo("Length", PortType.Length, new LengthSetting(Length.Millimetre(1)))], [new PortInfo("Length", PortType.Length)], [], i => Out("Length", i.Input("Length"))),
        Kind("value.colour", [new PortInfo("Colour", PortType.Colour, new ColourSetting(RgbColour.Black))], [new PortInfo("Colour", PortType.Colour)], [], i => Out("Colour", i.Input("Colour"))),
        Kind("value.colours", [new PortInfo("Colours", PortType.Colours, SomeColours)], [new PortInfo("Colours", PortType.Colours)], [], i => Out("Colours", i.Input("Colours"))),
        Kind(
            "value.math",
            [new PortInfo("A", PortType.Number, new NumberSetting(0)), new PortInfo("B", PortType.Number, new NumberSetting(0))],
            [new PortInfo("Result", PortType.Number)],
            [new OptionInfo("Operation", OptionType.Choice, ["add", "subtract", "multiply", "divide", "minimum", "maximum"])],
            i => Out("Result", new NumberFlow(Finite(Maths(i.Choice("Operation"), i.Number("A"), i.Number("B")))))),
        Kind(
            "value.map-range",
            [
                new PortInfo("Number", PortType.Number, new NumberSetting(0)),
                new PortInfo("From low", PortType.Number, new NumberSetting(0)),
                new PortInfo("From high", PortType.Number, new NumberSetting(10)),
                new PortInfo("To low", PortType.Number, new NumberSetting(0)),
                new PortInfo("To high", PortType.Number, Hundred),
                new PortInfo("Stay within", PortType.YesNo, new YesNoSetting(true)),
            ],
            [new PortInfo("Number", PortType.Number)],
            [],
            i =>
            {
                var (low, high) = (i.Number("From low"), i.Number("From high"));
                var part = Finite((i.Number("Number") - low) / (high - low)); // a range of nothing has no answer
                part = i.YesNo("Stay within") ? Math.Clamp(part, 0, 1) : part;
                return Out("Number", new NumberFlow(Finite(i.Number("To low") + (part * (i.Number("To high") - i.Number("To low"))))));
            }),
        Kind(
            "value.number-to-length",
            [new PortInfo("Number", PortType.Number, new NumberSetting(0))],
            [new PortInfo("Length", PortType.Length)],
            [new OptionInfo("Unit", OptionType.Choice, ["mm", "pt", "in"])],
            i => Out("Length", new LengthFlow(ToLength(i.Number("Number"), Units[i.Choice("Unit")])))),
        Kind("value.text", [new PortInfo("Text", PortType.Text, new TextSetting(""))], [new PortInfo("Text", PortType.Text)], [], i => Out("Text", i.Input("Text"))),
        Kind("value.yes-no", [new PortInfo("Yes/No", PortType.YesNo, new YesNoSetting(true))], [new PortInfo("Yes/No", PortType.YesNo)], [], i => Out("Yes/No", i.Input("Yes/No"))),
        Kind(
            "value.random",
            [
                new PortInfo("Minimum", PortType.Number, new NumberSetting(0)),
                new PortInfo("Maximum", PortType.Number, new NumberSetting(100)),
                new PortInfo("Seed", PortType.Number, new NumberSetting(0)),
                new PortInfo("Per card", PortType.YesNo, new YesNoSetting(true)),
            ],
            [new PortInfo("Number", PortType.Number)],
            [],
            i =>
            {
                var (low, high) = (i.Number("Minimum"), i.Number("Maximum"));
                var unit = Seeds.Of(i.YesNo("Per card") ? i.Card.Id.ToString() : "", i.Number("Seed")) / (double)uint.MaxValue;
                return Out("Number", new NumberFlow(Finite(low + ((high - low) * unit))));
            }),
        Kind(
            Direction,
            [
                new PortInfo("Angle", PortType.Number, new NumberSetting(120)),
                new PortInfo("Distance", PortType.Length, new LengthSetting(Length.Millimetre(1))),
                new PortInfo("Project light", PortType.YesNo, new YesNoSetting(true)),
            ],
            [new PortInfo("X", PortType.Length), new PortInfo("Y", PortType.Length)],
            [],
            i =>
            {
                // Away from a light at the angle, as a shadow falls: a light up and to the left moves things down and right.
                var angle = (i.YesNo("Project light") ? (double)i.Light.Angle : Finite(i.Number("Angle"))) * Math.PI / 180;
                var distance = i.Length("Distance").Points;
                return new Dictionary<string, Flow>
                {
                    ["X"] = new LengthFlow(ToLength(-Math.Cos(angle) * distance, LengthUnit.Point)),
                    ["Y"] = new LengthFlow(ToLength(Math.Sin(angle) * distance, LengthUnit.Point)),
                };
            }),
        Kind(
            "value.scale-length",
            [new PortInfo("Length", PortType.Length, new LengthSetting(Length.Millimetre(1))), new PortInfo("Percent", PortType.Number, Hundred)],
            [new PortInfo("Length", PortType.Length)],
            [],
            i => Out("Length", new LengthFlow(ToLength(i.Length("Length").Points * i.Number("Percent") / 100, LengthUnit.Point)))),
        Kind(
            "value.mix-colours",
            [
                new PortInfo("A", PortType.Colour, new ColourSetting(RgbColour.Black)),
                new PortInfo("B", PortType.Colour, new ColourSetting(RgbColour.White)),
                new PortInfo("Amount", PortType.Number, new NumberSetting(50)),
            ],
            [new PortInfo("Colour", PortType.Colour)],
            [],
            i => Out("Colour", new ColourFlow(Mix(i.Colour("A"), i.Colour("B"), Math.Clamp(i.Number("Amount") / 100, 0, 1))))),
        Kind(
            "logic.compare",
            [new PortInfo("A", PortType.Number, new NumberSetting(0)), new PortInfo("B", PortType.Number, new NumberSetting(0))],
            [new PortInfo("Yes/No", PortType.YesNo)],
            [new OptionInfo("Test", OptionType.Choice, ["equal", "not-equal", "less", "at-most", "more", "at-least"])],
            i => Out("Yes/No", new YesNoFlow(Compare(i.Choice("Test"), i.Number("A"), i.Number("B"))))),
        Kind(
            "logic.compare-text",
            [new PortInfo("A", PortType.Text, new TextSetting("")), new PortInfo("B", PortType.Text, new TextSetting(""))],
            [new PortInfo("Yes/No", PortType.YesNo)],
            [new OptionInfo("Test", OptionType.Choice, ["equal", "not-equal", "contains", "starts-with"])],
            i => Out("Yes/No", new YesNoFlow(CompareText(i.Choice("Test"), i.Text("A").Trim(), i.Text("B").Trim())))),
        .. Switches(),
        Kind(
            "card.field",
            [],
            [new PortInfo("Text", PortType.Text), new PortInfo("Number", PortType.Number), new PortInfo("Yes/No", PortType.YesNo)],
            [new OptionInfo("Field", OptionType.Field)],
            ReadField),
    ];

    private static readonly FrozenDictionary<string, NodeKind> ByKind = All.ToFrozenDictionary(k => k.Kind);

    public static NodeKind? Find(string kind) => ByKind.GetValueOrDefault(kind);

    /// <summary>
    /// The type an output gives, in <paramref name="graph"/>: a group's from its ports, a group input's from the
    /// graph's own ports, any other from the catalogue. Null for an output that doesn't exist or a kind not known.
    /// </summary>
    public static PortType? OutputType(LookGraph graph, NodeId node, string output)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return graph.Find(node) switch
        {
            { Kind: LookGraph.GroupKind, Inner: { } inner } => inner.Ports.FirstOrDefault(p => p.Direction == PortDirection.Output && p.Name == output)?.Type,
            { Kind: LookGraph.GroupInputKind } => graph.Ports.FirstOrDefault(p => p.Direction == PortDirection.Input && p.Name == output)?.Type,
            { } n => Find(n.Kind)?.Output(output)?.Type,
            null => null,
        };
    }

    /// <summary>The type an input takes, in <paramref name="graph"/>, found as <see cref="OutputType"/> is.</summary>
    public static PortType? InputType(LookGraph graph, NodeId node, string input)
    {
        ArgumentNullException.ThrowIfNull(graph);
        return graph.Find(node) switch
        {
            { Kind: LookGraph.GroupKind, Inner: { } inner } => inner.Ports.FirstOrDefault(p => p.Direction == PortDirection.Input && p.Name == input)?.Type,
            { Kind: LookGraph.GroupOutputKind } => graph.Ports.FirstOrDefault(p => p.Direction == PortDirection.Output && p.Name == input)?.Type,
            { } n => Find(n.Kind)?.Input(input)?.Type,
            null => null,
        };
    }

    /// <summary>Whether a wire may join these two ports: both known, of the same type, and without making a loop.</summary>
    public static bool CanConnect(LookGraph graph, LookLink link)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(link);
        return OutputType(graph, link.From, link.Output) is { } from
            && InputType(graph, link.To, link.Input) == from
            && !graph.MakesLoop(link);
    }

    /// <summary>The value an input has as a setting, or its default, as a flow; null for none.</summary>
    public static Flow? FlowOf(LookValue? value) => value switch
    {
        NumberSetting n => new NumberFlow((double)n.Number),
        LengthSetting l => new LengthFlow(l.Length),
        ColourSetting c => new ColourFlow(c.Colour),
        YesNoSetting b => new YesNoFlow(b.Value),
        TextSetting t => new TextFlow(t.Text),
        ColoursSetting r => new ColoursFlow(r.Row),
        _ => null,
    };

    /// <summary>The empty value of a type, for an input that has nothing: no picture, zero, black, no, empty text.</summary>
    public static Flow EmptyOf(PortType type) => type switch
    {
        PortType.Picture => new PictureFlow(EmptyPicture.Instance),
        PortType.Shape => new ShapeFlow(EmptyShape.Instance),
        PortType.Number => new NumberFlow(0),
        PortType.Length => new LengthFlow(Length.Zero),
        PortType.Colour => new ColourFlow(RgbColour.Black),
        PortType.YesNo => new YesNoFlow(false),
        PortType.Points => new PointsFlow(NoPoints.Instance),
        PortType.Colours => new ColoursFlow([]),
        _ => new TextFlow(""),
    };

    private static NodeKind Kind(string kind, ValueList<PortInfo> inputs, ValueList<PortInfo> outputs, ValueList<OptionInfo> options, Func<INodeInputs, IReadOnlyDictionary<string, Flow>> work) =>
        new(kind, inputs, outputs, options, work);

    private static PortInfo Picture(string name) => new(name, PortType.Picture);

    private static OptionInfo Choice<T>(string name, FrozenDictionary<string, T> choices)
        where T : struct, Enum => new(name, OptionType.Choice, [.. choices.Keys.OrderBy(k => choices[k])]);

    // How a gradient's colours run: how many times, and where in a run they start, in percent of one.
    private static PortInfo Repeat => new("Repeat", PortType.Number, new NumberSetting(1));

    private static PortInfo Shift => new("Shift", PortType.Number, new NumberSetting(0));

    private static double Runs(INodeInputs i) => Math.Clamp(Finite(i.Number("Repeat")), 0.01, 1000);

    private static double PartOfRun(INodeInputs i)
    {
        var shift = Finite(i.Number("Shift")) / 100;
        return shift - Math.Floor(shift);
    }

    // How a picture from a file or the card is laid.
    private static ValueList<PortInfo> Laid =>
    [
        new PortInfo("Size", PortType.Length, new LengthSetting(Length.Millimetre(20))),
        new PortInfo("Angle", PortType.Number, new NumberSetting(0)),
        new PortInfo("X", PortType.Length, new LengthSetting(Length.Zero)),
        new PortInfo("Y", PortType.Length, new LengthSetting(Length.Zero)),
    ];

    private static PictureLay LayOf(INodeInputs i)
    {
        var fit = Fits[i.Choice("Fit")];
        var size = fit == LookFit.Tile ? Length.Max(Length.Point(0.5m), i.Length("Size")) : Length.Zero; // only a tile has one
        return new PictureLay(fit, size, Finite(i.Number("Angle")) % 360, i.Length("X"), i.Length("Y"));
    }

    // What a random node is laid out by.
    private static PortInfo Seed => new("Seed", PortType.Number, new NumberSetting(0));

    private static PortInfo PerCard => new("Per card", PortType.YesNo, new YesNoSetting(true));

    private static uint SeedOf(INodeInputs i) => Seeds.Of(i.YesNo("Per card") ? i.Card.Id.ToString() : "", Finite(i.Number("Seed")));

    // What copies are filled with until someone chooses.
    private static ColoursSetting SomeColours =>
        new([new PlacedColour(0, new RgbColour(0xF2, 0xC9, 0x4C)), new PlacedColour(0.5, new RgbColour(0xE8, 0x7A, 0x3A)), new PlacedColour(1, new RgbColour(0xB0, 0x2E, 0x4A))]);

    private static PortInfo ShapePort(string name) => new(name, PortType.Shape);

    private static PortInfo PointsPort(string name) => new(name, PortType.Points);

    // How many points a number asks for: the nearest whole number, none for zero or less, and never more than there can be.
    private static int CountOf(INodeInputs i, string name)
    {
        var count = Math.Round(Finite(i.Number(name)), MidpointRounding.AwayFromZero);
        if (count > LookPoints.Most)
        {
            i.Note(LookProblemKind.TooManyPoints);
        }

        return (int)Math.Clamp(count, 0, LookPoints.Most);
    }

    /// <summary>How many cases "choose by text" has; chain another for more.</summary>
    public const int ChoiceCases = 4;

    // For each type: switch (yes → then, no → else) and choose (the value whose "when" matches a text, else otherwise).
    private static IEnumerable<NodeKind> Switches()
    {
        // The types a switch can choose between, with the value each port has until it is set or wired. (Here, not a
        // static field: the catalogue is built before fields declared after it.)
        (string Key, PortType Type, LookValue? Default)[] switchable =
        [
            ("picture", PortType.Picture, null),
            ("shape", PortType.Shape, null),
            ("number", PortType.Number, new NumberSetting(0)),
            ("length", PortType.Length, new LengthSetting(Length.Zero)),
            ("colour", PortType.Colour, new ColourSetting(RgbColour.Black)),
            ("text", PortType.Text, new TextSetting("")),
            ("points", PortType.Points, null),
            ("colours", PortType.Colours, new ColoursSetting([])),
        ];
        foreach (var (key, type, value) in switchable)
        {
            yield return Kind(
                $"logic.switch-{key}",
                [new PortInfo("If", PortType.YesNo, new YesNoSetting(true)), new PortInfo("Then", type, value), new PortInfo("Else", type, value)],
                [new PortInfo("Result", type)],
                [],
                i => Out("Result", i.Input(i.YesNo("If") ? "Then" : "Else")));

            ValueList<PortInfo> inputs =
            [
                new PortInfo("Key", PortType.Text, new TextSetting("")),
                .. Enumerable.Range(1, ChoiceCases).SelectMany(n => new[] { new PortInfo($"When {n}", PortType.Text, new TextSetting("")), new PortInfo($"Value {n}", type, value) }),
                new PortInfo("Otherwise", type, value),
            ];
            yield return Kind(
                $"logic.choose-{key}",
                inputs,
                [new PortInfo("Result", type)],
                [],
                i =>
                {
                    var wanted = i.Text("Key").Trim();
                    var match = Enumerable.Range(1, ChoiceCases).FirstOrDefault(n =>
                        i.Text($"When {n}").Trim() is { Length: > 0 } when && string.Equals(when, wanted, StringComparison.OrdinalIgnoreCase));
                    return Out("Result", i.Input(match > 0 ? $"Value {match}" : "Otherwise"));
                });
        }
    }

    private static bool Compare(string test, double a, double b) => test switch
    {
        "not-equal" => Math.Abs(a - b) > 1e-9,
        "less" => a < b - 1e-9,
        "at-most" => a <= b + 1e-9,
        "more" => a > b + 1e-9,
        "at-least" => a >= b - 1e-9,
        _ => Math.Abs(a - b) <= 1e-9,
    };

    // Words compare as people read them: ignoring case and the spaces at either end.
    private static bool CompareText(string test, string a, string b) => test switch
    {
        "not-equal" => !string.Equals(a, b, StringComparison.OrdinalIgnoreCase),
        "contains" => a.Contains(b, StringComparison.OrdinalIgnoreCase),
        "starts-with" => a.StartsWith(b, StringComparison.OrdinalIgnoreCase),
        _ => string.Equals(a, b, StringComparison.OrdinalIgnoreCase),
    };

    // Two colours of one kind mixed channel by channel; RGB and CMYK can't be without a print profile, so the node fails.
    private static Colour Mix(Colour a, Colour b, double t) => ColourMix.Between(a, b, t) ?? throw new NodeFailedException(LookProblemKind.MixedColourKinds);

    private static Dictionary<string, Flow> Shaped(LookShape shape) => Out("Shape", new ShapeFlow(shape));

    private static Dictionary<string, Flow> Placed(LookPoints points) => Out("Points", new PointsFlow(points));

    private static Dictionary<string, Flow> Out(string name, Flow value) => new() { [name] = value };

    private static Dictionary<string, Flow> Pic(Effect effect) => Out("Picture", new PictureFlow(effect));

    private static double Percent(double percent) => Math.Clamp(Finite(percent), 0, 100) / 100;

    // −100 to 100, as −1 to 1.
    private static double Plus(double percent) => Math.Clamp(Finite(percent), -100, 100) / 100;

    private static PortInfo Signed(string name) => new(name, PortType.Number, new NumberSetting(0));

    private static double Finite(double number) => double.IsFinite(number) ? number : throw new NodeFailedException(LookProblemKind.NoAnswer);

    private static double Maths(string operation, double a, double b) => operation switch
    {
        "add" => a + b,
        "subtract" => a - b,
        "multiply" => a * b,
        "divide" => b == 0 ? throw new NodeFailedException(LookProblemKind.NoAnswer) : a / b,
        "minimum" => Math.Min(a, b),
        _ => Math.Max(a, b),
    };

    // A length no card could need (a metre either way) is no answer, rather than an overflow.
    private static Length ToLength(double number, LengthUnit unit)
    {
        var length = Length.From(Finite(number), unit);
        return Length.Max(Length.Millimetre(-1000), Length.Min(Length.Millimetre(1000), length));
    }

    // The layer's picture and outline, and those of its own properties it has on this card.
    private static Dictionary<string, Flow> ReadLayer(INodeInputs i)
    {
        var outputs = new Dictionary<string, Flow> { ["Picture"] = new PictureFlow(LayerPicture.Instance), ["Shape"] = new ShapeFlow(LayerShape.Instance) };
        foreach (var (name, _) in LayerValues.All)
        {
            if (LayerValues.Of(i.Layer, name) is { } value)
            {
                outputs[name] = value;
            }
        }

        return outputs;
    }

    private static Dictionary<string, Flow> ReadField(INodeInputs i)
    {
        if (i.Setting("Field") is not FieldSetting { Field: var id } || i.Schema.Find(id) is null)
        {
            throw new NodeFailedException(LookProblemKind.NoField);
        }

        var value = i.Card.Get(id);
        var number = value switch
        {
            null => 0,
            NumberValue n => (double)n.Number,
            YesNoValue b => b.Value ? 1 : 0,
            _ => double.TryParse(i.Format(value), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) && double.IsFinite(parsed) ? parsed : (double?)null,
        };
        // A field that holds no number has no "Number" output for this card: whatever reads it passes through.
        var outputs = new Dictionary<string, Flow>
        {
            ["Text"] = new TextFlow(value is null ? "" : i.Format(value)),
            ["Yes/No"] = new YesNoFlow(value switch
            {
                null => false,
                YesNoValue b => b.Value,
                NumberValue n => n.Number != 0,
                MultiChoiceValue m => !m.Choices.IsEmpty,
                _ => i.Format(value).Length > 0,
            }),
        };
        if (number is { } found)
        {
            outputs["Number"] = new NumberFlow(found);
        }

        return outputs;
    }
}
