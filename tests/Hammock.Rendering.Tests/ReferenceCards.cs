using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Tests;

/// <summary>Invented cards for the golden images. Everything is drawn in code: no real artwork enters the repository.</summary>
internal static class ReferenceCards
{
    public static readonly FieldDef Type = new(new FieldId(Guid.Parse("01900000-0000-7000-8000-000000000003")), "Type", FieldType.Choice, ["Unit", "Spell"]);

    public static readonly SetId Set = new(Guid.Parse("01900000-0000-7000-8000-000000000010"));

    public static Length Mm(decimal mm) => Length.Millimetre(mm);

    public static Card Card(string type, int number) =>
        new Card(new CardId(Guid.Parse($"01900000-0000-7000-8000-0000000002{number:D2}")), Set, System.Collections.Immutable.ImmutableDictionary<FieldId, FieldValue>.Empty)
            .With(Type.Id, new ChoiceValue(type));

    private static LayerId Id(int n) => new(Guid.Parse($"01900000-0000-7000-8000-0000000004{n:D2}"));

    private static Transform At(decimal x, decimal y) => Transform.At(Mm(x), Mm(y));

    private static RgbColour Hex(string hex) => RgbColour.FromHex(hex);

    public static Template Card(params Layer[] layers) =>
        new(new TemplateId(Guid.Parse("01900000-0000-7000-8000-000000000300")), "Reference", PhysicalSize.Cards.Poker,
            Template.StandardBleed, Template.StandardSafeMargin, [.. layers], []);

    private static RectangleLayer Rect(int id, decimal x, decimal y, decimal w, decimal h, Paint? fill, Stroke? stroke = null, decimal radius = 0) =>
        new(Id(id), $"Rect {id}", At(x, y), 1, true, false, fill, stroke, Mm(w), Mm(h), Mm(radius));

    private static EllipseLayer Ellipse(int id, decimal x, decimal y, decimal w, decimal h, Paint? fill, Stroke? stroke = null) =>
        new(Id(id), $"Ellipse {id}", At(x, y), 1, true, false, fill, stroke, Mm(w), Mm(h));

    /// <summary>
    /// Looks (ADR 0044): the built-in drop shadow on a panel, a hand-wired CMYK shadow at 80 % on an orb, and a star that
    /// is only blurred, so print must draw it all as a picture, over a background with no look.
    /// </summary>
    public static Template Looks()
    {
        var background = Rect(1, -3, -3, 69, 94, new SolidPaint(Hex("#E9E4D8")));
        var panel = Rect(2, 6, 8, 51, 22, new SolidPaint(Hex("#F7F3EA")), Stroke.Solid(Hex("#1B2A49"), Mm(0.4m)), radius: 2);
        var orb = Ellipse(3, 8, 40, 22, 22, new SolidPaint(new CmykColour(0, 70, 90, 0)));
        var star = new PathLayer(Id(4), "Star", At(46, 52), 1, true, false, new SolidPaint(Hex("#1F6F78")), null, Star(10, FillRule.NonZero));

        var dropShadow = Evaluation.Looks.BuiltInRecipes.All[0].Recipe.AsGroup(new PanelPoint(200, 0));
        var shadow = Through(dropShadow, "Picture", "Picture");

        var input = Node("layer.in");
        var alpha = Node("picture.alpha");
        var offset = Node("picture.offset", ("X", new LengthSetting(Mm(2))), ("Y", new LengthSetting(Mm(2))));
        var blur = Node("picture.blur", ("Radius", new LengthSetting(Mm(1.5m))));
        var fill = Node("picture.fill", ("Colour", new ColourSetting(new CmykColour(100, 60, 0, 20))), ("Opacity", new NumberSetting(80)));
        var blend = Node("picture.blend");
        var output = Node("look.out");
        var cmykShadow = new LookGraph([input, alpha, offset, blur, fill, blend, output],
        [
            new LookLink(input.Id, "Picture", alpha.Id, "Picture"),
            new LookLink(alpha.Id, "Picture", offset.Id, "Picture"),
            new LookLink(offset.Id, "Picture", blur.Id, "Picture"),
            new LookLink(blur.Id, "Picture", fill.Id, "Picture"),
            new LookLink(fill.Id, "Picture", blend.Id, "Below"),
            new LookLink(input.Id, "Picture", blend.Id, "Above"),
            new LookLink(blend.Id, "Picture", output.Id, "Look"),
        ]);

        var soft = Through(Node("picture.blur", ("Radius", new LengthSetting(Mm(1)))), "Picture", "Picture");
        return Card(background, panel, orb, star)
            .SetLook(panel.Id, shadow)
            .SetLook(orb.Id, cmykShadow)
            .SetLook(star.Id, soft);
    }

