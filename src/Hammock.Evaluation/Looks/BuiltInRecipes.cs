using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Looks;

/// <summary>A recipe that comes with Hammock: a key for its name in the user's language, and the recipe.</summary>
public sealed record BuiltInRecipe(string Key, LookRecipe Recipe);

/// <summary>
/// The classic effects, built from the catalogue's nodes as groups anyone can open and change (decision A, ADR 0045).
/// They are code, as the catalogue is; their names are keys the app shows in the user's language.
/// </summary>
public static class BuiltInRecipes
{
    public const string DropShadow = "drop-shadow";

    public static IReadOnlyList<BuiltInRecipe> All { get; } = [new(DropShadow, MakeDropShadow())];

    /// <summary>
    /// A soft shadow behind the layer: its coverage, moved down and right, blurred and filled with a colour, with the
    /// layer drawn over it. Every setting sits on a node to change.
    /// </summary>
    private static LookRecipe MakeDropShadow()
    {
        var input = Node(LookGraph.GroupInputKind, -320, 0);
        var alpha = Node("picture.alpha", -140, 120);
        var offset = Node("picture.offset", 40, 120, ("X", new LengthSetting(Length.Millimetre(0.4m))), ("Y", new LengthSetting(Length.Millimetre(0.6m))));
        var blur = Node("picture.blur", 220, 120, ("Radius", new LengthSetting(Length.Millimetre(0.8m))));
        var fill = Node("picture.fill", 400, 120, ("Colour", new ColourSetting(RgbColour.Black)), ("Opacity", new NumberSetting(60)));
        var blend = Node("picture.blend", 600, 0);
        var output = Node(LookGraph.GroupOutputKind, 800, 0);
        var graph = new LookGraph(
            [input, alpha, offset, blur, fill, blend, output],
            [
                new LookLink(input.Id, "Picture", alpha.Id, "Picture"),
                new LookLink(alpha.Id, "Picture", offset.Id, "Picture"),
                new LookLink(offset.Id, "Picture", blur.Id, "Picture"),
                new LookLink(blur.Id, "Picture", fill.Id, "Picture"),
                new LookLink(fill.Id, "Picture", blend.Id, "Below"),
                new LookLink(input.Id, "Picture", blend.Id, "Above"),
                new LookLink(blend.Id, "Picture", output.Id, "Picture"),
            ])
        {
            Ports = [new GroupPort("Picture", PortType.Picture, PortDirection.Input), new GroupPort("Picture", PortType.Picture, PortDirection.Output)],
        };
        return new LookRecipe(DropShadow, graph);
    }

    private static LookNode Node(string kind, decimal x, decimal y, params (string Name, LookValue Value)[] settings) =>
        new(NodeId.New(), kind, new PanelPoint(x, y), [.. settings.Select(s => new NodeSetting(s.Name, s.Value))]);
}
