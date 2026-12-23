using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Looks;

/// <summary>
/// A layer's look for one card, worked out from its graph (ADR 0044): what to do to the layer's picture, as a tree of
/// operations in physical units. Rendering turns it into pixels at whatever resolution it draws. Records compare by
/// value, so two cards with the same look share one cached picture.
/// </summary>
public abstract record Effect;

/// <summary>The layer as it draws without a look.</summary>
public sealed record LayerPicture : Effect
{
    public static LayerPicture Instance { get; } = new();
}

/// <summary>Nothing: a transparent picture.</summary>
public sealed record EmptyPicture : Effect
{
    public static EmptyPicture Instance { get; } = new();
}

/// <summary>The picture softened by a blur of <paramref name="Radius"/> (a Gaussian whose spread is half the radius).</summary>
public sealed record BlurEffect(Effect Picture, Length Radius) : Effect;

/// <summary>The picture moved right by <paramref name="X"/> and down by <paramref name="Y"/>.</summary>
public sealed record OffsetEffect(Effect Picture, Length X, Length Y) : Effect;

/// <summary>Only how much the picture covers each point: its coverage, in black.</summary>
public sealed record AlphaEffect(Effect Picture) : Effect;

/// <summary>The picture's coverage filled with one colour at <paramref name="Opacity"/> (0 to 1).</summary>
public sealed record FillEffect(Effect Picture, Colour Colour, double Opacity) : Effect;

/// <summary>The picture made more transparent: <paramref name="Opacity"/> from 0 to 1.</summary>
public sealed record OpacityEffect(Effect Picture, double Opacity) : Effect;

/// <summary><paramref name="Above"/> blended onto <paramref name="Below"/> with a blend mode at <paramref name="Opacity"/> (0 to 1).</summary>
public sealed record BlendEffect(Effect Below, Effect Above, LookBlend Mode, double Opacity) : Effect;

/// <summary>How a picture is blended onto the one below, as in every picture editor.</summary>
public enum LookBlend
{
    Normal,

    Multiply,

    Screen,

    Overlay,

    Darken,

    Lighten,
}