    /// <summary>
    /// Every blend mode (ADR 0051), in a tile each: a gradient under a disc at the mode, over bare paper on its left. Then a
    /// blended group whose own parts overlap, a group left alone whose child blends with the card, and a looked layer.
    /// </summary>
    public static Template Blending()
    {
        var layers = new List<Layer>();
        var modes = Enum.GetValues<LayerBlend>();
        for (var i = 0; i < modes.Length; i++)
        {
            var (x, y) = (3 + (i % 4 * 15), 3 + (i / 4 * 15));
            layers.Add(Rect(10 + i, x + 3, y, 10, 13, new LinearGradient(LengthPoint.Mm(0, 0), LengthPoint.Mm(10, 13), [new GradientStop(0, Hex("#2D6CDB")), new GradientStop(0.5, Hex("#F2C94C")), new GradientStop(1, Hex("#3A2A22"))])));
            layers.Add(Ellipse(30 + i, x, y + 2, 11, 9, new SolidPaint(i % 2 == 0 ? Hex("#C8503C") : new CmykColour(70, 10, 40, 10))) with { Blend = modes[i] });
        }

        layers.Add(Rect(50, 3, 64, 57, 20, new SolidPaint(Hex("#E8C170"))));
        layers.Add(new GroupLayer(Id(51), "Blended whole", At(5, 66), 0.8, true, false,
            [Rect(52, 0, 0, 12, 12, new SolidPaint(Hex("#5AA9C9"))), Rect(53, 5, 4, 12, 12, new SolidPaint(Hex("#C95A8E"))) with { Blend = LayerBlend.Multiply }]) { Blend = LayerBlend.Multiply });
        layers.Add(new GroupLayer(Id(54), "Left alone", At(24, 66), 1, true, false,
            [Rect(55, 0, 0, 12, 12, new SolidPaint(Hex("#5AA9C9"))) with { Blend = LayerBlend.Multiply }]));
        var looked = Ellipse(56, 42, 66, 14, 14, new SolidPaint(Hex("#5AA9C9"))) with { Blend = LayerBlend.Multiply };
        layers.Add(looked);
        var shadow = Through(Evaluation.Looks.BuiltInRecipes.All[0].Recipe.AsGroup(new PanelPoint(200, 0)), "Picture", "Picture");
        return Card([.. layers]).SetLook(looked.Id, shadow);
    }

    /// <summary>A tiny picture enlarged twice: smoothed, and with hard-edged pixels, turned a little as well.</summary>
    public static Template PixelArt()
    {
        ImageLayer Gem(int id, decimal x, decimal y, PictureScaling scaling, double turn = 0) =>
            new(Id(id), $"Gem {id}", new Transform(Mm(x), Mm(y), turn), 1, true, false, "icons/tiny.png", Mm(24), Mm(24)) { Scaling = scaling };
        return Card(Rect(1, -3, -3, 69, 94, new SolidPaint(Hex("#E9E4D8"))),
            Gem(2, 5, 5, PictureScaling.Smooth), Gem(3, 34, 5, PictureScaling.Pixels), Gem(4, 34, 40, PictureScaling.Pixels, 20));
    }

    /// <summary>
    /// Shape looks (Phase 5, step 4): a panel with a rounded, outset yellow mat behind it; a star with a band along its
    /// outline under it; and a disc made a ring, its middle cut out. Every one stays a vector in print.
    /// </summary>
    public static Template ShapeLooks()
    {
        var background = Rect(1, -3, -3, 69, 94, new SolidPaint(Hex("#E9E4D8")));
        var panel = Rect(2, 8, 10, 47, 20, new SolidPaint(Hex("#1B2A49")));
        var star = new PathLayer(Id(3), "Star", At(14, 44), 1, true, false, new SolidPaint(Hex("#1F6F78")), null, Star(12, FillRule.NonZero));
        var disc = Ellipse(4, 34, 46, 24, 24, new SolidPaint(new CmykColour(0, 70, 90, 0)));

        LookGraph Under(params LookNode[] chain)
        {
            var (input, blend, output) = (Node("layer.in"), Node("picture.blend"), Node("look.out"));
            var links = new List<LookLink> { new(input.Id, "Shape", chain[0].Id, "Shape") };
            for (var i = 1; i < chain.Length; i++)
            {
                links.Add(new(chain[i - 1].Id, "Shape", chain[i].Id, "Shape"));
            }

            links.AddRange([
                new(chain[^1].Id, "Picture", blend.Id, "Below"),
                new(input.Id, "Picture", blend.Id, "Above"),
                new(blend.Id, "Picture", output.Id, "Look"),
            ]);
            return new LookGraph([input, .. chain, blend, output], [.. links]);
        }

        var mat = Under(
            Node("shape.offset", ("Amount", new LengthSetting(Mm(2.5m)))),
            Node("shape.round-corners", ("Radius", new LengthSetting(Mm(2)))),
            Node("shape.fill", ("Colour", new ColourSetting(new CmykColour(0, 0, 100, 0))), ("Opacity", new NumberSetting(50))));
        var band = Under(
            Node("shape.outline", ("Width", new LengthSetting(Mm(1.5m)))),
            Node("shape.fill", ("Colour", new ColourSetting(Hex("#F2C94C")))));

        // The disc becomes a ring: its own shape less itself shrunk by 4 mm, filled in place of the disc.
        var (input, shrink, combine, fill, output) = (Node("layer.in"), Node("shape.offset", ("Amount", new LengthSetting(Mm(-4)))),
            Node("shape.combine", ("Mode", new ChoiceSetting("subtract"))), Node("shape.fill", ("Colour", new ColourSetting(new CmykColour(0, 70, 90, 0)))), Node("look.out"));
        var ring = new LookGraph([input, shrink, combine, fill, output],
        [
            new LookLink(input.Id, "Shape", shrink.Id, "Shape"),
            new LookLink(input.Id, "Shape", combine.Id, "First"),
            new LookLink(shrink.Id, "Shape", combine.Id, "Second"),
            new LookLink(combine.Id, "Shape", fill.Id, "Shape"),
            new LookLink(fill.Id, "Picture", output.Id, "Look"),
        ]);

        return Card(background, panel, star, disc)
            .SetLook(panel.Id, mat)
            .SetLook(star.Id, band)
            .SetLook(disc.Id, ring);
    }

