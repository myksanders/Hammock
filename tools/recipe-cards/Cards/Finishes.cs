using Hammock.Evaluation.Looks;
using static Hammock.RecipeCards.Draw;

namespace Hammock.RecipeCards.Cards;

/// <summary>The cards of real foil and height. Each is a good picture in ink alone too, for that is how the deck prints at home.</summary>
internal static class Finishes
{
    /// <summary>A rose window, whose panes are edged in metal as stained glass is.</summary>
    public static Illustration RoseWindow()
    {
        const double x = 31.5, y = 36.5;
        string Round(string id, int count, double from, string path, params string[] colours) => string.Join("\n", Enumerable.Range(0, count).Select(i =>
            $"""<path id="{id} {i + 1}" transform="rotate({N(from + (i * 360.0 / count))} {N(x)} {N(y)}) translate({P(x, y)})" d="{path}" fill="{colours[i % colours.Length]}"/>"""));
        var stones = string.Join(" ", Enumerable.Range(0, 24).Select(i =>
        {
            var (sin, cos) = Math.SinCos((i + 0.5) * Math.PI / 12);
            return $"M{P(x + (26.6 * cos), y + (26.6 * sin))} L{P(x + (30 * cos), y + (30 * sin))}";
        }));
        return new Illustration(
            [
                .. Ground("#352E4A", "Wall"),
                .. Svg($"""
                    <path id="Joints" d="M-5,4 H68 M-5,14 H68 M-5,24 H68 M-5,34 H68 M-5,44 H68 M-5,54 H68 M-5,64 H68 M-5,74 H68 M-5,84 H68 M8,4 V14 M56,4 V14 M1.6,14 V24 M62,24 V34 M61,44 V54 M2,54 V64 M10,64 V74 M34,64 V74 M55,64 V74 M22,74 V84 M46,74 V84" fill="none" stroke="#2C263F" stroke-width="0.7"/>
                    <circle id="Stone" cx="{N(x)}" cy="{N(y)}" r="30" fill="#8C829C"/>
                    <path id="Stones" d="{stones}" fill="none" stroke="#6E6581" stroke-width="0.6"/>
                    <circle id="Lead" cx="{N(x)}" cy="{N(y)}" r="26.7" fill="#17131F"/>
                    """),
                .. Group("Glass", Svg($"""
                    {Round("Petal", 12, 0, "M0,-15.1 C-2.4,-17 -4.9,-18.6 -4.9,-21.1 A4.9,4.5 0 0 1 4.9,-21.1 C4.9,-18.6 2.4,-17 0,-15.1Z", "#C9283C", "#2A5BC4")}
                    {Round("Drop", 12, 15, "M0,-23.7 a1.1,1.1 0 1 1 0.01,0Z", "#3FB6C9")}
                    {Round("Bead", 12, 15, "M0,-15.7 a1.05,1.05 0 1 1 0.01,0Z", "#F3B233")}
                    {Round("Pane", 12, 15, "M-1.8,-8.6 L-3.05,-12.9 A13.3,13.3 0 0 1 3.05,-12.9 L1.8,-8.6 A8.8,8.8 0 0 0 -1.8,-8.6Z", "#239C86", "#6B3FB0")}
                    {Round("Leaf", 6, 0, "M0,-2.7 C-1.2,-3.6 -2.8,-4.2 -2.8,-5.6 A2.8,2.3 0 0 1 2.8,-5.6 C2.8,-4.2 1.2,-3.6 0,-2.7Z", "#F0A02C", "#E2593A")}
                    <circle id="Heart" cx="{N(x)}" cy="{N(y)}" r="2" fill="#F7E7B0"/>
                    """)),
            ],
            ("Glass", [new Effect(BuiltInRecipes.FoilEdge, ("Width", Effect.Mm(0.55)), ("Colour", Effect.Rgb("#FFE3A0")))]));
    }

