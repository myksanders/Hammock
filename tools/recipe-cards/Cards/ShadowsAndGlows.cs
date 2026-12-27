using Hammock.Evaluation.Looks;
using Hammock.Model.Templates;
using static Hammock.RecipeCards.Draw;

namespace Hammock.RecipeCards.Cards;

/// <summary>The cards of the shadows and the glows.</summary>
internal static class ShadowsAndGlows
{
    /// <summary>A kite so high above a field that its shadow lies far off.</summary>
    public static Illustration Kite() => new(
        [
            .. Ground("#8DB35F", "Field"),
            .. Svg("""
                <path id="Wheat" d="M-5,-5 H22 L6,30 L-5,34Z" fill="#E3C567"/>
                <path id="Meadow" d="M22,-5 H68 V22 L6,30Z" fill="#7BA653"/>
                <path id="Ploughed" d="M36,26.2 L68,22 V60 L50,63Z" fill="#B98A54"/>
                <path id="Rye" d="M-5,64 L14,60 L22,93 H-5Z" fill="#D6BE62"/>
                <path id="Furrows" d="M41,30 L54,61 M46,29.4 L59,60.2 M51,28.8 L64,59.4 M56,28 L68,56 M61,27.4 L68,44" fill="none" stroke="#A57A47" stroke-width="0.7"/>
                <path id="Rows" d="M18,-5 L1,31 M13,-5 L-3,30 M8,-5 L-5,22 M3,-5 L-5,12" fill="none" stroke="#D2B255" stroke-width="0.7"/>
                <path id="Path" d="M-5,46 C12,40 30,50 40,66 S58,86 68,84" fill="none" stroke="#EBDDB4" stroke-width="1.8"/>
                <g id="Trees" fill="#4F7D3C"><circle cx="58" cy="6" r="3"/><circle cx="62.4" cy="9.4" r="2.4"/><circle cx="56.8" cy="11" r="1.9"/><circle cx="8" cy="74" r="2.6"/><circle cx="12.4" cy="71.6" r="1.9"/></g>
                """),
            .. Group("Kite", Svg("""
                <path id="String" d="M24.6,20.4 C16,42 8,60 -6,82" fill="none" stroke="#FFF8E7" stroke-width="0.35"/>
                <path id="Tail" d="M29,48.6 C31,54 24,57 26,62 S34,66 32,71" fill="none" stroke="#FFF8E7" stroke-width="0.6"/>
                <path id="Bows" fill="#D9482B" d="M28.2,54.4 L24.4,53 L25,56.8 L28.2,54.4 L31.8,53.4 L31,57Z M26.4,62.2 L23,60.4 L23,64.4 L26.4,62.2 L30,61.6 L29,65.2Z"/>
                <path id="Red" d="M22.6,5 L24.6,20.4 L8,23.4Z M24.6,20.4 L41.4,17.4 L29,48.6Z" fill="#D9482B"/>
                <path id="Cream" d="M22.6,5 L41.4,17.4 L24.6,20.4Z M24.6,20.4 L29,48.6 L8,23.4Z" fill="#FFF3D6"/>
                <path id="Spars" d="M22.6,5 L29,48.6 M8,23.4 L41.4,17.4" fill="none" stroke="#7A2A1C" stroke-width="0.6"/>
                """)),
        ],
        ("Kite", [new Effect(BuiltInRecipes.DropShadow, ("Distance", Effect.Mm(12)), ("Size", Effect.Mm(2)), ("Opacity", Effect.Number(48)), ("Colour", Effect.Rgb("#1C2A1A")))]));

