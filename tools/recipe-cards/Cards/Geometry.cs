using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using static Hammock.RecipeCards.Draw;

namespace Hammock.RecipeCards.Cards;

/// <summary>The cards of the effects that make many from one, or follow an outline.</summary>
internal static class Geometry
{
    /// <summary>A knight's shield, its rim held on with studs.</summary>
    public static Illustration Shield()
    {
        // A sword behind the shield, its point up.
        static string Sword(string name, double turn) => $"""
            <g id="{name}" transform="rotate({N(turn)} 31.5 41)">
            <path id="{name}, light" d="M31.5,-4 L29.2,1 V68 H31.5Z" fill="#CBD5E2"/>
            <path id="{name}, dark" d="M31.5,-4 L33.8,1 V68 H31.5Z" fill="#8E9DB4"/>
            <path id="{name}, grip" d="M30.1,68 H32.9 V77 H30.1Z" fill="#6B3A2A"/>
            <path id="{name}, guard" d="M24.2,66.4 C27,68 36,68 38.8,66.4 V69.6 C36,70.2 27,70.2 24.2,69.6Z" fill="#C9973A"/>
            <circle id="{name}, pommel" cx="31.5" cy="78" r="2.1" fill="#C9973A"/>
            </g>
            """;

        const string field = "M15.6,14 H47.4 V34 C47.4,49.4 41.6,58.6 31.5,64.6 C21.4,58.6 15.6,49.4 15.6,34Z";
        return new Illustration(
            [
                .. Ground("#25304F", "Wall"),
                .. Svg("""
                    <path id="Stones" d="M-5,9 H68 M-5,27 H68 M-5,45 H68 M-5,63 H68 M-5,81 H68 M10,-5 V9 M44,-5 V9 M26,9 V27 M58,9 V27 M8,27 V45 M42,27 V45 M24,45 V63 M59,45 V63 M12,63 V81 M46,63 V81 M30,81 V93" fill="none" stroke="#1D2742" stroke-width="0.9"/>
                    """),
                .. Group("Swords", Svg(Sword("Left sword", 40) + Sword("Right sword", -40))),
                .. Group("Shield",
                    Svg("""<path id="Rim" d="M10,8.4 H53 V34 C53,52.6 45.6,64.4 31.5,71.2 C17.4,64.4 10,52.6 10,34Z" fill="#C9973A"/>"""),
                    Group("Field", Svg($"""
                        <clipPath id="field"><path d="{field}"/></clipPath>
                        <g id="Colours" clip-path="url(#field)">
                        <rect id="Red" x="14" y="12" width="18" height="56" fill="#A92F2F"/>
                        <rect id="Dark red" x="31.5" y="12" width="18" height="56" fill="#8A2329"/>
                        </g>
                        """)),
                    Svg("""
                        <path id="Light side" d="M31.5,19.4 L41,37.4 L31.5,57.4Z" fill="#F7E6B8"/>
                        <path id="Dark side" d="M31.5,19.4 L22,37.4 L31.5,57.4Z" fill="#E0C27C"/>
                        """)),
            ],
            ("Rim",
            [
                new Effect(BuiltInRecipes.Bevel, ("Size", Effect.Mm(1.3)), ("Soften", Effect.Mm(0.35))),
                new Effect(BuiltInRecipes.Studs, ("Size", Effect.Mm(2.7)), ("Spacing", Effect.Mm(5.1)), ("Inset", Effect.Mm(2.8)), ("Colour", Effect.Rgb("#FBE6A6"))),
            ]),
            ("Field", [new Effect(BuiltInRecipes.InnerShadow, ("Distance", Effect.Mm(0.9)), ("Size", Effect.Mm(1.4)), ("Opacity", Effect.Number(70)))]),
            ("Shield", [new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(2)), ("Size", Effect.Mm(2.4)), ("Opacity", Effect.Number(65)))]));
    }

    /// <summary>A compass rose, with rays out to the edge of the chart.</summary>
    public static Illustration Compass()
    {
        const double x = 31.5, y = 37;

        // One point of the rose in two halves, one in the light: its direction, how far it goes, and how far out its foot's corners are.
        static string Point(string name, double turn, double length, double foot, string light, string dark)
        {
            var (tip, one, other) = (Around(x, y, [(turn - 90, length)]), Around(x, y, [(turn - 135, foot)]), Around(x, y, [(turn - 45, foot)]));
            static string Bare(string path) => path[1..^1];
            return $"""
                <path id="{name}, dark" d="M{P(x, y)} L{Bare(one)} L{Bare(tip)}Z" fill="{dark}"/>
                <path id="{name}, light" d="M{P(x, y)} L{Bare(tip)} L{Bare(other)}Z" fill="{light}"/>
                """;
        }

        var ring = string.Concat(Enumerable.Range(0, 60).Select(i =>
        {
            var angle = i * 6 * Math.PI / 180;
            return $"""<circle cx="{N(x + (28 * Math.Sin(angle)))}" cy="{N(y - (28 * Math.Cos(angle)))}" r="{(i % 5 == 0 ? "0.62" : "0.24")}"/>""";
        }));
        var small = string.Concat(Enumerable.Range(0, 8).Select(i => Point($"Small {i + 1}", (i * 45) + 22.5, 13.4, 5.2, "#F08A4B", "#C9602F")));
        var middle = string.Concat(Enumerable.Range(0, 4).Select(i => Point($"Middle {i + 1}", (i * 90) + 45, 18.6, 5.2, "#93CEC4", "#569B96")));
        var great = string.Concat(Enumerable.Range(0, 4).Select(i => Point($"Great {i + 1}", i * 90, 25.6, 5.2, "#FFF3D6", "#DDB873")));
        return new Illustration(
            [
                // As far above the rose as below it, for the rays come from the middle of the sea.
                .. Svg($"""<rect id="Sea" x="-5" y="{N(y - 56)}" width="73" height="112" fill="#123049"/>"""),
                .. Svg($"""<g id="Ring" fill="#FFF3D6">{ring}</g>"""),
                .. Group("Rose", Svg(small + middle + great)),
            ],
            ("Sea", [new Effect(BuiltInRecipes.Sunburst, ("Rays", Effect.Number(24)), ("Colour", Effect.Rgb("#2F82AE")), ("Opacity", Effect.Number(48)))]),
            ("Rose", [new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(0.9)), ("Size", Effect.Mm(1.2)), ("Opacity", Effect.Number(45)))]));
    }

    /// <summary>A tree in autumn, whose crown is nothing but leaves.</summary>
    public static Illustration Tree()
    {
        string[] colours = ["#E4572E", "#F2A12E", "#C6373F", "#D97A26", "#8A9A3A"];
        (string, LookValue)[] leaves = [("Colours", Effect.Colours(colours)), ("Smallest", Effect.Number(62)), ("Per card", Effect.YesNo(false)), ("Show layer", Effect.YesNo(false))];
        return new Illustration(
            [
                .. Ground("#FBF1DC", "Sky"),
                .. Svg("""
                    <path id="Far hill" d="M-5,66 C10,59 24,62 38,65 S58,64 68,60 V93 H-5Z" fill="#F3DDB0"/>
                    <path id="Hill" d="M-5,72 C12,66 30,67.4 44,69.6 S60,70 68,68 V93 H-5Z" fill="#E7C080"/>
                    <path id="Trunk" d="M28.4,72.4 C31,66 31,56 30.6,46 L22,34.4 L23,33.6 L30.8,42 L30,24 L31.4,24 L33,40 L41.6,29 L42.6,29.8 L34.4,45.6 C34.4,56 35,66 38,72.6 C35,71.4 33.8,71.6 32.6,73 C31.6,71.6 30.6,71.6 28.4,72.4Z" fill="#5E3B2C"/>
                    <path id="Twigs" d="M23,34.6 L15,30 M26,39 L16.4,38.6 M41,31.4 L49,27.6 M37.4,38.6 L48,37.6 M30.8,28 L25,18 M31.4,26 L36.4,15" fill="none" stroke="#5E3B2C" stroke-width="0.8" stroke-linecap="round"/>
                    <path id="Fallen" d="M6,71 C14,68.6 48,68.8 58,70.6 C57,74.4 8,74.8 6,71Z" fill="#D97A26"/>
                    <path id="Crown" d="M31.5,5.4 C40,4.6 45.6,8 48.4,12.4 C55,14.6 58.6,21 57.6,27.6 C58.4,34 54,40.4 47,41.6 C43,46.4 36,47.4 31.5,45 C27,47.4 20,46.4 16,41.6 C9,40.4 4.6,34 5.4,27.6 C4.4,21 8,14.6 14.6,12.4 C17.4,8 23,4.6 31.5,5.4Z" fill="#8A9A3A"/>
                    """),
            ],
            ("Fallen", [new Effect(BuiltInRecipes.Scatter, [("Count", Effect.Number(34)), ("Size", Effect.Mm(3.4)), ("Seed", Effect.Number(4)), .. leaves])]),
            ("Crown", [new Effect(BuiltInRecipes.Scatter, [("Count", Effect.Number(430)), ("Size", Effect.Mm(5)), ("Seed", Effect.Number(1)), .. leaves])]));
    }

    /// <summary>Three cards in a hand, each with as many stars as its number says. The one in front has the number of the real card.</summary>
    public static Illustration Hand()
    {
        const string ink = "#3B2F6B";
        static Layer[] Held(string name, double x, double y, double turn, TextPart number)
        {
            var shape = Svg($"""
                <rect id="{name} paper" x="{N(x - 13.4)}" y="{N(y - 13.4)}" width="26.8" height="38" rx="2.2" fill="#F8EDD3"/>
                <rect id="{name} edge" x="{N(x - 12.2)}" y="{N(y - 12.2)}" width="24.4" height="35.6" rx="1.3" fill="none" stroke="#E0C79A" stroke-width="0.5"/>
                <circle id="{name} disc" cx="{N(x)}" cy="{N(y)}" r="10.6" fill="{ink}"/>
                <path id="{name} words" d="M{P(x - 7, y + 14.2)} h14 M{P(x - 8.6, y + 17)} h17.2 M{P(x - 5, y + 19.8)} h10" fill="none" stroke="#D3B98A" stroke-width="0.9" stroke-linecap="round"/>
                """);
            var words = Words(number, x - 8, y - 4.7, 16, 22, "#FFC93C", name + " number");
            return
            [
                GroupLayer.Create(name, [.. shape, .. words]) with
                {
                    Transform = About(x, y, turn),
                },
            ];
        }

        static Effect Stars(LookValue? number) => new(
            BuiltInRecipes.Count,
            [("Size", Effect.Mm(3.5)), ("Radius", Effect.Mm(8)), ("Colour", Effect.Rgb("#FFC93C")), .. number is null ? [] : new[] { ("Number", number) }]) { FromCard = number is null ? "Number" : null };
        Effect[] shadow = [new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(1.2)), ("Size", Effect.Mm(2)), ("Opacity", Effect.Number(60)))];
        return new Illustration(
            [
                .. Ground("#221C38", "Table"),
                .. Held("Left card", 15.8, 19.4, -11, new LiteralText("3")),
                .. Held("Right card", 47.2, 19.4, 11, new LiteralText("12")),
                .. Held("Front card", 31.5, 45, 0, new FieldText(Deck.Number)),
            ],
            ("Left card disc", [Stars(Effect.Number(3))]),
            ("Right card disc", [Stars(Effect.Number(12))]),
            ("Front card disc", [Stars(null)]),
            ("Left card", shadow),
            ("Right card", shadow),
            ("Front card", shadow));
    }

    /// <summary>A pirate's map, torn out of a larger one.</summary>
    public static Illustration Map()
    {
        static string Mountain(double x, double y, double size) => $"""
            <path d="M{P(x - size, y)} L{P(x, y - (size * 1.7))} L{P(x + (size * 0.25), y)}Z" fill="#B08A56"/>
            <path d="M{P(x, y - (size * 1.7))} L{P(x + size, y)} L{P(x + (size * 0.25), y)}Z" fill="#7F5D37"/>
            """;
        static string Palm(double x, double y) => $"""
            <path d="M{P(x, y)} C{P(x + 0.6, y - 2)} {P(x + 0.4, y - 3.6)} {P(x - 0.2, y - 5)}" fill="none" stroke="#7F5D37" stroke-width="0.7" stroke-linecap="round"/>
            <path d="M{P(x - 0.2, y - 5)} c-1.4,-1.6 -3,-1.2 -3.6,0.4 M{P(x - 0.2, y - 5)} c1.4,-1.6 3,-1.2 3.6,0.4 M{P(x - 0.2, y - 5)} c-1.6,-0.2 -2.6,1 -2.4,2.4 M{P(x - 0.2, y - 5)} c1.6,-0.2 2.6,1 2.4,2.4 M{P(x - 0.2, y - 5)} c-0.2,-1.4 0.4,-2.2 1.4,-2.4" fill="none" stroke="#5E7D46" stroke-width="0.9" stroke-linecap="round"/>
            """;
        return new Illustration(
            [
                .. Ground("#4C6B45", "Table"),
                .. Svg("""<path id="Boards" d="M-5,14 H68 M-5,34 H68 M-5,54 H68 M-5,74 H68" fill="none" stroke="#425E3C" stroke-width="1"/>"""),
                .. Group("Map", Svg($"""
                    <g id="Drawing" transform="rotate(-4 31.5 38)">
                    <rect id="Parchment" x="8" y="6" width="47" height="64" fill="#EBCF94"/>
                    <path id="Sea" d="M8,6 H29 C27,11 21,12.4 19.4,17 C18,21.4 13,22 8,25Z M55,48 C49,50 47.4,54.6 43,57 C38,59.6 37,65 33,70 H55Z" fill="#8FB9A8"/>
                    <path id="Waves" d="M10.6,10.6 c1,-1 2,-1 3,0 s2,1 3,0 M12,15 c1,-1 2,-1 3,0 M18.6,9 c1,-1 2,-1 3,0 M45.4,62 c1,-1 2,-1 3,0 s2,1 3,0 M43,66 c1,-1 2,-1 3,0 M49.6,56.6 c1,-1 2,-1 3,0" fill="none" stroke="#5F917F" stroke-width="0.6" stroke-linecap="round"/>
                    <path id="River" d="M38,25 C36,31 43,33 41,39 C39,45 47,46 50,50.4" fill="none" stroke="#8FB9A8" stroke-width="1.5"/>
                    <g id="Mountains">{Mountain(34, 24.6, 5)}{Mountain(42.4, 26, 5.6)}{Mountain(38, 29.2, 4.4)}</g>
                    <g id="Palms">{Palm(29.4, 60.4)}{Palm(35, 57)}{Palm(47, 38.4)}</g>
                    <path id="Path" d="M14.6,62 C14,50 20,48.6 27,47 S35,38 26.4,33.6" fill="none" stroke="#7B3E22" stroke-width="1" stroke-dasharray="2.2 1.7"/>
                    <path id="X" d="M19.4,27.6 L25,33.2 M25,27.6 L19.4,33.2" fill="none" stroke="#C32F2B" stroke-width="1.7" stroke-linecap="round"/>
                    <g id="Compass"><circle cx="45" cy="14.4" r="3" fill="none" stroke="#7B3E22" stroke-width="0.4"/><path d="M45,9.8 L45.9,13.5 L49.6,14.4 L45.9,15.3 L45,19 L44.1,15.3 L40.4,14.4 L44.1,13.5Z" fill="#7B3E22"/></g>
                    </g>
                    """)),
            ],
            ("Map",
            [
                new Effect(BuiltInRecipes.RoughEdge, ("Amount", Effect.Mm(1)), ("Size", Effect.Mm(6)), ("Rim", Effect.Mm(0.7)), ("Rim colour", Effect.Rgb("#FFF6DF")), ("Per card", Effect.YesNo(false))),
                new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(1.8)), ("Size", Effect.Mm(1.8)), ("Opacity", Effect.Number(60))),
            ]));
    }

    /// <summary>Islands from the air, and the way there.</summary>
    public static Illustration Flight() => new(
        [
            .. Ground("#2E9DB3", "Sea"),
            .. Svg("""
                <g id="Shallows" fill="#5CBEC6"><path d="M-6,45 C6,42 20,47 23,56 C26,66 16,72 4,70.6 L-6,71Z"/><path d="M38,0 C46,-5 62,-4 69,2 V32 C60,36.6 46,34 39.4,26 C33.6,19 32,5 38,0Z"/><path d="M50,55 C55,51.4 63,52.6 64,58 C65,64 58,67.4 52.4,65.4 C47,63.4 46,58 50,55Z"/><path d="M7,10 C11,6.4 18,7.4 18.6,12 C19.2,16.6 13,19 9,17.4 C5,15.8 4,12.6 7,10Z"/></g>
                <g id="Beaches" fill="#F6DFA4"><path d="M-6,48 C5,45 17,49 20,56.6 C22.6,64 14,69 4,67.6 L-6,68Z"/><path d="M41,3 C48,-3 60,-2 69,4 V29 C60,33 48,31.4 42,24.4 C37,18.4 36,7.4 41,3Z"/><path d="M52,57 C56,54 61.4,55 62,58.6 C62.6,62.8 57.4,65 53.4,63.6 C49.6,62.2 49,59.2 52,57Z"/><path d="M8.4,11.4 C11.4,9 16,9.6 16.4,12.6 C16.8,15.6 12.6,17 9.8,16 C7.2,15 6.4,13 8.4,11.4Z"/></g>
                <g id="Woods" fill="#6FAE5C"><path d="M-6,51 C4,48.4 14,51.4 16.6,57 C18.8,62.6 12,66 3,64.8 L-6,65Z"/><path d="M44.6,6 C50,0.6 60,1.6 69,7 V25.6 C60,29.4 50.4,28 45.4,22 C41,16.6 40.4,10 44.6,6Z"/><path d="M53.6,58.4 C56.4,56.4 59.8,57 60.2,59.4 C60.6,61.8 57,63 54.4,62.2 C52,61.4 51.6,59.8 53.6,58.4Z"/></g>
                <g id="Dark woods" fill="#4F8F4A"><path d="M-6,55 C0,52.6 5,55 5.4,58.4 C5.8,62 0,62.6 -6,62Z"/><path d="M57,3.4 C62,3.6 66,6 69,9 V16 C63,16.4 56,14.6 54.6,10 C54,7 55,3.6 57,3.4Z"/></g>
                <path id="Route" d="M12,56.4 C28,55 40,50.4 40,37 C40,31 36,26.6 30.6,26.6 C25.2,26.6 21.4,30.4 21.4,35 C21.4,39.8 25.2,43 30.6,43 C42,43 49,34 50.4,19.6" fill="none" stroke="#FFFFFF" stroke-width="1.3"/>
                <path id="X" d="M47.4,11.4 L55,19 M55,11.4 L47.4,19" fill="none" stroke="#D8342B" stroke-width="2.6" stroke-linecap="round"/>
                """),
            .. Group("Plane", Svg("""
                <g transform="translate(13.4 56) rotate(78) scale(1.45)">
                <path id="Wings" d="M-0.9,-1.4 L-7.6,1.6 V3 L-0.8,1.8 H0.8 L7.6,3 V1.6 L0.9,-1.4Z" fill="#E0503C"/>
                <path id="Tail" d="M-0.4,4.4 L-2.6,5.9 V6.9 L0,6.4 L2.6,6.9 V5.9 L0.4,4.4Z" fill="#E0503C"/>
                <path id="Body" d="M0,-5.6 C0.9,-5 1.1,-3.6 1.1,-2.2 L0.9,2.6 L0.4,6.4 H-0.4 L-0.9,2.6 L-1.1,-2.2 C-1.1,-3.6 -0.9,-5 0,-5.6Z" fill="#FFF7E6"/>
                <path id="Glass" d="M-0.7,-3 C-0.3,-3.6 0.3,-3.6 0.7,-3 L0.6,-1.8 H-0.6Z" fill="#23435C"/>
                <path id="Propeller" d="M-1.7,-5.5 H1.7" fill="none" stroke="#23435C" stroke-width="0.4" stroke-linecap="round"/>
                </g>
                """)),
        ],
        ("Route", [new Effect(BuiltInRecipes.Dashes, ("Dash", Effect.Mm(2.9)), ("Gap", Effect.Mm(2.5)), ("Width", Effect.Mm(1.2)), ("Inset", Effect.Mm(0)), ("Colour", Effect.Rgb("#FFFFFF")), ("Show layer", Effect.YesNo(false)))]),
        ("Plane", [new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(3.6)), ("Size", Effect.Mm(0.9)), ("Opacity", Effect.Number(35)), ("Colour", Effect.Rgb("#0E3A4A")))]));
}
