namespace Hammock.App.Drawing;

/// <summary>
/// How finely the 3D window draws while the card moves. A slow graphics card gets fewer pixels, enlarged, so that the card still moves smoothly;
/// at rest every card gets them all. Now and then a frame is timed, and this decides from it.
/// </summary>
internal sealed class PicturePace
{
    /// <summary>A frame may take this long: a screen shows one every 16.7 ms, and the rest of the window needs some of it.</summary>
    public const double Budget = 10;

    // Not every measure moves it, or the picture would flicker between two sizes.
    private const double Slack = 1.4;
    private const double Least = 0.3;
    private const int Between = 24;

    private int _drawn;
    private double _pixels;

    /// <summary>How many of the window's pixels to draw, along each side, from <see cref="Least"/> to 1.</summary>
    public double Scale { get; private set; } = 1;

    /// <summary>Whether to time the frame about to be drawn over so many pixels of the window: the first few, and then one in many.</summary>
    public bool TimesNext(double pixels)
    {
        if (Math.Abs(pixels - _pixels) > _pixels / 5)
        {
            (_pixels, _drawn) = (pixels, 0);
        }

        // The very first also pays for compiling and for sending the card's pictures over.
        _drawn++;
        return _drawn is > 1 and < 5 || _drawn % Between == 0;
    }

    /// <summary>The frame timed took so long.</summary>
    public void Took(double milliseconds)
    {
        if (milliseconds > Budget * Slack || (milliseconds < Budget / Slack && Scale < 1))
        {
            // The time goes with the number of pixels, the square of the side; a step at a time upwards.
            var right = Scale * Math.Sqrt(Budget / Math.Max(milliseconds, 0.1));
            Scale = Math.Clamp(Math.Min(right, Scale * 1.25), Least, 1);
        }
    }
}
