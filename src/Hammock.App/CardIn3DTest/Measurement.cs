using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using SkiaSharp;

namespace Hammock.App.CardIn3DTest;

/// <summary>
/// Times the shader at several sizes, on the render thread, a few frames in each of the window's own so nothing freezes. Every frame is
/// waited for (the graphics card has really finished it), so the numbers are the true cost and not how quickly work was handed over.
/// </summary>
internal sealed class Measurement(TestCard card)
{
    private static readonly int[] OnGraphicsCard = [400, 800, 1200, 1600, 2400];
    private static readonly int[] OnProcessor = [200, 400, 800];
    private const int MostFrames = 60;
    private const int FewestFrames = 1;
    private const double MostMilliseconds = 1500;
    private const double SliceMilliseconds = 40;

    private readonly StringBuilder _rows = new();
    private readonly List<double> _times = [];
    private SKSurface? _surface;
    private int _step;
    private double _first;

    public string? Report { get; private set; }

    /// <summary>What is being timed now, such as "800 × 800".</summary>
    public string Now { get; private set; } = "";

    /// <summary>Does a little more; true once <see cref="Report"/> is ready.</summary>
    public bool Continue(GRContext? graphics, string backend, double scaling, double framesPerSecond)
    {
        if (Report is not null)
        {
            return true;
        }

        var sizes = graphics is null ? OnProcessor : OnGraphicsCard;
        if (_step == sizes.Length)
        {
            Report = Write(graphics, backend, scaling, framesPerSecond);
            return true;
        }

        var side = sizes[_step];
        Now = Text($"{side} × {side}");
        if (_surface is null)
        {
            var info = new SKImageInfo(side, side);
            _surface = graphics is null ? SKSurface.Create(info) : SKSurface.Create(graphics, false, info);
            if (_surface is null)
            {
                _rows.AppendLine(Text($"{side} x {side}: couldn't make a picture this large"));
                _step++;
                return false;
            }

            _times.Clear();
            _first = Frame(graphics, side, 0);
        }

        var slice = Stopwatch.StartNew();
        do
        {
            _times.Add(Frame(graphics, side, _times.Count + 1));
        }
        while (slice.Elapsed.TotalMilliseconds < SliceMilliseconds && _times.Count < MostFrames);

        if (_times.Count >= MostFrames || (_times.Count >= FewestFrames && _times.Sum() > MostMilliseconds))
        {
            var sorted = _times.Order().ToList();
            _rows.AppendLine(Text($"{side} x {side}: {sorted[sorted.Count / 2]:0.00} ms (slowest {sorted[^1]:0.00}, first {_first:0.0}, {sorted.Count} frames)"));
            _surface.Dispose();
            _surface = null;
            _step++;
        }

        return false;
    }

    private double Frame(GRContext? graphics, int side, int number)
    {
        // Whatever was waiting isn't this frame's to pay for.
        graphics?.Flush(submit: true, synchronous: true);
        var clock = Stopwatch.StartNew();
        card.Draw(_surface!.Canvas, new SKSizeI(side, side), MathF.Sin(number * .21f) * .6f, MathF.Cos(number * .17f) * .3f, number % 2, graphics is not null);
        _surface.Flush();
        graphics?.Flush(submit: true, synchronous: true);

        // Reading a pixel back can't be answered before the picture is there, even by a driver that says "finished" too early.
        var one = new byte[4];
        var pin = GCHandle.Alloc(one, GCHandleType.Pinned);
        try
        {
            _surface.ReadPixels(new SKImageInfo(1, 1, SKColorType.Rgba8888, SKAlphaType.Premul), pin.AddrOfPinnedObject(), 4, side / 2, side / 2);
        }
        finally
        {
            pin.Free();
        }

        return clock.Elapsed.TotalMilliseconds;
    }

    // Does the graphics card draw what the processor draws? A driver that refuses a shader draws nothing and says nothing.
    private string Compare(GRContext graphics)
    {
        // A piece of a large card, not a small card: shrunk maps are smoothed differently by the two, which isn't a fault.
        const int Side = 240;
        const int Whole = 1600;
        var info = new SKImageInfo(Side, Side, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var processor = SKSurface.Create(info);
        using var graphicsCard = SKSurface.Create(graphics, false, info);
        if (graphicsCard is null)
        {
            return "couldn't be compared";
        }

        using var a = new SKBitmap(info);
        using var b = new SKBitmap(info);
        foreach (var (surface, bitmap) in new[] { (processor, a), (graphicsCard, b) })
        {
            surface.Canvas.Translate(-(Whole - Side) / 2f, -(Whole - Side) / 2f);
            card.Draw(surface.Canvas, new SKSizeI(Whole, Whole), .35f, .18f, 1, surface == graphicsCard);
            surface.Flush();
            surface.ReadPixels(info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0);
        }

        var one = a.GetPixelSpan();
        var two = b.GetPixelSpan();
        long sum = 0;
        var far = 0;
        for (var i = 0; i < one.Length; i++)
        {
            var difference = Math.Abs(one[i] - two[i]);
            sum += difference;
            far += difference > 24 ? 1 : 0;
        }

        var average = (double)sum / one.Length;
        var verdict = average < 2 ? "yes" : "NO";
        return Text($"{verdict} (average difference {average:0.00} of 255, {100.0 * far / one.Length:0.00}% far off)");
    }

    private string Write(GRContext? graphics, string backend, double scaling, double framesPerSecond)
    {
        var text = new StringBuilder();
        text.AppendLine("Hammock 3D test");
        text.AppendLine(Text($"System: {RuntimeInformation.OSDescription}, {RuntimeInformation.ProcessArchitecture}, {Environment.ProcessorCount} processors"));
        text.AppendLine(graphics is null ? "Graphics card: NOT in use" : Text($"Graphics card: {backend}"));
        text.AppendLine(Text($"Display scaling: {scaling:0.##}"));
        text.AppendLine(Text($"In the window: {framesPerSecond:0} frames a second"));
        if (graphics is not null)
        {
            text.AppendLine(Text($"Same picture as the processor draws: {Compare(graphics)}"));
        }

        text.AppendLine("Time to draw one frame, in the middle of all measured:");
        text.Append(_rows);
        return text.ToString();
    }

    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
