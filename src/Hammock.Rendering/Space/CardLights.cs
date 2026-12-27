using System.Numerics;

namespace Hammock.Rendering.Space;

/// <summary>
/// The lights and the room of each <see cref="CardLighting"/> (ADR 0064), in millimetres, with the card's middle at the origin, y up and z
/// towards whoever is looking. Its numbers are chosen by eye.
/// </summary>
internal sealed record CardLights(LightAngle Light, Lamp Key, Lamp Second, Lamp Third)
{
    /// <summary>What foil mirrors below, above and behind the card when it isn't a lamp, and the soft bands of light across the room, turned so far.</summary>
    public required (Vector3 Low, Vector3 High, Vector3 Back, Vector3 Bands, float Turn) Room { get; init; }

    /// <summary>The light on paper from everywhere, and how strongly paper takes the lamps.</summary>
    public required (Vector3 All, float Lamps) Paper { get; init; }

    /// <summary>How strongly varnish shows a lamp.</summary>
    public required float Shine { get; init; }

    /// <summary>How strongly holographic foil breaks up the lamps' light: less for a small, fierce one.</summary>
    public float Glint { get; init; } = 1;

    /// <summary>The wall or table: its colour, the light on it from everywhere, how wide and strong the pool of light is, how dark a shadow, and how much sun is thrown on it through the window.</summary>
    public required (Vector3 Colour, Vector3 All, float Reach, float Strength, float Shadow, float Sun) Ground { get; init; }

    /// <summary>How far the wall or table is behind the card.</summary>
    public required float Behind { get; init; }

    public static CardLights Of(CardLighting lighting) => lighting switch
    {
        CardLighting.Window => Window,
        CardLighting.Lamp => TableLamp,
        _ => Studio,
    };

    private static readonly CardLights Studio = new(
        new LightAngle(-0.55, 0.6),
        new Lamp(700, 190, 150, 26, 0, new Vector3(3.3f, 3.2f, 3.05f)),
        Lamp.At(new Vector3(620, 60, 330), 45, 330, 20, new Vector3(1.5f, 1.8f, 2.4f)),
        Lamp.At(new Vector3(-60, -560, 380), 320, 40, 20, new Vector3(1.5f, 0.95f, 0.7f)))
    {
        Room = (new Vector3(0.035f, 0.037f, 0.046f), new Vector3(0.12f, 0.13f, 0.16f), new Vector3(0.05f, 0.055f, 0.075f), new Vector3(1.0f, 1.02f, 1.06f), 1f),
        Paper = (new Vector3(0.30f, 0.31f, 0.33f), 0.0000068f),
        Shine = 5,
        Ground = (new Vector3(0.095f, 0.107f, 0.145f), new Vector3(0.10f), 135, 0.36f, 0.88f, 0),
        Behind = 38,
    };

    private static readonly CardLights Window = new(
        new LightAngle(-0.75, 0.42),
        new Lamp(900, 210, 300, 9, 0.045f, new Vector3(3.1f, 3.35f, 3.7f)),
        Lamp.At(new Vector3(900, 240, 500), 420, 420, 300, new Vector3(0.42f, 0.38f, 0.33f)),
        Lamp.At(new Vector3(0, -900, 300), 600, 300, 300, new Vector3(0.30f, 0.26f, 0.21f)))
    {
        Room = (new Vector3(0.20f, 0.17f, 0.14f), new Vector3(0.32f, 0.33f, 0.35f), new Vector3(0.30f, 0.27f, 0.23f), new Vector3(0.95f, 0.97f, 1.0f), 1f),
        Paper = (new Vector3(0.36f, 0.36f, 0.37f), 0.0000026f),
        Shine = 2.6f,
        Ground = (new Vector3(0.56f, 0.48f, 0.39f), new Vector3(0.34f, 0.36f, 0.42f), 300, 0.05f, 0.80f, 0.20f),
        Behind = 30,
    };

    private static readonly CardLights TableLamp = new(
        new LightAngle(0.35, 0.72),
        new Lamp(420, 62, 62, 24, 0, new Vector3(11f, 7.6f, 4.3f)),
        Lamp.At(new Vector3(-700, 260, 200), 160, 260, 120, new Vector3(0.16f, 0.22f, 0.36f)),
        Lamp.At(new Vector3(0, -700, 300), 200, 60, 80, new Vector3(0.10f, 0.08f, 0.06f)))
    {
        Room = (new Vector3(0.030f, 0.024f, 0.020f), new Vector3(0.07f, 0.055f, 0.045f), new Vector3(0.022f, 0.016f, 0.012f), new Vector3(0.85f, 0.60f, 0.38f), 1f),
        Paper = (new Vector3(0.10f, 0.095f, 0.10f), 0.0000178f),
        Shine = 3,
        Glint = 0.4f,
        Ground = (new Vector3(0.075f, 0.043f, 0.028f), new Vector3(0.05f), 85, 0.20f, 0.95f, 0),
        Behind = 24,
    };
}

/// <summary>
/// A light: a rectangle facing the card, <paramref name="Away"/> from it, half as wide and high as given, with sides so soft, crossed by glazing bars so wide a part of it.
/// </summary>
internal readonly record struct Lamp(float Away, float HalfWidth, float HalfHeight, float Soft, float Bars, Vector3 Colour)
{
    public Vector3 Place { get; private init; }

    public static Lamp At(Vector3 place, float halfWidth, float halfHeight, float soft, Vector3 colour) =>
        new(place.Length(), halfWidth, halfHeight, soft, 0, colour) { Place = place };

    /// <summary>The same light moved to <paramref name="angle"/>.</summary>
    public Lamp Moved(LightAngle angle)
    {
        var (right, up) = ((float)angle.Right, (float)angle.Up);
        return this with { Place = Away * new Vector3(MathF.Sin(right) * MathF.Cos(up), MathF.Sin(up), MathF.Cos(right) * MathF.Cos(up)) };
    }

    /// <summary>Its own right and up, as seen from the card.</summary>
    public (Vector3 Right, Vector3 Up) Sides()
    {
        var out_ = Vector3.Normalize(Place);
        var right = Vector3.Cross(MathF.Abs(out_.Y) > 0.98f ? Vector3.UnitZ : Vector3.UnitY, out_);
        right = Vector3.Normalize(right);
        return (right, Vector3.Cross(out_, right));
    }
}