    /// <summary>
    /// One node's golden picture (Phase 5, step 4): a small card, a gradient star on grey, and the star's look the node
    /// with its own defaults between layer in and look out. A second picture input gets the star moved and filled blue;
    /// a second shape, the star shrunk; a light, the star's bevel; so each node shows what it does.
    /// </summary>
    public static Template OneNode(string kind)
    {
        var background = Rect(1, -3, -3, 36, 36, new SolidPaint(Hex("#C9CDD3")));
        var star = new PathLayer(Id(2), "Star", At(15, 15), 1, true, false,
            new LinearGradient(LengthPoint.Mm(-10, -10), LengthPoint.Mm(10, 10), [new GradientStop(0, Hex("#C0392B")), new GradientStop(1, Hex("#F2C94C"))]),
            null, Star(11, FillRule.NonZero));

        var found = Evaluation.Looks.NodeCatalogue.Find(kind) ?? throw new ArgumentException($"No node kind {kind}.", nameof(kind));
        var (input, node, output) = (Node("layer.in"), Node(kind), Node("look.out"));
        var nodes = new List<LookNode> { input, node, output };
        var links = new List<LookLink>();
        // Nodes that change nothing at their defaults are set to show what they do.
        (string, LookValue)[] showing = kind switch
        {
            "shape.make" => [("Kind", new ChoiceSetting("star")), ("Size", new LengthSetting(Mm(16)))],
            "shape.combine" => [("Mode", new ChoiceSetting("subtract"))],
            "shape.transform" => [("Scale across", new NumberSetting(60)), ("Turn", new NumberSetting(25)), ("Y", new LengthSetting(Mm(-2)))],
            "shape.roughen" => [("Amount", new LengthSetting(Mm(0.8m))), ("Per card", new YesNoSetting(false))],
            "points.grid" => [("Shift rows", new YesNoSetting(true))],
            "points.scatter" => [("Per card", new YesNoSetting(false))],
            "points.vary" => [("Vary", new ChoiceSetting("in-order")), ("Size from", new NumberSetting(40)), ("Size to", new NumberSetting(180)), ("Move to", new LengthSetting(Mm(2)))],
            "colour.curves" => [("Shadows", new NumberSetting(-40)), ("Midtones", new NumberSetting(60))],
            "colour.hue-saturation" => [("Hue", new NumberSetting(150)), ("Saturation", new NumberSetting(30))],
            "colour.levels" => [("Black", new NumberSetting(25)), ("White", new NumberSetting(75))],
            "picture.opacity" => [("Opacity", new NumberSetting(40))],
            "picture.file" => [("File", new AssetSetting("icons/gem.png")), ("Fit", new ChoiceSetting("tile")), ("Size", new LengthSetting(Mm(5))), ("Angle", new NumberSetting(20))],
            "picture.transform" => [("Scale across", new NumberSetting(70)), ("Turn", new NumberSetting(25)), ("Mirror", new ChoiceSetting("across"))],
            "picture.warp" => [("Amount", new LengthSetting(Mm(2)))],
            _ => [],
        };
        node = node with { Settings = [.. showing.Select(s => new NodeSetting(s.Item1, s.Item2))] };
        nodes[1] = node;

        LookNode Add(LookNode n)
        {
            nodes.Add(n);
            return n;
        }

        (NodeId From, string Output) Feed(PortType type, int index)
        {
            if (type == PortType.Points && index == 1)
            {
                return (Add(Node("points.circle")).Id, "Points");
            }

            if (type == PortType.Points)
            {
                var edge = Add(Node("points.edge", ("Count", new NumberSetting(10))));
                links.Add(new(input.Id, "Shape", edge.Id, "Shape"));
                return (edge.Id, "Points");
            }

            if (kind.EndsWith("copies", StringComparison.Ordinal) && type == PortType.Shape)
            {
                return (Add(Node("shape.make", ("Kind", new ChoiceSetting("drop")), ("Size", new LengthSetting(Mm(4))), ("Inner", new NumberSetting(60)))).Id, "Shape");
            }

            if (kind == "picture.copies")
            {
                var small = Add(Node("picture.transform", ("Scale across", new NumberSetting(25)), ("Scale down", new NumberSetting(25))));
                links.Add(new(input.Id, "Picture", small.Id, "Picture"));
                return (small.Id, "Picture");
            }

            if (type == PortType.Shape)
            {
                if (index == 0)
                {
                    return (input.Id, "Shape");
                }

                var shrink = Add(Node("shape.offset", ("Amount", new LengthSetting(Mm(-2)))));
                links.Add(new(input.Id, "Shape", shrink.Id, "Shape"));
                return (shrink.Id, "Shape");
            }

            if (kind == "picture.light" || (kind == "picture.height-to-normal" && index == 0))
            {
                var distance = Add(Node("picture.distance", ("Range", new LengthSetting(Mm(2)))));
                links.Add(new(input.Id, "Picture", distance.Id, "Picture"));
                if (kind == "picture.height-to-normal")
                {
                    return (distance.Id, "Picture");
                }

                var normal = Add(Node("picture.height-to-normal", ("Depth", new LengthSetting(Mm(1)))));
                links.Add(new(distance.Id, "Picture", normal.Id, "Picture"));
                return (normal.Id, "Picture");
            }

            if (index == 0)
            {
                return (input.Id, "Picture");
            }

            if (kind == "picture.warp")
            {
                return (Add(Node("picture.noise", ("Per card", new YesNoSetting(false)))).Id, "Picture");
            }

            var moved = Add(Node("picture.offset", ("X", new LengthSetting(Mm(4))), ("Y", new LengthSetting(Mm(3)))));
            var blue = Add(Node("picture.fill", ("Colour", new ColourSetting(Hex("#2D6CDF")))));
            links.Add(new(input.Id, "Picture", moved.Id, "Picture"));
            links.Add(new(moved.Id, "Picture", blue.Id, "Picture"));
            return (blue.Id, "Picture");
        }

        var counts = new Dictionary<PortType, int>();
        foreach (var port in found.Inputs.Where(p => p.Type is PortType.Picture or PortType.Shape or PortType.Points))
        {
            var index = counts[port.Type] = counts.GetValueOrDefault(port.Type, -1) + 1;
            var (from, fromPort) = Feed(port.Type, kind == "picture.blend" ? 1 - index : index); // a blend's moved copy goes below
            links.Add(new LookLink(from, fromPort, node.Id, port.Name));
        }

        var result = found.Outputs[0];
        if (result.Type == PortType.Shape)
        {
            var fill = Add(Node("shape.fill", ("Colour", new ColourSetting(Hex("#1B2A49")))));
            links.Add(new(node.Id, result.Name, fill.Id, "Shape"));
            links.Add(new(fill.Id, "Picture", output.Id, "Look"));
        }
        else if (result.Type == PortType.Points)
        {
            // A leaf at each point, over the star made faint.
            var leaf = Add(Node("shape.make", ("Kind", new ChoiceSetting("leaf")), ("Size", new LengthSetting(Mm(2.5m)))));
            var (copies, fill, faint, both) = (Add(Node("shape.copies")), Add(Node("shape.fill", ("Colour", new ColourSetting(Hex("#1B2A49"))))), Add(Node("picture.opacity", ("Opacity", new NumberSetting(30)))), Add(Node("picture.blend")));
            links.AddRange(
            [
                new(leaf.Id, "Shape", copies.Id, "Shape"), new(node.Id, result.Name, copies.Id, "Points"), new(copies.Id, "Shape", fill.Id, "Shape"),
                new(input.Id, "Picture", faint.Id, "Picture"), new(faint.Id, "Picture", both.Id, "Below"), new(fill.Id, "Picture", both.Id, "Above"), new(both.Id, "Picture", output.Id, "Look"),
            ]);
        }
        else
        {
            links.Add(new(node.Id, result.Name, output.Id, "Look"));
        }

        var small = new PhysicalSize(Mm(30), Mm(30));
        return (Card(background, star) with { Size = small }).SetLook(star.Id, new LookGraph([.. nodes], [.. links]));
    }

