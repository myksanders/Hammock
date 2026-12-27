using System.Numerics;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using SkiaSharp;

namespace Hammock.Rendering.Space;

/// <summary>A card to draw in 3D: its real size, corners and thickness, and what is on its two sides.</summary>
public sealed record CardBody(PhysicalSize Size, Length Corners, Length Thickness, CardFace Front, CardFace Back);

/// <summary>
/// Draws a card in space (ADR 0064) on any Skia canvas, a graphics card's or the processor's: a thin slab, so it needs no 3D engine, only one shader for the
/// card and one for what lies behind it. How long it takes depends on the picture's size, not on what is on the card.
/// </summary>
public static class CardSpace
{
    // How large the card is in a picture, as a part of it, and how far away the eye is, in heights of the picture at the card.
    private const float Fills = 0.72f;
    private const float EyeAway = 3.1f;

    // What the wall or table is measured by before there is a card.
    private static readonly PhysicalSize NoCard = new(Length.Millimetre(63.5m), Length.Millimetre(88.9m));

    private static readonly Lazy<SKRuntimeEffect> Card = new(() => Compile("card.sksl"));
    private static readonly Lazy<SKRuntimeEffect> Backdrop = new(() => Compile("backdrop.sksl"));

    /// <summary>
    /// Draws <paramref name="card"/>, or only what lies behind it when there is none, over <paramref name="size"/> pixels; the canvas must be at one unit a pixel.
    /// </summary>
    /// <param name="onGraphicsCard">Whether the canvas is a graphics card's, which smooths the card's pictures by itself.</param>
    /// <param name="forFile">Whether it goes into a picture file, which is better off without the fine speckle that hides steps between dark shades on a screen.</param>
    public static void Draw(SKCanvas canvas, SKSizeI size, CardView view, CardBody? card, bool onGraphicsCard, bool forFile = false)
    {
        ArgumentNullException.ThrowIfNull(canvas);
        ArgumentNullException.ThrowIfNull(view);
        var place = Place.Of(size, view, card);
        var lights = CardLights.Of(view.Lighting);
        if (view.Backdrop != CardBackdrop.None)
        {
            DrawBackdrop(canvas, size, view, place, lights, card is not null, forFile);
        }

        if (card is not null)
        {
            DrawCard(canvas, place, lights, view, card, onGraphicsCard);
        }
    }

    /// <summary>How many pixels a millimetre of a card takes in a picture of <paramref name="size"/>.</summary>
    public static double PixelsPerMillimetre(SKSizeI size, PhysicalSize card, double zoom) =>
        zoom * Fills * Math.Min(size.Height / (double)card.Height.Millimetres, size.Width / (double)card.Width.Millimetres);

    private static void DrawBackdrop(SKCanvas canvas, SKSizeI size, CardView view, Place place, CardLights lights, bool cardThere, bool forFile)
    {
        var ground = lights.Ground;
        using var uniforms = new SKRuntimeEffectUniforms(Backdrop.Value);
        SetShared(uniforms, place, lights, view);

        // The light falls behind the card a little to the side it doesn't come from.
        var key = lights.Key.Moved(view.Light).Place;
        var slip = lights.Behind * new Vector2(-key.X, -key.Y) / MathF.Max(key.Z, 0.2f * key.Length());
        var scale = place.Reach / 54f; // from a poker card's corner to its middle
        uniforms["behind"] = lights.Behind * scale;
        uniforms["ground"] = Three(ground.Colour);
        uniforms["groundLight"] = Three(ground.All);
        uniforms["pool"] = new[] { slip.X * 0.6f, slip.Y * 0.6f, ground.Reach * scale, ground.Strength };
        uniforms["thrown"] = new[] { ground.Sun, ground.Shadow };
        uniforms["cardThere"] = cardThere ? 1f : 0f;
        uniforms["only"] = view.Backdrop == CardBackdrop.Shadow ? 1f : 0f;
        uniforms["speckle"] = forFile ? 0f : 1.6f / 255;
        using var shader = Backdrop.Value.ToShader(uniforms);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(SKRect.Create(size.Width, size.Height), paint);
    }

