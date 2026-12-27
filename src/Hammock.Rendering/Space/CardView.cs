
namespace Hammock.Rendering.Space;

/// <summary>What lights a card in the 3D window, and what lies behind it.</summary>
public enum CardLighting
{
    /// <summary>A photographer's studio: a large soft light, a narrow cool one at the side and a low warm one, before a grey wall.</summary>
    Studio,

    /// <summary>Daylight from one tall window with glazing bars, over a pale desk.</summary>
    Window,

    /// <summary>A dark table with one warm lamp.</summary>
    Lamp,
}

/// <summary>What a picture of a card in 3D has behind the card.</summary>
public enum CardBackdrop
{
    /// <summary>The wall or table of its <see cref="CardLighting"/>.</summary>
    Scene,

    /// <summary>Nothing but the card's shadow, see-through, to lay over something else.</summary>
    Shadow,

    /// <summary>Nothing at all.</summary>
    None,
}

/// <summary>
/// How a card is held: how far it is turned about its own upright middle line and then tipped towards whoever is looking, in radians. Turned by
/// half a circle its back shows. A positive <paramref name="Turn"/> has the front face right, a positive <paramref name="Tip"/> has the side
/// that shows face down.
/// </summary>
public readonly record struct CardPose(double Turn, double Tip)
{
    /// <summary>Whether the back is the side that shows, when looked at from straight ahead.</summary>
    public bool ShowsBack => Math.Cos(Turn) < 0;
}

/// <summary>Where the main light is, as an angle to the right and one up from straight ahead, in radians.</summary>
public readonly record struct LightAngle(double Right, double Up);

/// <summary>
/// How a card is looked at. <paramref name="Zoom"/> is how much larger it is than when it sits comfortably in the picture.
/// </summary>
public sealed record CardView(CardPose Pose, double Zoom, CardLighting Lighting, LightAngle Light, CardBackdrop Backdrop = CardBackdrop.Scene)
{
    /// <summary>How far the card's middle is from the picture's, right and down, in heights of the picture.</summary>
    public (double Right, double Down) Shift { get; init; }

    /// <summary>Where the main light of <paramref name="lighting"/> is until it is moved.</summary>
    public static LightAngle LightOf(CardLighting lighting) => CardLights.Of(lighting).Light;
}
