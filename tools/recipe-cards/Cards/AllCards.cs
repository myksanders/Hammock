using Hammock.Evaluation.Looks;

namespace Hammock.RecipeCards.Cards;

/// <summary>
/// The deck, in order. A new ready-made effect gets its card here: an illustration whose subject needs the effect, and the steps to show. Add
/// it at the end, for a card's place in the list is its identity.
/// </summary>
internal static class AllCards
{
    public static IReadOnlyList<RecipeCard> List { get; } =
    [
        new(BuiltInRecipes.DropShadow, ShadowsAndGlows.Kite, "#1C2A1A", ["picture.alpha", "picture.blur", "picture.offset", "picture.blend"]) { Frame = (34, 36, 66) },
        new(BuiltInRecipes.InnerShadow, ShadowsAndGlows.Keyhole, "#F4F0E6", ["picture.blur", "picture.offset", "picture.blend"]) { Frame = (31.5, 41, 54), Accent = "#1F6166" },
        new(BuiltInRecipes.OuterGlow, ShadowsAndGlows.Lantern, "#FFD98A", ["picture.alpha", "picture.blur", "picture.fill", "picture.blend"]) { Frame = (31.5, 37, 62), Accent = "#E0912A" },
        new(BuiltInRecipes.InnerGlow, ShadowsAndGlows.Crystal, "#E6DEFF", ["picture.fill", "picture.blend"]) { Frame = (31.5, 38, 64), Accent = "#6C5BC8" },
        new(BuiltInRecipes.Bevel, EdgesAndColours.Chocolate, "#3E170E", ["picture.distance", "picture.height-to-normal", "picture.light", "picture.blend:2"]) { Frame = (31, 35, 54), Accent = "#7B4428" },
        new(BuiltInRecipes.Emboss, EdgesAndColours.Seal, "#A31E2B", ["picture.distance", "picture.height-to-normal", "picture.light", "picture.blend:2"]) { Frame = (31.5, 42, 50), Accent = "#B3232F" },
        new(BuiltInRecipes.ColourAdjust, EdgesAndColours.Chameleon, "#1D2752", ["colour.hue-saturation"]) { Frame = (31.5, 36.5, 66), Accent = "#3FA65A" },
        new(BuiltInRecipes.ColourOverlay, EdgesAndColours.Birds, "#33203F", ["picture.fill", "picture.blend"]) { Frame = (31.5, 36, 66), Accent = "#F4844C" },
        new(BuiltInRecipes.GradientOverlay, EdgesAndColours.Mountains, "#FFD9A8", ["picture.gradient", "picture.blend"]) { Frame = (31.5, 44, 68), Accent = "#B2487E" },
        new(BuiltInRecipes.Outline, EdgesAndColours.Fox, "#FFFFFF", ["picture.alpha", "picture.grow", "picture.fill", "picture.blend"]) { Frame = (31.5, 34.5, 64), Accent = "#F07F34" },
        new(BuiltInRecipes.InnerOutline, EdgesAndColours.Badge, "#F0BE4F", ["picture.shrink", "picture.mask", "picture.blend"]) { Frame = (31.5, 38, 66), Accent = "#27406B" },
        new(BuiltInRecipes.FauxFoil, Materials.Beetle, "#F4F0E6", ["picture.distance", "picture.light", "colour.gradient-map:3", "picture.blend:3"]) { Frame = (31.5, 37.5, 67), Accent = "#3FA9A5" },
        new(BuiltInRecipes.Halftone, Materials.Burst, "#171A2B", ["colour.invert", "picture.pattern", "picture.blend"]) { Frame = (31.5, 38, 60) },
        new(BuiltInRecipes.WornInk, Materials.Stamp, "#8C2A22", ["picture.warp", "picture.blend", "colour.threshold", "picture.mask"]) { Accent = "#B3352B", Finished = "Paper" },
        new(BuiltInRecipes.Letterpress, Materials.Fern, "#2C5B49", ["picture.noise", "picture.blur", "picture.height-to-normal:2", "picture.blend:4"]) { Frame = (31.5, 39, 65), Accent = "#2C5B49", Finished = "Paper" },
        new(BuiltInRecipes.BrushedMetal, Materials.Gear, "#F4F0E6", ["picture.noise", "picture.streak-blur:2", "picture.blend:2", "picture.blend:4"]) { Frame = (31, 38, 60), Accent = "#8E3A2C" },
        new(BuiltInRecipes.Cloth, Materials.Sail, "#F4F0E6", ["picture.pattern", "picture.height-to-normal", "picture.noise", "picture.blend:6"]) { Frame = (32, 37, 66), Accent = "#2D7F8A" },
    ];
}
