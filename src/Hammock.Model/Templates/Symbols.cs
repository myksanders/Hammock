using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>How a symbol sits on a line of text.</summary>
public enum SymbolPlacement
{
    /// <summary>Its bottom on the baseline, as a letter stands.</summary>
    Baseline,

    /// <summary>Its middle on the middle of the lowercase letters (half the x-height), as icons among words usually sit.</summary>
    Centred,
}

/// <summary>What a symbol shows.</summary>
public abstract record SymbolArt;

/// <summary>A picture from the project's assets folder (a path in it, forward slashes).</summary>
public sealed record PictureArt(string Asset) : SymbolArt;

/// <summary>
/// A drawing: layers in the symbol's own box, from (0, 0) to its width and height. Only shapes, groups and pictures, in
/// plain colours (swatches are resolved when the symbol is made), so a symbol looks the same in any template.
/// </summary>
public sealed record DrawnArt(ValueList<Layer> Layers) : SymbolArt;

/// <summary>
/// A named graphic that card text shows where it says <c>{Name}</c> (decision M, ADR 0030). <see cref="Width"/> and
/// <see cref="Height"/> are its natural size, which gives its proportions; in text it is <see cref="Scale"/> times the
/// text's size tall.
/// </summary>
public sealed record Symbol(SymbolId Id, string Name, SymbolArt Art, Length Width, Length Height)
{
    public SymbolPlacement Placement { get; init; } = SymbolPlacement.Baseline;

    /// <summary>Its height in text, as a fraction of the text's size: 1 is as tall as the type size.</summary>
    public double Scale { get; init; } = 1;

    /// <summary>Whether it takes the colour of the text around it, keeping only its shape (and transparency).</summary>
    public bool Tint { get; init; }

    public static Symbol Create(string name, SymbolArt art, Length width, Length height) => new(SymbolId.New(), name, art, width, height);

    /// <summary>
    /// Whether <paramref name="name"/> can name a symbol: written between braces in card data, so it has no braces, no
    /// line breaks and doesn't start or end with a space.
    /// </summary>
    public static bool IsValidName(string name) =>
        !string.IsNullOrWhiteSpace(name) && name == name.Trim() && name.IndexOfAny(['{', '}', '\n', '\r']) < 0;
}