    /// <summary>
    /// A built-in effect (decision B) at its own settings on the gradient star, on grey: what adding it gives. Colour
    /// adjust changes nothing at its settings, so it is set to turn the hues round.
    /// </summary>
    public static Template OneEffect(string key, decimal radius = 11, params (string Name, LookValue Value)[] settings)
    {
        var size = (2 * radius) + 8;
        var background = Rect(1, -3, -3, size + 6, size + 6, new SolidPaint(Hex("#C9CDD3")));
        var star = new PathLayer(Id(2), "Star", At(size / 2, size / 2), 1, true, false,
            new LinearGradient(LengthPoint.Mm(-10, -10), LengthPoint.Mm(10, 10), [new GradientStop(0, Hex("#C0392B")), new GradientStop(1, Hex("#F2C94C"))]),
            null, Star(radius, FillRule.NonZero));
        var group = Evaluation.Looks.BuiltInRecipes.All.Single(r => r.Key == key).Recipe.AsGroup(new PanelPoint(0, 0));
        if (key == Evaluation.Looks.BuiltInRecipes.ColourAdjust)
        {
            group = group with { Settings = [.. group.Settings.Where(s => s.Name != "Hue"), new NodeSetting("Hue", new NumberSetting(150))] };
        }

        group = group with { Settings = [.. group.Settings.Where(s => settings.All(o => o.Name != s.Name)), .. settings.Select(s => new NodeSetting(s.Name, s.Value))] };
        var (input, output) = (Node("layer.in"), Node("look.out"));
        var takesShape = group.Inner!.Ports.Any(p => p is { Direction: PortDirection.Input, Type: PortType.Shape });
        var look = new LookGraph([input, group, output],
        [
            new LookLink(input.Id, "Picture", group.Id, "Picture"), new LookLink(group.Id, "Picture", output.Id, "Look"),
            .. takesShape ? [new LookLink(input.Id, "Shape", group.Id, "Shape")] : Array.Empty<LookLink>(),
            .. group.Inner.Ports.Where(p => p.Direction == PortDirection.Output && Enum.IsDefined(typeof(Evaluation.Finish), p.Name)).Select(p => new LookLink(group.Id, p.Name, output.Id, p.Name)),
        ]);
        return (Card(background, star) with { Size = new PhysicalSize(Mm(size), Mm(size)) }).SetLook(star.Id, look);
    }