    /// <summary>A keyhole cut through a thick door, with the night behind it.</summary>
    public static Illustration Keyhole()
    {
        const string hole = "M25.2,38.6 A12,12 0 1 1 37.8,38.6 L42.4,61 C42.6,62.4 41.8,63 40.6,63 H22.4 C21.2,63 20.4,62.4 20.6,61Z";
        return new Illustration(
            [
                .. Ground("#1F6166", "Door"),
                .. Svg("""
                    <path id="Boards" d="M6,-5 V93 M57,-5 V93" fill="none" stroke="#174B50" stroke-width="0.9"/>
                    <path id="Grain" d="M1,-5 C2.4,20 -0.4,50 2,93 M60.6,-5 C59.4,30 62.4,60 60.4,93" fill="none" stroke="#1A5458" stroke-width="0.6"/>
                    <path id="Plate" d="M31.5,6 C44,6 51.5,15 51.5,28 V60 C51.5,67 47,70.4 40,70.4 H23 C16,70.4 11.5,67 11.5,60 V28 C11.5,15 19,6 31.5,6Z" fill="#D9A441"/>
                    <g id="Screws"><circle cx="31.5" cy="11.6" r="1.7" fill="#A8772A"/><circle cx="17" cy="64.4" r="1.7" fill="#A8772A"/><circle cx="46" cy="64.4" r="1.7" fill="#A8772A"/></g>
                    """),
                .. Group("Keyhole", Svg($"""
                    <clipPath id="hole"><path d="{hole}"/></clipPath>
                    <g id="View" clip-path="url(#hole)">
                    <rect id="Night" x="17" y="14" width="29" height="51" fill="#4E68B4"/>
                    <circle id="Moon" cx="35.6" cy="25" r="4.4" fill="#FFF0B8"/>
                    <g id="Stars" fill="#FFF0B8"><circle cx="25" cy="24" r="0.6"/><circle cx="28.6" cy="30.6" r="0.5"/><circle cx="39.4" cy="33.4" r="0.5"/><circle cx="32.6" cy="37.4" r="0.6"/><circle cx="27" cy="42" r="0.5"/></g>
                    <path id="Far hill" d="M15,54 C24,46 34,46 48,53 V66 H15Z" fill="#384C8E"/>
                    <path id="House" d="M27.6,50.6 L31.4,46.8 L35.2,50.6 V56 H27.6Z" fill="#1D2752"/>
                    <rect id="Window" x="30.2" y="51" width="2.4" height="2.6" fill="#FFCB57"/>
                    <path id="Near hill" d="M15,58 C26,52.6 38,54 48,60 V66 H15Z" fill="#1D2752"/>
                    </g>
                    """)),
            ],
            ("Keyhole", [new Effect(BuiltInRecipes.InnerShadow, ("Distance", Effect.Mm(3)), ("Size", Effect.Mm(3)), ("Opacity", Effect.Number(90)), ("Colour", Effect.Rgb("#0A0E1E")))]));
    }

    /// <summary>A lantern that lights the night around it.</summary>
    public static Illustration Lantern() => new(
        [
            .. Ground("#1B2340", "Night"),
            .. Svg("""
                <g id="Stars" fill="#7E88B4"><circle cx="8" cy="14" r="0.5"/><circle cx="54" cy="22" r="0.6"/><circle cx="14" cy="34" r="0.4"/><circle cx="57" cy="46" r="0.5"/><circle cx="6" cy="56" r="0.5"/><circle cx="50" cy="66" r="0.4"/><circle cx="46" cy="10" r="0.4"/></g>
                <path id="Branch" d="M-5,2 C14,8 30,3.6 46,8.4 C54,10.8 60,9 68,6 V-0.4 C58,4 50,2.4 40,0.6 C26,-1.6 8,1 -5,-4Z" fill="#0E1326"/>
                <path id="Handle" d="M31.5,5.4 V10 M22.6,22.6 C21,8.4 42,8.4 40.4,22.6" fill="none" stroke="#0E1326" stroke-width="1.2" stroke-linecap="round"/>
                <path id="Glass" d="M21.4,27.4 H41.6 L44.4,56.6 H18.6Z" fill="#FFC24A"/>
                """),
            .. Svg("""
                <path id="Flame" d="M31.5,34.6 C35.6,40.6 37.4,44 36.6,48 C36,51.4 33.8,53 31.5,53 C29.2,53 27,51.4 26.4,48 C25.6,44 27.4,40.6 31.5,34.6Z" fill="#FFF4CF"/>
                <path id="Bars" d="M27.6,27 L26.4,57 M35.4,27 L36.6,57" fill="none" stroke="#2C2A3E" stroke-width="0.8"/>
                <path id="Frame" d="M21.4,27.4 L18.6,56.6 M41.6,27.4 L44.4,56.6" fill="none" stroke="#2C2A3E" stroke-width="1.5"/>
                <path id="Roof" d="M31.5,17.6 C36,18.4 40.6,21.4 44.4,26.4 V28.2 H18.6 V26.4 C22.4,21.4 27,18.4 31.5,17.6Z" fill="#2C2A3E"/>
                <path id="Foot" d="M16.6,56 H46.4 V59 L43.6,62.6 H19.4 L16.6,59Z" fill="#2C2A3E"/>
                <path id="Moth" d="M52,36.4 C49.6,33 47,33.6 47.6,36.2 C48,38 50,38.2 52,36.8 C54,38.2 56,38 56.4,36.2 C57,33.6 54.4,33 52,36.4Z" fill="#F4DFA6"/>
                <path id="Little moth" d="M10.6,45 C9,42.8 7.2,43.2 7.6,45 C7.9,46.2 9.2,46.3 10.6,45.4 C12,46.3 13.3,46.2 13.6,45 C14,43.2 12.2,42.8 10.6,45Z" fill="#CDBB8D"/>
                """),
        ],
        ("Glass", [new Effect(BuiltInRecipes.OuterGlow, ("Colour", Effect.Rgb("#FFAE34")), ("Size", Effect.Mm(26)), ("Spread", Effect.Number(18)), ("Opacity", Effect.Number(100)))]));

