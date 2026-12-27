using System.Numerics;
using Hammock.Rendering.Space;

namespace Hammock.App.Drawing;

/// <summary>
/// How the card in the 3D window moves: held by the pointer, it follows with a little weight; let go, it glides to a stop where it is; left alone,
/// it can sway. Distances are parts of the window's height, so a drag turns the card as far in a small window as in a large one.
/// </summary>
internal sealed class CardMotion
{
    /// <summary>How far the card can be tipped, just short of seeing it from its edge, where turning it would make no sense any more.</summary>
    public const double MostTip = 1.35;

    public const double LeastZoom = 0.5;
    public const double MostZoom = 6;

    // A drag across the whole height of the window turns the card a little more than half round.
    private const double TurnPerHeight = 3.6;
    private const double LightPerHeight = 2.2;
    private const double MostLightRight = 1.25;
    private const double MostLightUp = 1.2;

    // How firmly the card follows, as the rate of a spring: tight in the hand, slower when it turns itself over.
    private const double HeldRate = 26;
    private const double LooseRate = 13;
    private const double ByItselfRate = 7.5;
    private const double GlideSeconds = 0.32;
    private const double RestBeforeSway = 1.2;
    private const double SwayComesIn = 2.5;
    private const double LongestStep = 1 / 120.0;

    private Vector2D _wanted;
    private Vector2D _shown;
    private Vector2D _speed;
    private Vector2D _glide;
    private double _zoomWanted = 1;
    private Vector2D _shiftWanted;
    private Vector2D _dragged;
    private double _sinceDragged;
    private double _rate = LooseRate;
    private double _still;
    private double _swayed;
    private double _looped;

    /// <summary>Whether the card sways when it is left alone.</summary>
    public bool Sways { get; set; } = true;

    /// <summary>Dragging down tips the card's face up instead of down (the preference).</summary>
    public bool TipsTheOtherWay { get; set; }

    public bool IsHeld { get; private set; }

    /// <summary>A movement that goes round and round from the way the card is held, for a turning card; it doesn't sway meanwhile.</summary>
    public CardLoop? Loop { get; set; }

    public double Zoom { get; private set; } = 1;

    /// <summary>How far the card's middle is from the picture's, right and down, in heights of the window.</summary>
    public (double Right, double Down) Shift { get; private set; }

    /// <summary>How the card is held now.</summary>
    public CardPose Pose
    {
        get
        {
            if (Loop is { } loop)
            {
                return loop.At(Held(), _looped / loop.Seconds);
            }

            var sway = Sway;
            return new CardPose(_shown.X + sway.X, Math.Clamp(_shown.Y + sway.Y, -MostTip, MostTip));
        }
    }

    /// <summary>How the card is held, whatever it does by itself.</summary>
    public CardPose Held() => new(_shown.X, _shown.Y);

    // Two slow waves that don't keep time with each other, so it never looks like a machine.
    private Vector2D Sway
    {
        get
        {
            var strength = Math.Clamp(_swayed / SwayComesIn, 0, 1);
            strength *= strength * (3 - (2 * strength));
            return strength * new Vector2D(0.34 * Math.Sin(_swayed * 0.95), 0.15 * Math.Sin(_swayed * 0.62));
        }
    }

    public void Grab()
    {
        Settle();
        IsHeld = true;
        _glide = default;
        _dragged = default;
        _sinceDragged = 0;
        _wanted = _shown;
        _rate = HeldRate;
    }

    /// <summary>The pointer moved, in heights of the window, while it held the card: the side that shows goes with it.</summary>
    public void Drag(double right, double down)
    {
        var by = TurnPerHeight * new Vector2D(right, TipsTheOtherWay ? -down : down);
        _wanted = Limited(_wanted + by);
        _dragged += by;
    }

    public void Release()
    {
        IsHeld = false;
        _rate = LooseRate;
        _still = 0;
    }

    /// <summary>Turns the other side to the front, and straight ahead.</summary>
    public void TurnOver()
    {
        Settle();
        _glide = default;

        // The way it already leans, or to the right.
        var halves = Math.Round(_wanted.X / Math.PI);
        _wanted = new Vector2D((halves + (_wanted.X < halves * Math.PI - 0.02 ? -1 : 1)) * Math.PI, 0);
        _rate = ByItselfRate;
        _still = 0;
    }

    /// <summary>Holds the side that shows straight ahead again, at the size it starts at.</summary>
    public void Straighten()
    {
        Settle();
        _glide = default;
        _wanted = new Vector2D(Math.Round(_wanted.X / Math.PI) * Math.PI, 0);
        _rate = ByItselfRate;
        _still = 0;
        _zoomWanted = 1;
        _shiftWanted = default;
    }

    /// <summary>Shows it as <paramref name="pose"/> at once.</summary>
    public void Place(CardPose pose)
    {
        _wanted = _shown = Limited(new Vector2D(pose.Turn, pose.Tip));
        (_speed, _glide, _swayed, _still) = (default, default, 0, 0);
    }

