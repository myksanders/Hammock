using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using static Hammock.RecipeCards.Draw;

namespace Hammock.RecipeCards.Cards;

/// <summary>The cards of the raised edges, the outlines and the effects that change colours.</summary>
internal static class EdgesAndColours
{
    /// <summary>A bar of chocolate, already begun.</summary>
    public static Illustration Chocolate()
    {
        // Pieces four across, the last of the first row gone.
        var pieces = string.Join("\n", Enumerable.Range(0, 20).Where(i => i != 3).Select(i =>
            $"""<rect id="Piece" x="{N(11.2 + (i % 4 * 10.3))}" y="{N(8.2 + (i / 4 * 10.3))}" width="9.7" height="9.7" rx="0.8" fill="#7B4428"/>"""));
        const string turned = "rotate(-7 31.5 40)";
        return new Illustration(
            [
                .. Ground("#F2B8A2"),
                .. Svg($"""
                    <g transform="{turned}">
                    <path id="Slab" d="M10,8 C10,7.2 10.6,6.8 11.2,6.8 H41 L42.6,9.6 L41,12 L43,14.6 L42,17.2 L45,18.4 L48,17 L50,18.6 L53,17.4 V75 H10Z" fill="#5E3220"/>
                    </g>
                    """),
                .. Group("Pieces", Svg($"""<g transform="{turned}">{pieces}</g>""")),
                .. Svg($"""
                    <g transform="{turned}">
                    <path id="Foil" d="M7.6,44 L11,41.4 L14.4,44.6 L18,41 L22,44 L26,40.6 L30,43.6 L34.4,41 L38,44.2 L42,40.8 L46,43.8 L50,41.2 L55.4,44 V70 H7.6Z" fill="#C9D0D6"/>
                    </g>
                    """),
                .. Group("Sleeve", Svg($"""
                    <g transform="{turned}">
                    <path id="Paper" d="M6.8,49 H56.2 V108 H6.8Z" fill="#6CC5B4"/>
                    <path id="Bands" d="M6.8,52 H56.2 V53.2 H6.8Z M6.8,54.6 H56.2 V55.2 H6.8Z" fill="#FFF3DC"/>
                    <path id="Diamonds" d="{string.Join(" ", Enumerable.Range(0, 6).Select(i => $"M{P(11.8 + (i * 7.4), 60)} l2.2,-2.6 l2.2,2.6 l-2.2,2.6Z"))}" fill="#FFF3DC"/>
                    </g>
                    """)),
            ],
            ("Slab", [new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(1)), ("Size", Effect.Mm(1.6)), ("Colour", Effect.Rgb("#5A2418")), ("Opacity", Effect.Number(55)))]),
            ("Pieces", [new Effect(BuiltInRecipes.Bevel, ("Size", Effect.Mm(1.9)), ("Soften", Effect.Mm(0.3)), ("Highlight opacity", Effect.Number(45)), ("Shadow opacity", Effect.Number(60)), ("Shadow colour", Effect.Rgb("#2A1008")), ("Highlight colour", Effect.Rgb("#FFD9B0")))]),
            ("Foil", [new Effect(BuiltInRecipes.FauxFoil, ("Colours", Effect.Text("silver")), ("Relief", Effect.Mm(2)))]),
            ("Sleeve", [new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(0.6)), ("Size", Effect.Mm(1.4)), ("Opacity", Effect.Number(55)))]));
    }

    /// <summary>A bee pressed into the wax that closes a letter.</summary>
    public static Illustration Seal()
    {
        double[] edge = [18.4, 19.6, 18.6, 17.4, 18.8, 20.4, 19.2, 17.8, 18.2, 19.8, 21, 19.4, 17.8, 18.4, 19.4, 18.2];
        var points = edge.Select((r, i) => (X: 31.5 + (r * Math.Cos(i * Math.PI / 8)), Y: 42 + (r * Math.Sin(i * Math.PI / 8)))).ToList();

        // A smooth line through them all.
        var wax = $"M{P(points[0].X, points[0].Y)}" + string.Concat(points.Select((from, i) =>
        {
            var (before, to, after) = (points[(i + 15) % 16], points[(i + 1) % 16], points[(i + 2) % 16]);
            return $" C{P(from.X + ((to.X - before.X) / 6), from.Y + ((to.Y - before.Y) / 6))} {P(to.X - ((after.X - from.X) / 6), to.Y - ((after.Y - from.Y) / 6))} {P(to.X, to.Y)}";
        })) + "Z";
        const string dark = "#A31E2B";
        const string wing = $"""
            <path id="Front wing" fill="{dark}" d="M30.4,38.4 C25,30.8 18.4,31 17.8,34.6 C17.2,38.4 23.6,41.6 30.2,40Z"/>
            <path id="Back wing" fill="{dark}" d="M30,41 C24.6,40.6 20.2,43.2 21,45.8 C21.8,48.2 27,46.6 30.2,42.6Z"/>
            <path id="Feeler" fill="none" stroke="{dark}" stroke-width="0.8" stroke-linecap="round" d="M30.6,33.4 C30,31 28.6,30 26.8,29.8"/>
            """;
        return new Illustration(
            [
                .. Ground("#EBDDC2", "Envelope"),
                .. Svg("""
                    <path id="Sides" d="M-5,14 L25,48 L-5,82Z M68,14 L38,48 L68,82Z" fill="#E2D1B1"/>
                    <path id="Bottom" d="M-5,93 V78 L31.5,38 L68,78 V93Z" fill="#E7D8BA"/>
                    <path id="Flap" d="M-5,-5 H68 V4 L34,40.6 C32.4,42.2 30.6,42.2 29,40.6 L-5,4Z" fill="#F4E9D2"/>
                    """),
                .. Svg($"""<path id="Wax" d="{wax}" fill="#B3232F"/>"""),
                .. Group("Bee", Svg($"""
                    <circle id="Ring" cx="31.5" cy="42" r="14.6" fill="none" stroke="{dark}" stroke-width="1.2"/>
                    {Mirrored(wing)}
                    <circle id="Head" cx="31.5" cy="35" r="2.5" fill="{dark}"/>
                    <path id="Body" fill="{dark}" d="M28.4,38.2 H34.6 L35,40.8 H28Z M27.8,42 H35.2 C35.4,43 35.4,43.8 35.2,44.8 H27.8 C27.6,43.8 27.6,43 27.8,42Z M28.2,46 H34.8 C34.4,47.4 33.8,48.4 33.2,49.2 H29.8 C29.2,48.4 28.6,47.4 28.2,46Z M30.6,50.2 H32.4 L31.5,52.6Z"/>
                    """)),
            ],
            ("Flap", [new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(0.5)), ("Size", Effect.Mm(1.6)), ("Opacity", Effect.Number(35)), ("Colour", Effect.Rgb("#5A3A18")))]),
            ("Wax",
            [
                new Effect(BuiltInRecipes.Bevel, ("Size", Effect.Mm(2.6)), ("Soften", Effect.Mm(1.6)), ("Shadow colour", Effect.Rgb("#3A040C")), ("Highlight opacity", Effect.Number(60))),
                new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(0.8)), ("Size", Effect.Mm(1.4)), ("Colour", Effect.Rgb("#3A1408")), ("Opacity", Effect.Number(55))),
            ]),
            ("Bee", [new Effect(BuiltInRecipes.Emboss, ("Size", Effect.Mm(0.7)), ("Soften", Effect.Mm(0.35)), ("Shadow colour", Effect.Rgb("#3A040C")), ("Highlight colour", Effect.Rgb("#FFC9BE")))]));
    }

    /// <summary>One chameleon in four moods.</summary>
    public static Illustration Chameleon()
    {
        static Layer[] Mood(int number, double x, double y, double top, double height, bool flipped) => Group($"Mood {number}", Svg($"""
            <clipPath id="quarter"><rect x="{N(x)}" y="{N(top)}" width="37" height="{N(height)}"/></clipPath>
            <g id="View" clip-path="url(#quarter)">
            <rect id="Air" x="{N(x)}" y="{N(top)}" width="37" height="{N(height)}" fill="#CFE38C"/>
            <g transform="translate({N(flipped ? 62 : 1)} {N(y)}) scale({(flipped ? "-1.12" : "1.12")} 1.12)">
            <path id="Branch" d="M-6,22.4 C6,19.4 18,23 38,20.6 V23.2 C20,25.4 8,22 -6,25Z" fill="#6F8A3A"/>
            <path id="Far legs" d="M12.8,13.4 L14,17 L12.4,20.6 M17.4,13.6 L19,17.6 L17.4,20.8" fill="none" stroke="#2F8A4C" stroke-width="1.6" stroke-linejoin="round" stroke-linecap="round"/>
            <path id="Tail" d="M21.6,11 C26.4,14 27.4,20.8 23.4,22.6 C19.8,24 17.8,20.4 20,18.8 C22,17.6 23.6,19.8 22,20.8" fill="none" stroke="#3FA65A" stroke-width="1.7" stroke-linecap="round"/>
            <path id="Body" d="M2,10.6 C3,8.2 5.8,6.4 7.8,3.6 C8.8,2.2 10.4,2.6 11,4.6 C14.6,3.2 19.6,4.4 22,8 C23.4,10.2 23.4,12.4 22.4,14.2 C19.4,16.6 14,16.8 10.4,14.8 C9,14 7.6,13.2 6.4,13 C4.4,13 2.8,12.2 2,10.6Z" fill="#3FA65A"/>
            <path id="Stripes" d="M12.6,4.2 L13.8,4 L13.2,15.8 L11.8,15.4Z M16,4.2 L17.4,4.6 L16.8,16.2 L15.4,16.2Z M19.4,5.6 L20.6,6.4 L20,15.6 L18.8,16Z" fill="#8FD16A"/>
            <path id="Near legs" d="M11.4,13.6 L9.4,17 L10.8,20.8 M19,13.8 L15.6,16.6 L15.6,20.8" fill="none" stroke="#3FA65A" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round"/>
            <path id="Smile" d="M2.4,10.8 C4,11.2 6,11 7.4,10.6" fill="none" stroke="#23683A" stroke-width="0.4" stroke-linecap="round"/>
            <circle id="Eye" cx="7.2" cy="7.8" r="2" fill="#F6E27A"/><circle id="Pupil" cx="6.7" cy="7.6" r="0.8" fill="#1D2B22"/>
            </g>
            </g>
            """));

        static Effect[] Feeling(double hue, double saturation, double brightness) =>
            [new Effect(BuiltInRecipes.ColourAdjust, ("Hue", Effect.Number(hue)), ("Saturation", Effect.Number(saturation)), ("Brightness", Effect.Number(brightness)))];
        return new Illustration(
            [
                .. Mood(1, -5, 7, -5, 42, flipped: false),
                .. Mood(2, 31.5, 7, -5, 42, flipped: true),
                .. Mood(3, -5, 41.5, 36.5, 56.5, flipped: false),
                .. Mood(4, 31.5, 41.5, 36.5, 56.5, flipped: true),
            ],
            ("Mood 2", Feeling(-95, 25, 0)),
            ("Mood 3", Feeling(95, 10, 0)),
            ("Mood 4", Feeling(180, 20, 0)));
    }

    /// <summary>Birds on a wire against the evening sun.</summary>
    public static Illustration Birds()
    {
        static string Bird(double x, double y, double size, bool left, string body, string wing) => $"""
            <g id="Bird" transform="translate({N(x)} {N(y)}) scale({N(left ? -size : size)} {N(size)})">
            <path id="Legs" d="M-1.6,-1 V0.6 M0.4,-1 V0.6" fill="none" stroke="#8A5A2B" stroke-width="0.5"/>
            <path id="Body" d="M-6,-1.4 L-11.6,1.8 L-10.4,-2.4 C-8.6,-6 -4,-9 -0.4,-10 C-0.2,-12.4 2,-13.8 4.2,-13 C5.6,-12.5 6.3,-11.4 6.2,-10 C6.6,-5 3.4,-0.8 -1,-0.5 C-3,-0.4 -4.8,-0.8 -6,-1.4Z" fill="{body}"/>
            <path id="Wing" d="M0.6,-8 C-2,-8 -6.4,-5.6 -9.4,-2 C-5.4,-1.2 0.4,-2.4 0.6,-8Z" fill="{wing}"/>
            <path id="Beak" d="M6,-11.4 L9.2,-10.2 L6.1,-9.4Z" fill="#F2A33A"/>
            <circle id="Eye" cx="3.8" cy="-10.8" r="0.6" fill="#FFFFFF"/>
            </g>
            """;
        return new Illustration(
            [
                .. Ground("#F4844C", "Sky"),
                .. Svg("""
                    <circle id="Sun" cx="33" cy="38" r="21" fill="#FFD98A"/>
                    <path id="Clouds" d="M-5,20 H14 C16.6,20 16.6,23 14,23 H-5Z M46,12 H68 V15 H46 C43.4,15 43.4,12 46,12Z M50,56 H68 V59 H50 C47.4,59 47.4,56 50,56Z M-5,61 H9 C11.6,61 11.6,64 9,64 H-5Z" fill="#F99F62"/>
                    <path id="Wires" d="M-5,31.6 C16,35.6 46,35.6 68,30.6 M-5,63 C16,68.6 46,68.6 68,62" fill="none" stroke="#33203F" stroke-width="0.6"/>
                    """),
                .. Group("Birds", Svg(string.Concat(
                    Bird(14, 33.6, 1.02, left: false, "#3E8FC9", "#25618F"),
                    Bird(47.4, 33.4, 1.12, left: true, "#D9482B", "#97291A"),
                    Bird(12.6, 65.9, 1.06, left: false, "#E9B93C", "#B98518"),
                    Bird(30.6, 67.1, 1.16, left: false, "#57A65B", "#2F6F3A"),
                    Bird(51, 65.6, 0.96, left: true, "#8E63B8", "#5E3B84")) + """
                    <g id="Swallow" transform="translate(29.4 12.6) rotate(-24) scale(0.92)"><path id="Body" d="M0,-8 C1.4,-7.4 1.9,-5.6 2,-3.8 L2.2,1.6 C1.8,4 1.2,5.6 0.8,6.8 L3.4,14 L0,9 L-3.4,14 L-0.8,6.8 C-1.2,5.6 -1.8,4 -2.2,1.6 L-2,-3.8 C-1.9,-5.6 -1.4,-7.4 0,-8Z" fill="#3E8FC9"/><path id="Wings" d="M1.8,-4 C6,-5.4 11,-4.6 16,0.6 C11.4,-1.4 6.6,-1 2,1.8Z M-1.8,-4 C-6,-5.4 -11,-4.6 -16,0.6 C-11.4,-1.4 -6.6,-1 -2,1.8Z" fill="#25618F"/></g>
                    """)),
            ],
            ("Birds", [new Effect(BuiltInRecipes.ColourOverlay, ("Colour", Effect.Rgb("#33203F")), ("Opacity", Effect.Number(88)))]));
    }

    /// <summary>Mountains catching the last of the sun.</summary>
    public static Illustration Mountains()
    {
        static Effect[] Light(string top, string bottom) => [new Effect(BuiltInRecipes.GradientOverlay, ("Start", Effect.Rgb(bottom)), ("End", Effect.Rgb(top)), ("Opacity", Effect.Number(85)))];

        static string Pine(double x, double y, double size) =>
            $"M{P(x, y - (9 * size))} L{P(x + (2 * size), y - (5.4 * size))} H{N(x + (1.2 * size))} L{P(x + (3 * size), y - (2.4 * size))} H{N(x + (1.8 * size))} L{P(x + (3.8 * size), y + size)} H{N(x - (3.8 * size))} L{P(x - (1.8 * size), y - (2.4 * size))} H{N(x - (3 * size))} L{P(x - (1.2 * size), y - (5.4 * size))} H{N(x - (2 * size))}Z";

        return new Illustration(
            [
                .. Ground("#F2A07B", "Sky"),
                .. Svg("""
                    <circle id="Sun" cx="41" cy="27" r="8.4" fill="#FFF2C4"/>
                    <path id="Far range" d="M-5,44 L4,34 L11,39 L20,25 L27,33.6 L33,28 L43,40 L50,33 L58,40.6 L68,30 V93 H-5Z" fill="#C98BA0"/>
                    <path id="Great range" d="M-5,56 L3,49 L9,53 L22,36 L25.6,40 L29,37.4 L41,54 L47,48.4 L56,58 L68,47 V93 H-5Z" fill="#8E5E8E"/>
                    <path id="Near range" d="M-5,60 L8,66 L18,58.6 L30,67.4 L44,59 L55,66 L68,57 V93 H-5Z" fill="#4B3668"/>
                    """),
                .. Svg($"""
                    <path id="Pines" d="{Pine(6, 79, 1.3)} {Pine(13, 80, 0.95)} {Pine(50, 79, 1.05)} {Pine(58, 78.6, 1.5)} M-5,79 C14,74 40,82 68,77 V93 H-5Z" fill="#1E1B38"/>
                    """),
            ],
            ("Sky", Light("#5B4B9A", "#FFC07A")),
            ("Far range", Light("#FFB59A", "#B0679C")),
            ("Great range", Light("#FF8E72", "#5A3A86")),
            ("Near range", Light("#B2487E", "#241C48")));
    }

    /// <summary>A fox as a sticker, cut out along a white edge.</summary>
    public static Illustration Fox()
    {
        const string half = """
            <path id="Ear" d="M8.6,8 C15.6,8.6 24,14 28.6,22.6 L12,33 C8.4,25 7,15.6 8.6,8Z" fill="#E2682A"/>
            <path id="Inner ear" d="M12.4,13.2 C16.6,14.8 21,18.6 23.4,23 L14.6,28.6 C12.6,23.6 11.8,18 12.4,13.2Z" fill="#4A2323"/>
            """;
        const string cheek = """
            <path id="Cheek" d="M8.6,33 C16,33.6 24.6,39 27.4,47.6 L31.5,60.6 C19.6,55.6 9.4,45.6 8.6,33Z" fill="#FFF3E2"/>
            <path id="Eye" d="M17.4,36 C20,34.6 23.6,36 24.8,39.4 C21.6,40.4 18.4,39.4 17.4,36Z" fill="#33191C"/>
            <circle id="Glint" cx="21.6" cy="36.9" r="0.6" fill="#FFFFFF"/>
            """;
        return new Illustration(
            [
                .. Ground("#3F9E98"),
                .. Svg("""
                    <path id="Rays" d="M31.5,38 L-5,-5 H8Z M31.5,38 L22,-5 H38Z M31.5,38 L52,-5 H68Z M31.5,38 L68,10 V28Z M31.5,38 L68,44 V62Z M31.5,38 L68,78 V93H60Z M31.5,38 L46,93 H30Z M31.5,38 L14,93 H-2Z M31.5,38 L-5,76 V58Z M31.5,38 L-5,42 V24Z" fill="#48ABA4"/>
                    """),
                .. Group("Fox", Svg($"""
                    {Mirrored(half)}
                    <path id="Face" d="M31.5,20.6 C41.6,20.6 51,25 54.6,32.6 C54.4,46 43.4,56 31.5,60.6 C19.6,56 8.6,46 8.4,32.6 C12,25 21.4,20.6 31.5,20.6Z" fill="#F07F34"/>
                    <path id="Brow" d="M31.5,20.6 C34.6,20.6 37,21 39.4,21.6 C36,27 33.4,34 31.5,43 C29.6,34 27,27 23.6,21.6 C26,21 28.4,20.6 31.5,20.6Z" fill="#E2682A"/>
                    {Mirrored(cheek)}
                    <path id="Nose" d="M27.8,53.4 C29.6,52 33.4,52 35.2,53.4 C36,55.6 33.6,58.8 31.5,59.6 C29.4,58.8 27,55.6 27.8,53.4Z" fill="#33191C"/>
                    """)),
            ],
            ("Fox",
            [
                new Effect(BuiltInRecipes.Outline, ("Colour", Effect.Rgb("#FFFFFF")), ("Size", Effect.Mm(2.4))),
                new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(0.9)), ("Size", Effect.Mm(1.4)), ("Opacity", Effect.Number(50)), ("Colour", Effect.Rgb("#0E3533"))),
            ]));
    }

    /// <summary>A pilot's wings, edged in gold thread.</summary>
    public static Illustration Badge()
    {
        const string wing = """
            <path id="Wing" d="M25,30.6 C18,27.4 10,26.4 1.6,27.6 C2,30 3.2,31.6 5,32.6 C4.6,34.8 5.8,36.6 7.8,37.4 C7.8,39.6 9.2,41.2 11.4,41.8 C11.8,43.8 13.4,45.2 15.6,45.4 C16.6,47 18.4,47.8 20.4,47.6 L26.6,46Z" fill="#27406B"/>
            """;
        const string feathers = """
            <path id="Feathers" d="M7.4,31.6 C13,31.4 18,32.4 22.6,34.4 M10.4,35.6 C15,35.6 19,36.6 22.6,38.4 M14,39.8 C17.4,39.8 20,40.6 22.8,42" fill="none" stroke="#6F8FC4" stroke-width="0.6" stroke-linecap="round"/>
            """;
        var star = Around(31.5, 38.6, Enumerable.Range(0, 10).Select(i => (-90 + (i * 36.0), i % 2 == 0 ? 6.4 : 2.7)));
        Effect[] thread = [new Effect(BuiltInRecipes.InnerOutline, ("Colour", Effect.Rgb("#F0BE4F")), ("Size", Effect.Mm(0.8))), new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(0.7)), ("Size", Effect.Mm(1.2)), ("Colour", Effect.Rgb("#26100A")))];
        return new Illustration(
            [
                .. Ground("#7A4630", "Leather"),
                .. Svg("""
                    <path id="Pocket" d="M-5,12 H68 V62 L34,71 C32.4,71.4 30.6,71.4 29,71 L-5,62Z" fill="#864E36"/>
                    <path id="Seam" d="M-5,14.4 H68" fill="none" stroke="#C98F5E" stroke-width="0.5" stroke-dasharray="1.8 1.2"/>
                    <path id="Lower seam" d="M-5,59.6 L29.4,68.6 C30.8,69 32.2,69 33.6,68.6 L68,59.6" fill="none" stroke="#C98F5E" stroke-width="0.5" stroke-dasharray="1.8 1.2"/>
                    """),
                .. Svg(wing.Replace("\"Wing\"", "\"Left wing\"", StringComparison.Ordinal)),
                .. Svg($"""<g transform="matrix(-1 0 0 1 63 0)">{wing.Replace("\"Wing\"", "\"Right wing\"", StringComparison.Ordinal)}</g>""")
                    .SelectMany(l => ((GroupLayer)l).Layers),
                .. Svg(Mirrored(feathers)),
                .. Svg("""<path id="Shield" d="M31.5,24.4 C35,26.6 38.6,27.6 42.4,27.6 C43.6,39.4 40.4,49.4 31.5,55 C22.6,49.4 19.4,39.4 20.6,27.6 C24.4,27.6 28,26.6 31.5,24.4Z" fill="#B3352B"/>"""),
                .. Svg($"""<path id="Star" d="{star}" fill="#F8E7BE"/>"""),
            ],
            ("Left wing", thread), ("Right wing", thread), ("Shield", thread));
    }
}