    /// <summary>
    /// Finishes (ADR 0062): a frame of bare foil with a plain panel on it, art and a raised gem in ink over foil, a raised panel with foil
    /// studs and glossy buttons on it, a strip that lets the foil through, and a look that makes foil from noise.
    /// </summary>
    public static Template Finishes(bool finished = true)
    {
        var background = Rect(1, -3, -3, 69, 94, new LinearGradient(LengthPoint.Mm(0, 0), LengthPoint.Mm(0, 90), [new(0, Hex("#20324F")), new(1, Hex("#102033"))]));
        var foil = Rect(2, 3, 3, 57, 82, new SolidPaint(RgbColour.White), radius: 3) with { Finish = LayerFinish.Foil };
        var plain = Rect(3, 6, 6, 51, 10, new SolidPaint(Hex("#F7F3EA")), radius: 2);
        var art = Rect(4, 6, 19, 51, 34, new LinearGradient(LengthPoint.Mm(0, 0), LengthPoint.Mm(51, 34), [new(0, Hex("#C0392B")), new(0.5, Hex("#F2C94C")), new(1, Hex("#1F6F78"))])) with { Finish = LayerFinish.Foil };
        var gem = Ellipse(5, 22, 25, 20, 20, new SolidPaint(Hex("#7A1F5C"))) with { Finish = LayerFinish.Foil | LayerFinish.Raised };
        var panel = Rect(6, 6, 56, 51, 26, new SolidPaint(Hex("#22384F")), radius: 2) with { Finish = LayerFinish.Raised };
        var stud = new PathLayer(Id(7), "Stud", At(20, 66), 1, true, false, new SolidPaint(RgbColour.White), null, Star(7, FillRule.NonZero)) with { Finish = LayerFinish.Foil | LayerFinish.Raised };
        var glossy = Ellipse(8, 29, 60, 12, 12, new SolidPaint(Hex("#C0392B"))) with { Finish = LayerFinish.Gloss };
        var button = Ellipse(9, 43, 60, 12, 12, new SolidPaint(Hex("#1F6F78"))) with { Finish = LayerFinish.Gloss | LayerFinish.Raised };
        var noisy = Rect(10, 30, 74, 25, 6, new SolidPaint(Hex("#3B5B7A")), radius: 1);
        var strip = Rect(11, 3, 3, 8, 82, new SolidPaint(Hex("#2AA198"))) with { LetsFinishesThrough = true, Opacity = 0.8 };

        var (input, noise, output) = (Node("layer.in"), Node("picture.noise", ("Size", new LengthSetting(Mm(1.5m)))), Node("look.out"));
        var look = new LookGraph([input, noise, output], [new LookLink(input.Id, "Picture", output.Id, "Look"), new LookLink(noise.Id, "Picture", output.Id, "Foil")]);
        var card = Card(background, foil, plain, art, gem, panel, stud, glossy, button, noisy, strip);
        return finished ? card.SetLook(noisy.Id, look) : card with { Layers = [.. card.Layers.Select(l => l with { Finish = LayerFinish.None, LetsFinishesThrough = false })] };
    }

