using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.RecipeCards;

/// <summary>A ready-made effect on a layer, with the settings that differ from the ones it comes with.</summary>
internal sealed record Effect(string Key, params (string Port, LookValue Value)[] Settings)
{
    public static LookValue Rgb(string hex) => new ColourSetting(Draw.Colour(hex));

    public static LookValue Mm(double length) => new LengthSetting(Draw.Mm(length));

    public static LookValue Number(double number) => new NumberSetting((decimal)number);

    public static LookValue Text(string text) => new TextSetting(text);

    public static LookValue YesNo(bool value) => new YesNoSetting(value);
}

/// <summary>What a card shows: its layers from the bottom up, and the ready-made effects on some of them, in the order they are applied.</summary>
internal sealed record Illustration(IReadOnlyList<Layer> Layers, params (string Layer, Effect[] Effects)[] Looks);

/// <summary>
/// One card of the deck: the ready-made effect it is about, its illustration (made anew each time, for its layers are used once each), where its
/// name goes, and the steps on its back.
/// </summary>
/// <param name="Steps">
/// The effect's nodes that get a picture, as their kinds, the last one last; ":2" after a kind means the second node of that kind. The first
/// picture, the layer without a look, comes by itself.
/// </param>
internal sealed record RecipeCard(string Key, Func<Illustration> Draw, string NameColour, IReadOnlyList<string> Steps)
{
    /// <summary>The square of the card the steps show: its middle and its side, in millimetres.</summary>
    public (double X, double Y, double Side) Frame { get; init; } = (31.5, 37, 56);

    /// <summary>A layer that has its whole look in every step: the paper something is printed on.</summary>
    public string? Finished { get; init; }

    /// <summary>The colour of the wires on the back.</summary>
    public string Accent { get; init; } = "#D9482B";
}
