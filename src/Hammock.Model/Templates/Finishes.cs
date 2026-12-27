using Hammock.Model.Units;

namespace Hammock.Model.Templates;

/// <summary>
/// What a layer's Finish row turns on (ADR 0062): a finish everywhere the layer covers. They go together, so a layer can be
/// raised foil. A look with something wired into one of its finishes decides that one instead.
/// </summary>
[Flags]
public enum LayerFinish
{
    None = 0,

    /// <summary>Metal instead of paper, tinted by the ink over it.</summary>
    Foil = 1,

    /// <summary>A clear, shiny varnish.</summary>
    Gloss = 2,

    /// <summary>Standing up from the card, rounded off at its edges.</summary>
    Raised = 4,
}

/// <summary>The metal a project's foil is.</summary>
public enum FoilKind
{
    Silver,
    Gold,

    /// <summary>Silver that breaks light into a rainbow, in a <see cref="FoilPattern"/>.</summary>
    Holographic,

    /// <summary>Metal in <see cref="ProjectFinishes.FoilColour"/>.</summary>
    Coloured,
}

/// <summary>How holographic foil breaks the light up.</summary>
public enum FoilPattern
{
    /// <summary>Wide, smooth rainbows.</summary>
    Plain,

    /// <summary>Fine glitter.</summary>
    Sparkle,

    /// <summary>Beams out from the middle of the card.</summary>
    Rays,

    /// <summary>Large broken facets, as cracked ice.</summary>
    Cracked,
}

/// <summary>
/// The stock every card of the project is finished with (ADR 0062): one foil, as it is one sheet of stock, and how high
/// what is fully raised stands.
/// </summary>
public sealed record ProjectFinishes(FoilKind Foil, RgbColour FoilColour, FoilPattern Pattern, Length Height)
{
    /// <summary>The highest anything can be raised: about what thick card takes from an embossing die, and room to exaggerate for a render.</summary>
    public static Length MaxHeight { get; } = Length.Millimetre(3);

    public static ProjectFinishes Default { get; } =
        new(FoilKind.Silver, RgbColour.FromHex("#C8553D"), FoilPattern.Plain, Length.Millimetre(0.3m));

    public bool IsValid => Enum.IsDefined(Foil) && Enum.IsDefined(Pattern) && Height > Length.Zero && Height <= MaxHeight;
}