    /// <summary>
    /// Every way the nodes that make or move textures have (Phase 5, materials): patterns, crisp and rounded, noises, gradients
    /// with more colours, warps and streaks, a square each.
    /// </summary>
    public static Template Materials()
    {
        const int Across = 6;
        static IEnumerable<string> Choices(string kind, string option) => Evaluation.Looks.NodeCatalogue.Find(kind)!.Options.Single(o => o.Name == option).Choices;
        var none = new YesNoSetting(false);
        var rainbow = (Evaluation.Looks.NodeCatalogue.MoreColours, (LookValue)new ColoursSetting(
            [new PlacedColour(0.25, Hex("#F2C94C")), new PlacedColour(0.5, Hex("#27AE60")), new PlacedColour(0.75, Hex("#2D6CDF"))]));
        (string, LookValue)[] ends = [("Start", new ColourSetting(Hex("#C0392B"))), ("End", new ColourSetting(Hex("#C0392B"))), rainbow];
        var makers = new List<LookNode[]>();
        makers.AddRange(Choices("picture.pattern", "Kind").Select(k => new[] { Node("picture.pattern", ("Kind", new ChoiceSetting(k))) }));
        makers.AddRange(Choices("picture.pattern", "Kind").Select(k =>
            new[] { Node("picture.pattern", ("Kind", new ChoiceSetting(k)), ("Edge", new ChoiceSetting("rounded")), ("Angle", new NumberSetting(20)), ("Size", new LengthSetting(Mm(2.5m))), ("Thickness", new NumberSetting(80))) }));
        makers.AddRange(new (string, decimal, decimal)[] { ("value", 1, 8), ("cellular", 2, 3), ("fibres", 4, 1), ("fibres", 4, 8), ("scratches", 6, 1), ("scratches", 6, 20) }.Select(n =>
            new[] { Node("picture.noise", ("Kind", new ChoiceSetting(n.Item1)), ("Size", new LengthSetting(Mm(n.Item2))), ("Stretch", new NumberSetting(n.Item3)), ("Angle", new NumberSetting(30)), ("Per card", none)) }));
        makers.AddRange(Choices("picture.gradient", "Style").Select(s => new[] { Node("picture.gradient", [("Style", new ChoiceSetting(s)), ("Repeat", new NumberSetting(2)), ("Angle", new NumberSetting(30)), .. ends]) }));
        var soft = Node("picture.noise", ("Size", new LengthSetting(Mm(4))), ("Per card", none));
        makers.Add([soft, Node("colour.gradient-map", ("Shadows", new ColourSetting(Hex("#C0392B"))), ("Highlights", new ColourSetting(Hex("#C0392B"))), rainbow, ("Repeat", new NumberSetting(3)))]);
        makers.Add([soft, Node("colour.gradient-map", ("Repeat", new NumberSetting(4)), ("Shift", new NumberSetting(25)))]);
        var checks = Node("picture.pattern", ("Kind", new ChoiceSetting("checks")), ("Size", new LengthSetting(Mm(2))), ("Angle", new NumberSetting(0)));
        makers.AddRange(Choices("picture.warp", "Way").Select(w => new[] { checks, Node("picture.warp", ("Way", new ChoiceSetting(w)), ("Amount", new LengthSetting(Mm(2)))), soft }));
        var fine = Node("picture.noise", ("Size", new LengthSetting(Mm(0.6m))), ("Per card", none));
        makers.AddRange(Choices("picture.streak-blur", "Way").Select(w => new[] { fine, Node("picture.streak-blur", ("Way", new ChoiceSetting(w)), ("Length", new LengthSetting(Mm(6))), ("Angle", new NumberSetting(30))) }));

        var rows = (makers.Count + Across - 1) / Across;
        var template = Card(Rect(1, -3, -3, 72, 94, new SolidPaint(Hex("#C9CDD3")))) with { Size = new PhysicalSize(Mm((Across * 11) + 1), Mm((rows * 11) + 1)) };
        for (var i = 0; i < makers.Count; i++)
        {
            var square = Rect(2 + i, 1 + (i % Across * 11), 1 + (i / Across * 11), 10, 10, new SolidPaint(RgbColour.Black));
            var (nodes, output) = (makers[i].Select(n => n with { Id = NodeId.New() }).ToList(), Node("look.out"));
            var links = new List<LookLink>();
            var last = nodes[0];
            foreach (var next in nodes.Skip(1).Where(n => n.Kind != "picture.noise"))
            {
                links.Add(new LookLink(last.Id, "Picture", next.Id, "Picture"));
                last = next;
            }

            if (last.Kind == "picture.warp")
            {
                links.Add(new LookLink(nodes[^1].Id, "Picture", last.Id, "By"));
            }

            links.Add(new LookLink(last.Id, "Picture", output.Id, "Look"));
            template = (template with { Layers = [.. template.Layers, square] }).SetLook(square.Id, new LookGraph([.. nodes, output], [.. links]));
        }

        return template;
    }

    /// <summary>Every kind of node that gives a picture, a shape or points: each has a golden picture of its own.</summary>
    public static IEnumerable<string> PictureKinds() =>
        Evaluation.Looks.NodeCatalogue.All
            .Where(k => k.Kind is not ("layer.in" or "look.out") && k.Outputs is [{ Type: PortType.Picture or PortType.Shape or PortType.Points }, ..])
            .Select(k => k.Kind);

    // Layer in → one node → look out.
    private static LookGraph Through(LookNode node, string input, string output)
    {
        var (layer, look) = (Node("layer.in"), Node("look.out"));
        return new LookGraph([layer, node, look], [new LookLink(layer.Id, "Picture", node.Id, input), new LookLink(node.Id, output, look.Id, "Look")]);
    }

