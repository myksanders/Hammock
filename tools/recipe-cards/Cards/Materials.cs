using System.Text;
using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using static Hammock.RecipeCards.Draw;

namespace Hammock.RecipeCards.Cards;

/// <summary>The cards of the effects that make a material of a layer.</summary>
internal static class Materials
{
    /// <summary>A stag beetle, whose shell shines in every colour.</summary>
    public static Illustration Beetle()
    {
        const string half = """
            <path id="Wing" d="M31,30.2 L31,62 C22.5,61 17.4,52.5 17.4,43.5 C17.4,36.5 20.5,31.6 31,30.2Z"/>
            <path id="Jaw" d="M30.6,12.6 C27.6,13.2 25.4,12 24,9.6 C22.2,6.4 23.2,2.6 26.6,0.6 C25.5,3.4 26,5.4 27.4,6.6 C28.6,6.2 29.4,5.2 29.7,3.8 C31,6.6 30.6,8.6 29.2,9.6 C29.6,10.4 30.2,10.8 31,11Z"/>
            <path id="Feeler" d="M27.4,14.4 L21.6,12.4 L16.6,7.4 L14,7.8" fill="none" stroke="#5CC9C5" stroke-width="1.1" stroke-linejoin="round" stroke-linecap="round"/>
            <path id="Front leg" d="M23.4,25.4 L15.4,21.2 L13,12.6 L10.4,10.6" fill="none" stroke="#5CC9C5" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round"/>
            <path id="Middle leg" d="M19,40 L10.6,38.4 L5.2,45.4 L3.4,45" fill="none" stroke="#5CC9C5" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round"/>
            <path id="Back leg" d="M20.4,53 L12.6,57.4 L11,66.8 L8.6,68.8" fill="none" stroke="#5CC9C5" stroke-width="1.8" stroke-linejoin="round" stroke-linecap="round"/>
            """;
        return new Illustration(
            [
                .. Ground("#171A2B"),
                .. Group("Beetle", Svg($"""
                    <g fill="#5CC9C5" transform="translate(31.5 37.5) scale(0.93) translate(-31.5 -34.6)">{Mirrored(half)}
                    <path id="Head" d="M31.5,10.8 C35.6,10.8 38,12.6 38,15.4 C38,17.4 36.4,19 34.4,19.4 L28.6,19.4 C26.6,19 25,17.4 25,15.4 C25,12.6 27.4,10.8 31.5,10.8Z"/>
                    <path id="Collar" d="M31.5,20.2 C38.6,20.2 43.6,21.4 43.6,24.6 C43.6,27 41.6,28.8 39.4,29.4 C36.6,28.6 34,28.6 31.5,29.8 C29,28.6 26.4,28.6 23.6,29.4 C21.4,28.8 19.4,27 19.4,24.6 C19.4,21.4 24.4,20.2 31.5,20.2Z"/>
                    </g>
                    """)),
            ],
            ("Beetle",
            [
                new Effect(BuiltInRecipes.FauxFoil, ("Colours", Effect.Text("rainbow")), ("Relief", Effect.Mm(4.5)), ("Soften", Effect.Mm(0.6))),
                new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(1.4)), ("Size", Effect.Mm(1.6))),
            ]));
    }

    /// <summary>A shout in a comic.</summary>
    public static Illustration Burst()
    {
        // Fourteen points of uneven length, wider than high.
        double[] tips = [28, 25, 28, 27, 25, 28, 25, 28, 25, 27, 26, 28, 25, 26];
        var points = tips.SelectMany((tip, i) =>
        {
            var angle = -96 + (i * 360.0 / tips.Length);
            return new[] { (angle, tip), (angle + (180.0 / tips.Length), 16.6 + (i % 3)) };
        });
        var burst = Around(31.5, 38, points);
        return new Illustration(
            [
                .. Ground("url(#sun)", definitions: """<defs><radialGradient id="sun" gradientUnits="userSpaceOnUse" cx="31.5" cy="38" r="52"><stop offset="0.3" stop-color="#F77F12"/><stop offset="1" stop-color="#FFC95C"/></radialGradient></defs>"""),
                .. Svg($"""
                    <defs><linearGradient id="heat" x1="0" y1="0.12" x2="0" y2="0.95"><stop offset="0" stop-color="#FF7A55"/><stop offset="0.45" stop-color="#EC4030"/><stop offset="1" stop-color="#C81E2C"/></linearGradient></defs>
                    <path id="Burst edge" d="{burst}" fill="none" stroke="#171A2B" stroke-width="2.4" stroke-linejoin="miter" stroke-miterlimit="10"/>
                    <path id="Burst" d="{burst}" fill="url(#heat)"/>
                    """),
                .. Group("Shout",
                    Words("POW!", 6.9, 27.02, 50, 60, "#171A2B", italic: true, turn: -4, name: "Shout shadow"),
                    Words("POW!", 6, 25.72, 50, 60, "#FFF8E7", italic: true, turn: -4)),
            ],
            ("Background", [new Effect(BuiltInRecipes.Halftone, ("Ink", Effect.Rgb("#FFE45C")), ("Size", Effect.Mm(2)), ("Angle", Effect.Number(20)))]),
            ("Burst", [new Effect(BuiltInRecipes.Halftone, ("Ink", Effect.Rgb("#8E0F22")), ("Size", Effect.Mm(1.5)), ("Angle", Effect.Number(45)))]));
    }

    /// <summary>A rubber stamp's print on old paper.</summary>
    public static Illustration Stamp()
    {
        const string ink = "#B3352B";
        const string wax = "#FFFFFF"; // vanishes when the stamp is multiplied over the paper
        return new Illustration(
            [
                .. Ground("#E9DDBF", "Paper"),
                .. Group("Stamp", Svg($"""
                    <g transform="rotate(-12 31.5 37)">
                    <circle id="Outer ring" cx="31.5" cy="37" r="23.5" fill="none" stroke="{ink}" stroke-width="2"/>
                    <circle id="Inner ring" cx="31.5" cy="37" r="20.6" fill="none" stroke="{ink}" stroke-width="0.7"/>
                    <path id="Stars" fill="{ink}" d="{Star(31.5, 21.4, 1.9)} {Star(25.6, 22.9, 1.3)} {Star(37.4, 22.9, 1.3)}"/>
                    <rect id="Band" x="4.5" y="30.4" width="54" height="13.2" fill="{ink}"/>
                    <path id="Band lines" fill="none" stroke="{wax}" stroke-width="0.5" d="M5.6,31.5 H57.4 M5.6,42.5 H57.4"/>
                    </g>
                    """),
                    Turned("NIGHT MAIL", 24.6, 10.5, ink, 700),
                    Turned("EXPRESS", 31, 33, wax, 800),
                    Turned("No. 27", 45.4, 14, ink, 700)) .Select(l => l with { Blend = LayerBlend.Multiply }),
            ],
            ("Paper", [new Effect(BuiltInRecipes.Letterpress, ("Paper grain", Effect.Number(35)))]),
            ("Stamp", [new Effect(BuiltInRecipes.WornInk, ("Roughness", Effect.Mm(0.12)), ("Wear", Effect.Number(30)), ("Seed", Effect.Number(2)))]));

        // A line of text centred in the stamp, its top at the given height before turning.
        static Layer[] Turned(string text, double top, double size, string colour, int weight)
        {
            var (sin, cos) = Math.SinCos(-12 * Math.PI / 180);
            var (dx, dy) = (-23.0, top - 37);
            return Words(text, 31.5 + (dx * cos) - (dy * sin), 37 + (dx * sin) + (dy * cos), 46, size, colour, weight: weight, turn: -12);
        }

        static string Star(double x, double y, double size) =>
            Around(x, y, Enumerable.Range(0, 10).Select(i => (-90 + (i * 36.0), i % 2 == 0 ? size : size * 0.42)));
    }

    /// <summary>A fern printed into thick paper.</summary>
    public static Illustration Fern()
    {
        // Leaflets either side of a stem that leans a little, longest a third of the way up.
        var d = new StringBuilder();
        static (double X, double Y) Stem(double t) => (30.5 + (5 * t * t) - (3 * Math.Sin(t * Math.PI)), 70 - (61 * t));
        const int pairs = 13;
        for (var i = 0; i < pairs; i++)
        {
            var t = 0.12 + (0.82 * i / (pairs - 1));
            var (x, y) = Stem(t);
            var (x2, y2) = Stem(t + 0.02);
            var up = Math.Atan2(y2 - y, x2 - x);
            var length = 25.5 * Math.Pow(1.04 - t, 0.85) * Math.Min(1, 0.55 + (t * 2.2));
            foreach (var side in new[] { -1, 1 })
            {
                d.Append(Leaflet(x, y, up + (side * (1.3 - (0.35 * t))), side, length, 1 + (length * 0.05))).Append(' ');
            }
        }

        var (tipX, tipY) = Stem(0.975);
        d.Append(Leaflet(tipX, tipY + 1.2, -1.45, 1, 5, 0.9));
        var stem = "M" + string.Join(" L", Enumerable.Range(0, 25).Select(i => Stem((i / 24.0) - 0.02)).Select(p => P(p.X, p.Y)));
        return new Illustration(
            [
                .. Ground("#E4DAC5", "Paper"),
                .. Group("Fern", Svg($"""
                    <path id="Stem" d="{stem}" fill="none" stroke="#38715B" stroke-width="1" stroke-linecap="round"/>
                    <path id="Leaflets" d="{d}" fill="#38715B"/>
                    """)),
            ],
            ("Paper", [new Effect(BuiltInRecipes.Letterpress, ("Paper grain", Effect.Number(45)))]),
            ("Fern", [new Effect(BuiltInRecipes.Letterpress, ("Depth", Effect.Mm(0.6)))]));

        // A leaflet that droops: full near the stem, drawn out to a point that bends down.
        static string Leaflet(double x, double y, double angle, int side, double length, double width)
        {
            string At(double along, double across)
            {
                var bend = -side * 0.1 * along * along / Math.Max(length, 1);
                var (sin, cos) = Math.SinCos(angle);
                return P(x + (along * cos) + ((across - bend) * sin), y + (along * sin) - ((across - bend) * cos));
            }

            return $"M{At(0, 0)} C{At(length * 0.12, width)} {At(length * 0.5, width * 0.95)} {At(length, 0)} C{At(length * 0.55, -width * 0.75)} {At(length * 0.15, -width)} {At(0, 0)}Z";
        }
    }

    /// <summary>Two gears that turn each other.</summary>
    public static Illustration Gear()
    {
        static string Teeth(double x, double y, int count, double root, double tip, double from)
        {
            var step = 360.0 / count;
            return Around(x, y, Enumerable.Range(0, count).SelectMany(i =>
            {
                var a = from + (i * step);
                return new[] { (a - (step * 0.31), root), (a - (step * 0.2), tip), (a + (step * 0.2), tip), (a + (step * 0.31), root) };
            }));
        }

        var holes = string.Join(" ", Enumerable.Range(0, 6).Select(i => (18 + (i * 60)) * Math.PI / 180).Select(a => Circle(28 + (12.4 * Math.Cos(a)), 35 + (12.4 * Math.Sin(a)), 3.5)));
        return new Illustration(
            [
                .. Ground("#8E3A2C"),
                .. Svg($"""
                    <path id="Small gear" fill="#D9A441" fill-rule="evenodd" d="{Teeth(58.6, 66.2, 10, 10.4, 14.4, 5)} {Circle(58.6, 66.2, 3.4)}"/>
                    <path id="Gear" fill="#A9B4BF" fill-rule="evenodd" d="{Teeth(28, 35, 14, 20.6, 25.4, 12.9)} {Circle(28, 35, 4.6)} {holes}"/>
                    """),
            ],
            ("Small gear",
            [
                new Effect(BuiltInRecipes.BrushedMetal, ("Colour", Effect.Rgb("#D2A24A")), ("Brushing", Effect.Text("round"))),
                new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(1.2)), ("Size", Effect.Mm(1.4))),
            ]),
            ("Gear",
            [
                new Effect(BuiltInRecipes.BrushedMetal, ("Brushing", Effect.Text("round"))),
                new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(1.2)), ("Size", Effect.Mm(1.4))),
            ]));
    }

    /// <summary>A small boat with the wind in its sails.</summary>
    public static Illustration Sail() => new(
        [
            .. Ground("#7FC0C3", "Sky"),
            .. Svg("""
                <circle id="Sun" cx="51" cy="13" r="6" fill="#F6E3A1"/>
                <rect id="Mast" x="32.4" y="6" width="1.1" height="50" fill="#5A2E22"/>
                """),
            .. Group("Sails", Svg("""
                <clipPath id="cut"><path d="M34.6,8.4 C44,20 51.5,33.5 54.6,48.6 C47.6,50.6 41,50.8 34.6,50Z"/></clipPath>
                <path id="Mainsail" d="M34.6,8.4 C44,20 51.5,33.5 54.6,48.6 C47.6,50.6 41,50.8 34.6,50Z" fill="#F3E6C6"/>
                <path id="Stripe" clip-path="url(#cut)" d="M34,34.2 C40.6,34.6 47,33.8 56,31 L58,37 C49,40 41,40.8 34,40.4Z" fill="#D9573C"/>
                <path id="Jib" d="M31.2,13.4 C26.8,27 19.6,39.4 10,49.2 C17.4,50.8 24.4,50.6 31.2,49Z" fill="#F3E6C6"/>
                """)),
            .. Svg("""
                <path id="Hull" d="M7.4,55 C22,57.4 42,57.4 57.2,54 C55.2,60.4 51.6,65 46.8,68 L17,68 C12,65 9,60.6 7.4,55Z" fill="#8A4A2F"/>
                <path id="Rail" d="M7.4,55 C22,57.4 42,57.4 57.2,54 L56.4,56.6 C42,59.6 22,59.6 8.3,57.4Z" fill="#5A2E22"/>
                <path id="Sea" d="M-3,64.6 C1,61.8 6,61.8 10.5,64.4 S20,67 24.5,64.4 S34,61.8 38.5,64.4 S48,67 52.5,64.4 S62,61.8 66,64.4 V91 H-3Z" fill="#2D7F8A"/>
                <path id="Wave" d="M-3,69.6 C1,66.8 6,66.8 10.5,69.4 S20,72 24.5,69.4 S34,66.8 38.5,69.4 S48,72 52.5,69.4 S62,66.8 66,69.4 V91 H-3Z" fill="#25707B"/>
                """),
        ],
        ("Sails", [new Effect(BuiltInRecipes.Cloth)]));
}