    /// <summary>A snow globe, just shaken: its glitter stays inside the glass, and behind the house.</summary>
    public static Illustration SnowGlobe()
    {
        static string Pine(double x, double y, double size) => string.Join("\n", Enumerable.Range(0, 3).Select(i =>
        {
            var (top, wide, tall) = (y - (size * (2.35 - (i * 0.62))), size * (0.44 + (i * 0.17)), size * 0.95);
            return $"""
                <path d="M{P(x, top)} L{P(x + wide, top + tall)} Q{P(x, top + (tall * 1.16))} {P(x - wide, top + tall)}Z" fill="#1E6A5C"/>
                <path d="M{P(x, top)} L{P(x + (wide * 0.62), top + (tall * 0.62))} L{P(x + (wide * 0.2), top + (tall * 0.5))} L{P(x - (wide * 0.12), top + (tall * 0.7))} L{P(x - (wide * 0.62), top + (tall * 0.62))}Z" fill="#F4FAFD"/>
                """;
        }).Prepend($"""<rect x="{N(x - (size * 0.09))}" y="{N(y - (size * 0.3))}" width="{N(size * 0.18)}" height="{N(size * 0.4)}" fill="#5A3A2C"/>"""));
        const string glass = """cx="31.5" cy="33" r="25" """;
        return new Illustration(
            [
                .. Ground("#C23B45", "Wall"),
                .. Svg("""
                    <path id="Table" d="M-5,69 H68 V93 H-5Z" fill="#8E2536"/>
                    <ellipse id="Shade" cx="31.5" cy="72.4" rx="24" ry="2.6" fill="#741B2C"/>
                    """),
                .. Svg($"""<defs><linearGradient id="night" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#1B2A63"/><stop offset="0.75" stop-color="#4C7FB8"/></linearGradient></defs><circle id="Air" {glass} fill="url(#night)"/>"""),
                .. Group("Scene", Svg($"""
                    <path id="Far snow" d="M6.9,37.6 C13,33.4 19,34 25,37 S42,39.4 56.2,36 A25,25 0 0 1 6.9,37.6Z" fill="#9DC3E0"/>
                    <g id="Left pine">{Pine(16, 43.6, 6.6)}</g>
                    <g id="Right pine">{Pine(47.6, 43, 7.8)}</g>
                    <path id="Snow" d="M8.1,41.6 C16,39 23,42 31,41.4 S47,38.6 55.4,40.2 A25,25 0 0 1 8.1,41.6Z" fill="#F4FAFD"/>
                    <path id="Path" d="M30,45.2 H33.4 C34,49 37.6,51.6 36,57.6 L28.4,57.8 C26.6,52.6 30.4,49 30,45.2Z" fill="#CBDFEE"/>
                    <path id="House" d="M24.4,34.4 H39 V45.4 H24.4Z" fill="#B5502F"/>
                    <path id="Logs" d="M24.4,36.8 H39 M24.4,39 H39 M24.4,41.2 H39 M24.4,43.4 H39" fill="none" stroke="#96401F" stroke-width="0.5"/>
                    <path id="Gable" d="M31.7,26.8 L39,34.4 H24.4Z" fill="#A34526"/>
                    <path id="Chimney" d="M35.4,25.6 H38 V32 H35.4Z" fill="#7B3A2A"/>
                    <path id="Roof" d="M31.7,24.4 L42,34 C42.2,35.4 40.6,36 39.8,35 L31.7,27.6 L23.6,35 C22.8,36 21.2,35.4 21.4,34Z" fill="#F4FAFD"/>
                    <path id="Cap" d="M35,25.4 C35,24 38.4,24 38.4,25.4 V26.2 H35Z" fill="#F4FAFD"/>
                    <path id="Door" d="M30,45.4 V39.6 A1.7,1.7 0 0 1 33.4,39.6 V45.4Z" fill="#5A2A1C"/>
                    <path id="Windows" d="M26,37.6 H28.6 V40.8 H26Z M34.8,37.6 H37.4 V40.8 H34.8Z M30.6,31 H32.8 V33.4 H30.6Z" fill="#FFD568"/>
                    """)),
                .. Svg($"""
                    <circle id="Glass" {glass} fill="none" stroke="#DCEBF6" stroke-width="0.9"/>
                    <path id="Gleam" d="M10.93,27.10 A21.4,21.4 0 0 1 19.53,15.26 M22.80,13.45 A21.4,21.4 0 0 1 24.18,12.89" fill="none" stroke="#FFFFFF" stroke-width="1.7" stroke-linecap="round" stroke-opacity="0.85"/>
                    <path id="Foot" d="M14.6,54.6 C22,58.6 41,58.6 48.4,54.6 L52.4,68.4 C53,70.4 51.6,72 49.6,72 H13.4 C11.4,72 10,70.4 10.6,68.4Z" fill="#E2A440"/>
                    <path id="Foot shade" d="M12.3,62.6 C24,66.2 39,66.2 50.7,62.6 L52.4,68.4 C53,70.4 51.6,72 49.6,72 H13.4 C11.4,72 10,70.4 10.6,68.4Z" fill="#C5842B"/>
                    <path id="Rim" d="M14.6,54.6 C22,58.6 41,58.6 48.4,54.6 L48.9,56.4 C41,60.4 22,60.4 14.1,56.4Z" fill="#F7CF7A"/>
                    """),
            ],
            ("Air", [new Effect(BuiltInRecipes.FoilSparkle, ("Count", Effect.Number(38)), ("Size", Effect.Mm(5.6)), ("Seed", Effect.Number(3)), ("Per card", Effect.YesNo(false)))]));
    }