    private static LookNode Node(string kind, params (string Name, LookValue Value)[] settings) =>
        new(NodeId.New(), kind, new PanelPoint(0, 0), [.. settings.Select(s => new NodeSetting(s.Name, s.Value))]);

    /// <summary>Shapes, strokes, gradients, the three kinds of colour, transforms and opacity.</summary>
    public static Template Shapes()
    {
        var background = Rect(1, -3, -3, 69, 94, new LinearGradient(LengthPoint.Mm(0, 0), LengthPoint.Mm(0, 88),
            [new GradientStop(0, Hex("#1B2A49")), new GradientStop(0.6, Hex("#1F6F78")), new GradientStop(1, Hex("#B6F22E"))]));
        var panel = Rect(2, 5, 50, 53, 33, new SolidPaint(RgbColour.White), radius: 3) with { Opacity = 0.85 };
        var dashed = Rect(3, 4, 49, 55, 35, null, Stroke.Solid(Hex("#F2C94C"), Mm(0.6m)) with
        {
            Dashes = [Mm(2), Mm(1)], Cap = LineCap.Round,
        }, radius: 4);
        var orb = Ellipse(4, 6, 6, 24, 24, new RadialGradient(LengthPoint.Mm(9, 9), Mm(14),
        [
            new GradientStop(0, new RgbColour(255, 255, 255, RgbSpace.AdobeRgb)),
            new GradientStop(1, new RgbColour(0, 160, 80, RgbSpace.AdobeRgb), Opacity: 0.4),
        ]));
        var star = new PathLayer(Id(5), "Star", At(42, 18), 1, true, false,
            new SolidPaint(new CmykColour(0, 70, 90, 0)), new Stroke(new SolidPaint(new CmykColour(0, 0, 0, 100)), Mm(0.5m), LineJoin.Round),
            Star(12, FillRule.EvenOdd));
        var tilted = Rect(6, 34, 34, 14, 8, new SolidPaint(Hex("#C0392B"))) with
        {
            Transform = new Transform(Mm(34), Mm(34), Rotation: 15, ScaleX: 1.5, ScaleY: 0.75),
        };
        var faded = new GroupLayer(Id(7), "Faded", At(10, 56), 0.5, true, false,
        [
            Ellipse(8, 0, 0, 20, 20, new SolidPaint(Hex("#2D9CDB")), Stroke.Solid(RgbColour.Black, Mm(2))),
            Ellipse(9, 12, 4, 20, 20, new SolidPaint(Hex("#EB5757"))),
        ]);
        var hidden = Rect(10, 0, 0, 63, 88, new SolidPaint(RgbColour.Black)) with { Visible = false };
        return Card(background, panel, dashed, orb, star, tilted, faded, hidden);
    }

    /// <summary>Art frames in each fit, a project picture, a missing picture and a clipping group.</summary>
    public static Template Pictures()
    {
        var background = Rect(1, -3, -3, 69, 94, new SolidPaint(Hex("#26282E")));
        var fill = new ArtFrameLayer(Id(2), "Fill", At(4, 4), 1, true, false, Mm(55), Mm(30), ImageFit.Fill);
        var fit = new ArtFrameLayer(Id(3), "Fit", At(4, 37), 1, true, false, Mm(26), Mm(20), ImageFit.Fit);
        var manual = new ArtFrameLayer(Id(4), "Manual", At(33, 37), 1, true, false, Mm(26), Mm(20), ImageFit.Manual, LengthPoint.Mm(-10, -5), 0.5);
        var icon = new ImageLayer(Id(5), "Icon", At(4, 61), 1, true, false, "icons/gem.png", Mm(12), Mm(12));
        var missing = new ImageLayer(Id(6), "Missing", At(18, 61), 1, true, false, "icons/missing.png", Mm(12), Mm(12));
        var clip = new GroupLayer(Id(7), "Porthole", At(33, 60), 1, true, false,
        [
            Ellipse(8, 0, 0, 24, 24, null, Stroke.Solid(RgbColour.White, Mm(1))),
            new ArtFrameLayer(Id(9), "Clipped art", At(-4, -4), 1, true, false, Mm(32), Mm(32), ImageFit.Fill),
        ], Clips: true);
        return Card(background, fill, fit, manual, icon, missing, clip);
    }

    /// <summary>A frame whose rules change colour, hide a gem and fade a banner for spells.</summary>
    public static Template Variants()
    {
        var frame = Rect(1, -3, -3, 69, 94, new SolidPaint(Hex("#8C6239")));
        var inner = Rect(2, 3, 3, 57, 82, new SolidPaint(Hex("#F4E9D8")), Stroke.Solid(Hex("#3B2A1A"), Mm(0.75m)), 2);
        var gem = Ellipse(3, 48, 5, 10, 10, new SolidPaint(Hex("#D4AF37")), Stroke.Solid(Hex("#3B2A1A"), Mm(0.5m)));
        var banner = Rect(4, 3, 60, 57, 10, new SolidPaint(Hex("#3B2A1A")));
        var spell = Condition.Where(Clause.Is(Type.Id, new ChoiceValue("Spell")));
        var purple = new SolidPaint(Hex("#5B3F8C"));
        return Card(frame, inner, gem, banner) with
        {
            Rules =
            [
                new VariantRule(spell, [new SetFill(frame.Id, purple), new ShowLayer(gem.Id, false), new SetOpacity(banner.Id, 0.4)]),
                new VariantRule(spell, [new SetStrokePaint(inner.Id, purple)]),
            ],
        };
    }