    private static readonly string[] Crystals = ["Leaning crystal", "Right crystal", "Great crystal", "Small crystal", "Low crystal"];

    /// <summary>Crystals with a light in them, in a cave.</summary>
    public static Illustration Crystal()
    {
        // A crystal: its foot's middle, how wide and how tall it is, and how far it leans.
        static string Shard(string name, double x, double y, double width, double height, double lean, string dark, string mid, string light)
        {
            var (w, tip) = (width / 2, width * 0.85);
            return $"""
                <g id="{name}" transform="rotate({N(lean)} {N(x)} {N(y)})">
                <path id="Left side" d="M{P(x - w, y)} L{P(x - w, y - height + tip)} L{P(x - (w * 0.1), y - height)} L{P(x - (w * 0.35), y - height + (tip * 1.25))} L{P(x - (w * 0.35), y)}Z" fill="{mid}"/>
                <path id="Front" d="M{P(x - (w * 0.35), y)} L{P(x - (w * 0.35), y - height + (tip * 1.25))} L{P(x - (w * 0.1), y - height)} L{P(x + (w * 0.5), y - height + (tip * 1.2))} L{P(x + (w * 0.5), y)}Z" fill="{light}"/>
                <path id="Right side" d="M{P(x + (w * 0.5), y)} L{P(x + (w * 0.5), y - height + (tip * 1.2))} L{P(x - (w * 0.1), y - height)} L{P(x + w, y - height + tip)} L{P(x + w, y)}Z" fill="{dark}"/>
                </g>
                """;
        }

        Effect[] lit = [new Effect(BuiltInRecipes.InnerGlow, ("Colour", Effect.Rgb("#D8F6FF")), ("Size", Effect.Mm(3.4)), ("Choke", Effect.Number(8)), ("Opacity", Effect.Number(90)))];
        return new Illustration(
            [
                .. Ground("#1D1633", "Cave"),
                .. Svg("""
                    <path id="Back rocks" d="M-5,-5 H68 V12 L60,24 L54,9 L47,18 L40,4 L30,10 L22,3 L15,20 L8,8 L2,26 L-5,18Z M-5,93 V52 L4,46 L12,56 L24,50 L40,54 L52,46 L60,54 L68,48 V93Z" fill="#2A2047"/>
                    """),
                .. Svg(Shard("Leaning crystal", 17, 64, 9.6, 33, -24, "#4A3A9E", "#6C5BC8", "#8F80E4")),
                .. Svg(Shard("Right crystal", 46.4, 64, 10.4, 37, 21, "#3D4FA8", "#5673CE", "#7FA0EA")),
                .. Svg(Shard("Great crystal", 31.4, 67, 15.6, 60, -2, "#4F3AA6", "#7A5FD6", "#A38CF2")),
                .. Svg(Shard("Small crystal", 23.4, 68, 7, 21, -10, "#3D4FA8", "#5C7BD6", "#8DB0F2")),
                .. Svg(Shard("Low crystal", 40.4, 68.4, 7.4, 19, 12, "#4A3A9E", "#7462CF", "#9C8CEB")),
                .. Svg("""
                    <path id="Front rocks" d="M-5,93 V66 L6,60 L16,66.6 L27,63.4 L36,67 L48,62.6 L57,67 L68,60 V93Z" fill="#130E24"/>
                    """),
            ],
            [.. Crystals.Select(c => (c, lit))]);
    }
}