    private static void DrawCard(SKCanvas canvas, Place place, CardLights lights, CardView view, CardBody card, bool onGraphicsCard)
    {
        var face = place.ShowsBack ? card.Back : card.Front;
        using var uniforms = new SKRuntimeEffectUniforms(Card.Value);
        SetShared(uniforms, place, lights, view);
        uniforms["colourSize"] = face.Colour.Size;
        uniforms["facetSize"] = face.Facets.Size;
        uniforms["thick"] = (float)card.Thickness.Millimetres;
        uniforms["metal"] = Three(Linear(FinishLights.Metal(face.Stock)));
        uniforms["holographic"] = face.IsHolographic ? Holographic(face.Stock.Pattern) : new[] { 0f, 1, 0, 1 };
        uniforms["glitter"] = face.IsHolographic && face.Stock.Pattern == FoilPattern.Sparkle
            ? new[] { 14f * lights.Glint, 0.05f * lights.Glint, 7f, 0.4f }
            : [lights.Glint, 0.12f * lights.Glint, 0, 1];
        uniforms["roomLow"] = Three(lights.Room.Low);
        uniforms["roomHigh"] = Three(lights.Room.High);
        uniforms["roomBack"] = Three(lights.Room.Back);
        uniforms["roomGlow"] = new[] { lights.Room.Bands.X, lights.Room.Bands.Y, lights.Room.Bands.Z, lights.Room.Turn };
        uniforms["paperLight"] = new[] { lights.Paper.All.X, lights.Paper.All.Y, lights.Paper.All.Z, lights.Paper.Lamps };
        uniforms["shine"] = lights.Shine;
        using var children = new SKRuntimeEffectChildren(Card.Value)
        {
            ["colour"] = Shader(face.Colour),
            ["finish"] = Shader(face.Finish),
            ["slope"] = Shader(face.Slope),
            ["facet"] = Shader(face.Facets),
        };
        using var shader = Card.Value.ToShader(uniforms, children);
        using var paint = new SKPaint { Shader = shader };

        // Only where the card is, with a little to spare for its soft outline.
        canvas.DrawRect(place.Around((float)card.Thickness.Millimetres), paint);

        SKShader Shader(CardFace.Picture picture) => onGraphicsCard ? picture.Tilted : picture.Near;
    }

    // How much rainbow, how many times round it goes, how much a facet leans and how narrow its glint is.
    private static float[] Holographic(FoilPattern pattern) => pattern switch
    {
        FoilPattern.Sparkle => [0.75f, 2.4f, 1.25f, 7f],
        FoilPattern.Rays => [0.9f, 2.4f, 1f, 3f],
        FoilPattern.Cracked => [0.9f, 2.4f, 1f, 3f],
        _ => [0.8f, 2.6f, 0f, 1.6f],
    };

    private static void SetShared(SKRuntimeEffectUniforms uniforms, Place place, CardLights lights, CardView view)
    {
        Lamp[] lamps = [lights.Key.Moved(view.Light), lights.Second, lights.Third];
        var sides = lamps.Select(l => l.Sides()).ToArray();
        uniforms["middle"] = new[] { place.Middle.X, place.Middle.Y };
        uniforms["pixel"] = place.Pixel;
        uniforms["eye"] = place.Eye;
        uniforms["lampAt"] = lamps.SelectMany(l => Three(l.Place)).ToArray();
        uniforms["lampRight"] = lamps.Zip(sides).SelectMany(l => Three(l.Second.Right / l.First.HalfWidth)).ToArray();
        uniforms["lampUp"] = lamps.Zip(sides).SelectMany(l => Three(l.Second.Up / l.First.HalfHeight)).ToArray();
        uniforms["lampColour"] = lamps.SelectMany(l => Three(l.Colour)).ToArray();
        uniforms["lampShape"] = lamps.SelectMany(l => new[] { l.HalfWidth, l.HalfHeight, l.Soft, l.Bars }).ToArray();
        uniforms["halfCard"] = new[] { place.Half.X, place.Half.Y };
        uniforms["corner"] = place.Corner;
        uniforms["cardX"] = Three(place.X);
        uniforms["cardY"] = Three(place.Y);
        uniforms["cardN"] = Three(place.Out);
    }