    public static PathGeometry Star(decimal radius, FillRule rule)
    {
        // A five-pointed star drawn in one stroke: with even-odd filling its centre is a hole.
        var points = Enumerable.Range(0, 5)
            .Select(i => (i * 2 % 5 * 72 - 90) * Math.PI / 180)
            .Select(a => LengthPoint.Mm((decimal)Math.Round(Math.Cos(a) * (double)radius, 3), (decimal)Math.Round(Math.Sin(a) * (double)radius, 3)))
            .ToList();
        return new PathGeometry([new PathFigure(points[0], [.. points.Skip(1).Select(p => (PathSegment)new LineSegment(p))], Closed: true)], rule);
    }

    /// <summary>Invented art: a sunset of stripes and circles, 600 × 400 pixels.</summary>
    public static SKImage Art()
    {
        using var surface = SKSurface.Create(new SKImageInfo(600, 400, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        using (var sky = new SKPaint())
        {
            sky.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, 400),
                [new SKColor(0x2B, 0x1B, 0x4A), new SKColor(0xF2, 0x99, 0x4A)], null, SKShaderTileMode.Clamp);
            canvas.DrawRect(0, 0, 600, 400, sky);
        }

        using var sun = new SKPaint { Color = new SKColor(0xFF, 0xD1, 0x66), IsAntialias = true };
        canvas.DrawCircle(300, 260, 110, sun);
        using var stripe = new SKPaint { Color = new SKColor(0x1A, 0x10, 0x30), IsAntialias = true };
        for (var y = 280; y < 400; y += 24)
        {
            canvas.DrawRect(0, y, 600, 10, stripe);
        }

        using var marker = new SKPaint { Color = SKColors.White, IsAntialias = true };
        canvas.DrawCircle(20, 20, 12, marker); // shows which corner is the top-left
        return surface.Snapshot();
    }

    /// <summary>Invented icon: a faceted gem, 120 × 120 pixels.</summary>
    public static SKImage Gem()
    {
        using var surface = SKSurface.Create(new SKImageInfo(120, 120, SKColorType.Rgba8888, SKAlphaType.Premul));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.Transparent);
        using var path = new SKPath();
        path.MoveTo(60, 5);
        path.LineTo(115, 60);
        path.LineTo(60, 115);
        path.LineTo(5, 60);
        path.Close();
        using var fill = new SKPaint { Color = new SKColor(0x27, 0xAE, 0x60), IsAntialias = true };
        canvas.DrawPath(path, fill);
        using var facet = new SKPaint { Color = new SKColor(0xA9, 0xF5, 0xC8), IsAntialias = true };
        canvas.DrawRect(40, 40, 40, 40, facet);
        return surface.Snapshot();
    }

    /// <summary>Pictures for the reference cards: the art for every card and one project icon.</summary>
    /// <summary>Eight pixels a side: a potion, its corners see-through.</summary>
    public static SKImage Tiny()
    {
        string[] rows = ["..wwww..", "...ww...", "..bwwb..", ".brrrrb.", "brrrwrrb", "brrrrrrb", ".brrrrb.", "..bbbb.."];
        using var bitmap = new SKBitmap(new SKImageInfo(8, 8, SKColorType.Rgba8888, SKAlphaType.Unpremul));
        for (var y = 0; y < 8; y++)
        {
            for (var x = 0; x < 8; x++)
            {
                bitmap.SetPixel(x, y, rows[y][x] switch { 'w' => new SKColor(0xF4, 0xF1, 0xDE), 'b' => new SKColor(0x22, 0x22, 0x3B), 'r' => new SKColor(0xE0, 0x40, 0x5B), _ => SKColors.Transparent });
            }
        }

        return SKImage.FromBitmap(bitmap);
    }

    public sealed class Sources : IRenderSources, IDisposable
    {
        private readonly SourceImage _art = new(ReferenceCards.Art());
        private readonly SourceImage _gem = new(ReferenceCards.Gem());

        private readonly SourceImage _tiny = new(ReferenceCards.Tiny());

        public SourceImage? Asset(string asset) => asset switch { "icons/gem.png" => _gem, "icons/tiny.png" => _tiny, _ => null };

        public SourceImage? Art(CardId card) => _art;

        // Text is laid out by Hammock.Text and checked there; these cards are drawn without it.
        public LaidOutText? Text(TextOp text) => null;

        public void Dispose()
        {
            _art.Image.Dispose();
            _gem.Image.Dispose();
            _tiny.Image.Dispose();
        }
    }
}
