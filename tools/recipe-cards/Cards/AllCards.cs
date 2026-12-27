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
        new(BuiltInRecipes.Foil, Materials.Beetle, "#F4F0E6", ["picture.distance", "picture.light", "colour.gradient-map:3", "picture.blend:3"]) { Frame = (31.5, 37.5, 67), Accent = "#3FA9A5" },
        new(BuiltInRecipes.Halftone, Materials.Burst, "#171A2B", ["colour.invert", "picture.pattern", "picture.blend"]) { Frame = (31.5, 38, 60) },
        new(BuiltInRecipes.WornInk, Materials.Stamp, "#8C2A22", ["picture.warp", "picture.blend", "colour.threshold", "picture.mask"]) { Accent = "#B3352B", Finished = "Paper" },
        new(BuiltInRecipes.Letterpress, Materials.Fern, "#2C5B49", ["picture.noise", "picture.blur", "picture.height-to-normal:2", "picture.blend:4"]) { Frame = (31.5, 39, 65), Accent = "#2C5B49", Finished = "Paper" },
        new(BuiltInRecipes.BrushedMetal, Materials.Gear, "#F4F0E6", ["picture.noise", "picture.streak-blur:2", "picture.blend:2", "picture.blend:4"]) { Frame = (31, 38, 60), Accent = "#8E3A2C" },
        new(BuiltInRecipes.Cloth, Materials.Sail, "#F4F0E6", ["picture.pattern", "picture.height-to-normal", "picture.noise", "picture.blend:5"]) { Frame = (32, 37, 66), Accent = "#2D7F8A" },
    ];
}