    // From the screen's numbers to amounts of light.
    private static Vector3 Linear(Vector3 v) => new(MathF.Pow(v.X, 2.2f), MathF.Pow(v.Y, 2.2f), MathF.Pow(v.Z, 2.2f));

    private static float[] Three(Vector3 v) => [v.X, v.Y, v.Z];

    private static SKRuntimeEffect Compile(string name)
    {
        var code = Read("lights.sksl") + Read(name);
        return SKRuntimeEffect.CreateShader(code, out var error) ?? throw new InvalidOperationException($"{name}: {error}");

        static string Read(string file)
        {
            using var stream = typeof(CardSpace).Assembly.GetManifestResourceStream($"Hammock.Rendering.Space.{file}") ?? throw new InvalidOperationException($"{file} is missing.");
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }
    }

    /// <summary>Where the card is, in millimetres and in the picture.</summary>
    private readonly record struct Place(Vector2 Middle, float Pixel, float Eye, Vector2 Half, float Corner, Vector3 X, Vector3 Y, Vector3 Out, bool ShowsBack)
    {
        public float Reach => Half.Length();

        public static Place Of(SKSizeI size, CardView view, CardBody? card)
        {
            var (wide, high) = ((float)(card?.Size ?? NoCard).Width.Millimetres, (float)(card?.Size ?? NoCard).Height.Millimetres);
            var pixel = 1 / (float)PixelsPerMillimetre(size, card?.Size ?? NoCard, view.Zoom);

            // The eye keeps its distance as the picture is zoomed, or the card would bulge.
            var eye = EyeAway * MathF.Max(high, wide) / Fills;
            var (turnSin, turnCos) = ((float)Math.Sin(view.Pose.Turn), (float)Math.Cos(view.Pose.Turn));
            var (tipSin, tipCos) = ((float)Math.Sin(view.Pose.Tip), (float)Math.Cos(view.Pose.Tip));
            var x = Tip(new Vector3(turnCos, 0, -turnSin));
            var y = Tip(Vector3.UnitY);
            var out_ = Tip(new Vector3(turnSin, 0, turnCos));
            var back = out_.Z < 0;
            return new Place(
                new Vector2((size.Width / 2f) + (float)(view.Shift.Right * size.Height), (size.Height / 2f) + (float)(view.Shift.Down * size.Height)), pixel, eye, new Vector2(wide, high) / 2,
                card is null ? 0 : MathF.Max((float)CardMaps.Radius(card.Size, card.Corners).Millimetres, 0.01f),
                back ? -x : x, y, back ? -out_ : out_, back);

            Vector3 Tip(Vector3 v) => new(v.X, (v.Y * tipCos) - (v.Z * tipSin), (v.Y * tipSin) + (v.Z * tipCos));
        }

        /// <summary>The part of the picture the card is in.</summary>
        public SKRect Around(float thick)
        {
            var (low, high) = (new Vector2(float.MaxValue), new Vector2(float.MinValue));
            for (var i = 0; i < 8; i++)
            {
                var p = ((i & 1) == 0 ? -Half.X : Half.X) * X;
                p += ((i & 2) == 0 ? -Half.Y : Half.Y) * Y;
                p += ((i & 4) == 0 ? -thick : thick) / 2 * Out;
                var near = Eye / (Eye - p.Z) / Pixel;
                var at = Middle + new Vector2(p.X * near, -p.Y * near);
                (low, high) = (Vector2.Min(low, at), Vector2.Max(high, at));
            }

            return new SKRect(MathF.Floor(low.X) - 2, MathF.Floor(low.Y) - 2, MathF.Ceiling(high.X) + 2, MathF.Ceiling(high.Y) + 2);
        }
    }
}