    /// <summary>Shows it as <paramref name="pose"/> at once, as large and as far from the middle as elsewhere.</summary>
    public void Place(CardPose pose, double zoom, (double Right, double Down) shift)
    {
        Place(pose);
        (Zoom, _zoomWanted, Shift, _shiftWanted) = (zoom, zoom, shift, new Vector2D(shift.Right, shift.Down));
    }

    /// <summary>
    /// Zooms by <paramref name="steps"/> notches of the wheel, keeping what is under the pointer there: <paramref name="right"/> and
    /// <paramref name="down"/> are how far it is from the window's middle, in heights.
    /// </summary>
    public void ZoomBy(double steps, double right, double down)
    {
        var before = _zoomWanted;
        _zoomWanted = Math.Clamp(_zoomWanted * Math.Pow(1.18, steps), LeastZoom, MostZoom);
        var at = new Vector2D(right, down);
        var most = Math.Max(0, (_zoomWanted - 1) * 0.5);
        var shift = at - ((_zoomWanted / before) * (at - _shiftWanted));
        _shiftWanted = new Vector2D(Math.Clamp(shift.X, -most, most), Math.Clamp(shift.Y, -most, most));
    }

    /// <summary>Where the light goes when the pointer drags it by so many heights of the window.</summary>
    public static LightAngle MoveLight(LightAngle light, double right, double down) => new(
        Math.Clamp(light.Right + (right * LightPerHeight), -MostLightRight, MostLightRight),
        Math.Clamp(light.Up - (down * LightPerHeight), -MostLightUp, MostLightUp));

    /// <summary>Moves on by <paramref name="seconds"/>; false once nothing moves any more and there is no need to draw again.</summary>
    public bool Advance(double seconds)
    {
        // Small steps, so a late frame doesn't throw the card about.
        seconds = Math.Clamp(seconds, 0, 0.1);
        for (var left = seconds; left > 0; left -= LongestStep)
        {
            Step(Math.Min(left, LongestStep));
        }

        var moving = IsHeld || (_wanted - _shown).Length > 0.0004 || _speed.Length > 0.002 || _glide.Length > 0.002;
        var zooming = Math.Abs(_zoomWanted - Zoom) > 0.0005 * Zoom || (_shiftWanted - new Vector2D(Shift.Right, Shift.Down)).Length > 0.0002;
        if (!moving)
        {
            _still += seconds;
        }

        if (!zooming)
        {
            Zoom = _zoomWanted;
            Shift = (_shiftWanted.X, _shiftWanted.Y);
        }

        // Swaying goes on until it is told not to, and then only stops where it does no harm to the pose.
        if (!Sways && _swayed > 0)
        {
            Settle();
        }

        _looped += Loop is null ? -_looped : seconds;
        return moving || zooming || Sways || Loop is not null;
    }

    private void Step(double seconds)
    {
        if (IsHeld)
        {
            // How fast the hand moves, over the last moments: what the card keeps when it is let go.
            _sinceDragged += seconds;
            if (_sinceDragged >= 1 / 60.0)
            {
                _glide += 0.45 * (((1 / _sinceDragged) * _dragged) - _glide);
                (_dragged, _sinceDragged) = (default, 0);
            }
        }
        else if (_glide.Length > 0.002)
        {
            _wanted = Limited(_wanted + (seconds * _glide));
            _glide *= Math.Exp(-seconds / GlideSeconds);
        }
        else if (Sways && Loop is null && _still > RestBeforeSway)
        {
            _swayed += seconds;
        }

        // A spring just short of not swinging at all: the card arrives, goes a hair too far and comes back.
        const double Damping = 0.82;
        _speed += seconds * ((_rate * _rate * (_wanted - _shown)) - (2 * Damping * _rate * _speed));
        _shown += seconds * _speed;

        var ease = 1 - Math.Exp(-14 * seconds);
        Zoom += ease * (_zoomWanted - Zoom);
        Shift = (Shift.Right + (ease * (_shiftWanted.X - Shift.Right)), Shift.Down + (ease * (_shiftWanted.Y - Shift.Down)));
    }

    // Takes the sway into the pose, so that nothing jumps when it stops.
    private void Settle()
    {
        var sway = Sway;
        _shown += sway;
        _wanted += sway;
        _swayed = 0;
        _still = 0;
    }

    private static Vector2D Limited(Vector2D pose) => pose with { Y = Math.Clamp(pose.Y, -MostTip, MostTip) };

    private readonly record struct Vector2D(double X, double Y)
    {
        public double Length => Math.Sqrt((X * X) + (Y * Y));

        public static Vector2D operator +(Vector2D a, Vector2D b) => new(a.X + b.X, a.Y + b.Y);

        public static Vector2D operator -(Vector2D a, Vector2D b) => new(a.X - b.X, a.Y - b.Y);

        public static Vector2D operator *(double by, Vector2D a) => new(by * a.X, by * a.Y);

        public static Vector2D operator *(Vector2D a, double by) => by * a;
    }
}
