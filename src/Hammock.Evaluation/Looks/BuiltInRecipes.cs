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
/// node inside it. They are code, as the catalogue is; their names are keys the app shows in the user's language.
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

    // Builds a recipe's inside: nodes left to right, a group input whose first port is the picture, and the group's
    // own settings for the ports it shows.
    private sealed class Builder
    {
        private readonly List<LookNode> _nodes = [];
        private readonly List<LookLink> _links = [];
        private readonly List<GroupPort> _ports = [new("Picture", PortType.Picture, PortDirection.Input)];
        private readonly List<NodeSetting> _settings = [];
        private (LookNode Grown, LookNode Blurred, decimal X, decimal Y)? _spread;

        public Builder()
        {
            Picture = new LookNode(NodeId.New(), LookGraph.GroupInputKind, new PanelPoint(-240, 0), []);
            _nodes.Add(Picture);
        }

        /// <summary>The group's input node, whose "Picture" output is the picture coming in.</summary>
        public LookNode Picture { get; }

        public LookNode Add(string kind, decimal x, decimal y, LookNode? from, string? input, params (string Name, LookValue Value)[] settings)
        {
            var node = new LookNode(NodeId.New(), kind, new PanelPoint(x, y), [.. settings.Select(s => new NodeSetting(s.Name, s.Value))]);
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

        public LookNode Blend(LookNode below, LookNode above, decimal x, string mode)
        {
            var blend = Add("picture.blend", x, 0, below, "Below", ("Mode", new ChoiceSetting(mode)));
            Wire(above, blend, "Above");
            return blend;
        }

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

        public LookRecipe Done(string key, LookNode last)
        {
            Add(LookGraph.GroupOutputKind, _nodes.Max(n => n.Position.X) + 180, 0, last, "Picture");
            _ports.Add(new GroupPort("Picture", PortType.Picture, PortDirection.Output));
            return new LookRecipe(key, new LookGraph([.. _nodes], [.. _links]) { Ports = [.. _ports] }) { Settings = [.. _settings] };
        }
    }
}