    /// <summary>A tortoise from above, on its way to a strawberry. Its plates stand on its shell, which stands on the card.</summary>
    public static Illustration Tortoise()
    {
        // The shell about its middle: five plates down the back, four on either side, and small ones all round.
        double[] joints = [-15.6, -9.6, -3.2, 3.2, 9.6, 15.2];
        double[] narrow = [3, 4.6, 5, 5, 4.6, 2.6];
        var middles = Enumerable.Range(0, 5).Select(i => (joints[i] + joints[i + 1]) / 2).ToArray();
        double[] wide = [6, 7, 7.2, 7, 5.8];
        static (double X, double Y) On(double rx, double ry, double angle) => (rx * Math.Cos(angle), ry * Math.Sin(angle));
        static IEnumerable<(double X, double Y)> Arc(double rx, double ry, double from, double to, int steps = 5) => Enumerable.Range(0, steps + 1).Select(i => On(rx, ry, from + ((to - from) * i / steps)));

        // A plate a little smaller than its place, and as round as the pen that draws its edge.
        static string Plate(string name, IReadOnlyList<(double X, double Y)> corners, string colour, double shrink, double pen)
        {
            var (x, y) = (corners.Average(c => c.X), corners.Average(c => c.Y));
            var size = corners.Average(c => Math.Sqrt(((c.X - x) * (c.X - x)) + ((c.Y - y) * (c.Y - y))));
            var scale = Math.Max(0.1, 1 - (shrink / size));
            return $"""<path id="{name}" d="M{string.Join(" L", corners.Select(c => P(x + ((c.X - x) * scale), y + ((c.Y - y) * scale))))}Z" fill="{colour}" stroke="{colour}" stroke-width="{N(pen)}" stroke-linejoin="round"/>""";
        }

        const double rx = 14.2, ry = 17.4;
        var back = Enumerable.Range(0, 5).Select(i => (IReadOnlyList<(double X, double Y)>)
            [(-narrow[i], joints[i]), (narrow[i], joints[i]), (wide[i], middles[i]), (narrow[i + 1], joints[i + 1]), (-narrow[i + 1], joints[i + 1]), (-wide[i], middles[i])]).ToList();
        double[] sides = [-1.12, -0.5, 0.02, 0.54, 1.14]; // where the joints between the side plates meet the rim
        var flanks = Enumerable.Range(0, 4).SelectMany(i =>
        {
            List<(double X, double Y)> right = [(wide[i], middles[i]), .. Arc(rx, ry, sides[i], sides[i + 1]), (wide[i + 1], middles[i + 1]), (narrow[i + 1], joints[i + 1])];
            return new[] { right, [.. right.Select(p => (-p.X, p.Y))] };
        }).ToList();
        var rim = Enumerable.Range(0, 24).Select(i =>
        {
            var (from, to) = ((i - 0.5) * Math.PI / 12, (i + 0.5) * Math.PI / 12);
            return (IReadOnlyList<(double X, double Y)>)[.. Arc(18.9, 22.1, from, to, 3), .. Arc(15.2, 18.4, to, from, 3)];
        }).ToList();
        string Plates(string name, IEnumerable<IReadOnlyList<(double X, double Y)>> all, string colour, double shrink, double pen) =>
            string.Join("\n", all.Select((c, i) => Plate($"{name} {i + 1}", c, colour, shrink, pen)));
        List<IReadOnlyList<(double X, double Y)>> large = [.. back, .. flanks];

        const string placed = "translate(31.5 41) rotate(14)";
        static Effect Up(double width, double amount, double soften) =>
            new(BuiltInRecipes.Raised, ("Width", Effect.Mm(width)), ("Amount", Effect.Number(amount)), ("Soften", Effect.Mm(soften)));
        return new Illustration(
            [
                .. Ground("#BFD48A", "Meadow"),
                .. Svg("""
                    <path id="Grass" d="M6.5,11.0 Q7.0,12.4 7.6,13 M8.0,9.8 V13 M9.6,10.8 Q9.0,12.3 8.4,13 M11.2,7.8 Q11.6,8.9 12.1,9.4 M12.4,6.8 V9.4 M13.7,7.6 Q13.2,8.8 12.7,9.4 M24.6,5.8 Q25.1,7.1 25.6,7.6 M26.0,4.7 V7.6 M27.4,5.6 Q26.9,7.0 26.4,7.6 M54.1,64.6 Q54.6,66.0 55.2,66.6 M55.6,63.4 V66.6 M57.2,64.4 Q56.6,65.9 56.0,66.6 M57.8,61.8 Q58.2,62.9 58.7,63.4 M59.0,60.8 V63.4 M60.3,61.6 Q59.8,62.8 59.3,63.4 M6.2,68.6 Q6.7,69.9 7.2,70.4 M7.6,67.5 V70.4 M9.0,68.4 Q8.5,69.8 8.0,70.4 M56.4,32.0 Q56.8,33.1 57.3,33.6 M57.6,31.0 V33.6 M58.9,31.8 Q58.4,33.0 57.9,33.6 M4.4,45.4 Q4.8,46.5 5.3,47 M5.6,44.4 V47 M6.9,45.2 Q6.4,46.4 5.9,47" fill="none" stroke="#8FB05A" stroke-width="0.9" stroke-linecap="round" stroke-linejoin="round"/>
                    <g id="Strawberry" transform="translate(46.6 9.8) rotate(24)">
                    <path d="M0,6.2 C-3.6,4.4 -5,0.6 -4,-1.6 C-3,-3.6 -1,-3.4 0,-2.6 C1,-3.4 3,-3.6 4,-1.6 C5,0.6 3.6,4.4 0,6.2Z" fill="#D8343F"/>
                    <path d="M-2.2,0 v0.5 M0,1.2 v0.5 M2.2,0 v0.5 M-1.2,2.8 v0.5 M1.2,2.8 v0.5" fill="none" stroke="#FFD9A0" stroke-width="0.55" stroke-linecap="round"/>
                    <path d="M0,-2.4 C-1.4,-1 -2.8,-1.2 -3.8,-1.8 C-3,-3.4 -1.6,-3.8 -0.4,-3.4 L-0.6,-5 H0.6 L0.4,-3.4 C1.6,-3.8 3,-3.4 3.8,-1.8 C2.8,-1.2 1.4,-1 0,-2.4Z" fill="#4C8A3A"/>
                    </g>
                    """),
                .. Group("Tortoise",
                    Svg($"""
                        <g id="Limbs" transform="{placed}" fill="#6F8F4E">
                        <path d="M-12,-14 C-17,-22 -23.6,-22.6 -24.6,-19 C-25.6,-15.6 -21,-10 -14.6,-8Z"/>
                        <path d="M12,-14 C16,-23.4 22.4,-25 24.2,-21.6 C26,-18.2 21.6,-11 14.6,-8Z"/>
                        <path d="M-13,11 C-20,13 -24,19 -22,22 C-20,25 -13.6,22.4 -10,17Z"/>
                        <path d="M13,11 C20.6,11.6 25.4,16 24,19.4 C22.6,22.8 14.6,22 10,17Z"/>
                        <path d="M-1.8,20 C-1.4,23.6 -0.6,25.6 0.4,26.8 C1,25.4 1.8,23.4 1.8,20Z"/>
                        <path d="M-4,-19 C-5.4,-24 -5.4,-30.6 0,-30.8 C5.4,-30.6 5.4,-24 4,-19Z"/>
                        </g>
                        """),
                    Svg($"""
                        <g transform="{placed}">
                        <path id="Eyes" d="M-4.5,-26.6 a0.85,0.85 0 1 1 1.7,0 a0.85,0.85 0 1 1 -1.7,0Z M2.8,-26.6 a0.85,0.85 0 1 1 1.7,0 a0.85,0.85 0 1 1 -1.7,0Z" fill="#1F2A18"/>
                        <ellipse id="Shell" cx="0" cy="0" rx="19.4" ry="22.6" fill="#5B3A22"/>
                        </g>
                        """),
                    Group("Rim", Svg($"""<g transform="{placed}">{Plates("Rim plate", rim, "#C98A3C", 0.75, 0.9)}</g>""")),
                    Group("Plates", Svg($"""<g transform="{placed}">{Plates("Plate", large, "#A9682C", 1.2, 1.5)}</g>""")),
                    Group("Marks", Svg($"""<g transform="{placed}">{Plates("Mark", large, "#D79B48", 2.9, 1.1)}</g>"""))),
            ],
            ("Tortoise", [new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(1)), ("Size", Effect.Mm(1.8)), ("Colour", Effect.Rgb("#3F5A22")), ("Opacity", Effect.Number(60)))]),
            ("Limbs", [Up(1.8, 30, 0.6)]),
            ("Shell", [Up(5, 30, 1.2)]),
            ("Rim", [Up(1, 25, 0.35)]),
            ("Plates", [Up(1.9, 65, 0.6)]));
    }
}
