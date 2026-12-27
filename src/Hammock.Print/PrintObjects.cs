using System.Globalization;
using System.Text;
using Hammock.Model.Templates;
using Hammock.Print.Pdf;
using SkiaSharp;
using static Hammock.Print.Pdf.PdfFile;

namespace Hammock.Print;

/// <summary>
/// The objects a whole print file shares: each picture is written once however many cards show it, and each
/// opacity's graphics state once.
/// </summary>
internal sealed class PrintObjects(PdfFile file, PrintColours colours, int resolution = 300)
{
    /// <summary>The print setup's picture resolution, in pixels per inch: what a look's soft parts are drawn at (decision D).</summary>
    public int Resolution { get; } = resolution;

    private readonly Dictionary<SKImage, PdfRef> _images = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<(double, LayerBlend), PdfRef> _laid = [];
    private readonly Dictionary<(SKImage Image, int Times), PdfRef> _pixelArt = [];

    public PdfFile File { get; } = file;

    public PrintColours Colours { get; } = colours;

    /// <summary>A graphics state printing over what's beneath, as black ink does (ADR 0007): no white gap if plates shift.</summary>
    public PdfRef Overprint => _overprint ??= File.Add("<< /Type /ExtGState /OP true /op true /OPM 1 >>");

    private PdfRef? _overprint;

    /// <summary>A graphics state painting fills and strokes at <paramref name="opacity"/>.</summary>
    public PdfRef Opacity(double opacity) => Laid(opacity, LayerBlend.Normal);

    /// <summary>A graphics state painting at <paramref name="opacity"/>, mixed with what is there as <paramref name="blend"/> says (ADR 0051).</summary>
    public PdfRef Laid(double opacity, LayerBlend blend)
    {
        var strength = Math.Round(opacity, 4);
        if (!_laid.TryGetValue((strength, blend), out var r))
        {
            var mode = blend == LayerBlend.Normal ? "" : $" /BM /{ModeName(blend)}";
            r = File.Add($"<< /Type /ExtGState /ca {Num(strength)} /CA {Num(strength)}{mode} >>");
            _laid[(strength, blend)] = r;
        }

        return r;
    }

    /// <summary>The rest of an isolated group's dictionary: in CMYK its parts mix in ink, as the page does.</summary>
    public string Isolated => Colours.Profile is null ? " /I true" : " /I true /CS /DeviceCMYK";

    private static string ModeName(LayerBlend blend) => blend switch
    {
        LayerBlend.ColourBurn => "ColorBurn",
        LayerBlend.ColourDodge => "ColorDodge",
        LayerBlend.Colour => "Color",
        _ => blend.ToString(), // the rest have PDF's own names
    };

    /// <summary>The most times over pixel art is enlarged, and the most pixels that may give.</summary>
    private const int MostTimes = 64;

    private const double MostPixels = 16_000_000;

    /// <summary>
    /// A picture of hard-edged pixels, printed <paramref name="width"/> points wide in its own space: enlarged a whole number of times,
    /// to the print's resolution or more, so that nothing between here and the press can soften its edges (ADR 0051).
    /// </summary>
    public PdfRef PixelArt(SKImage image, double width)
    {
        var wanted = (int)Math.Ceiling(width / 72 * Resolution / image.Width);
        var room = (int)Math.Sqrt(MostPixels / ((double)image.Width * image.Height));
        var times = Math.Clamp(Math.Min(wanted, room), 1, MostTimes);
        if (!_pixelArt.TryGetValue((image, times), out var r))
        {
            var info = new SKImageInfo(image.Width * times, image.Height * times, SKColorType.Rgba8888, SKAlphaType.Unpremul, SKColorSpace.CreateSrgb());
            using var larger = new SKBitmap(info);
            using var own = new SKBitmap(new SKImageInfo(image.Width, image.Height, info.ColorType, info.AlphaType, info.ColorSpace));
            if (!image.ReadPixels(own.Info, own.GetPixels(), own.RowBytes, 0, 0) || !own.ScalePixels(larger, new SKSamplingOptions(SKFilterMode.Nearest)))
            {
                throw new InvalidOperationException($"Can't enlarge a {image.Width}×{image.Height} picture.");
            }

            using var enlarged = SKImage.FromBitmap(larger);
            _pixelArt[(image, times)] = r = Write(enlarged, smooth: false);
        }

        return r;
    }

    /// <summary>
    /// The picture as an image XObject: its pixels in RGB, or in CMYK through the print profile (perceptually, ADR
    /// 0007), untouched in size (resolution is the picture's own), with its transparency as a soft mask when it has any.
    /// </summary>
    public PdfRef Image(SKImage image)
    {
        if (_images.TryGetValue(image, out var known))
        {
            return known;
        }

        var r = Write(image);
        _images[image] = r;
        return r;
    }

    private readonly Dictionary<string, PdfRef> _forms = [];

    /// <summary>
    /// A drawing without colours of its own, to paint many times in whatever colour is set: written once however many copies and cards use it.
    /// </summary>
    public PdfRef Form(PdfContent drawing, SKRect box)
    {
        var bytes = drawing.ToBytes();
        var key = Encoding.Latin1.GetString(bytes);
        if (!_forms.TryGetValue(key, out var r))
        {
            // A hair wider, so that rounding cuts nothing off.
            r = File.AddStream(bytes, $"/Type /XObject /Subtype /Form /BBox [{Num(box.Left - 0.1)} {Num(box.Top - 0.1)} {Num(box.Right + 0.1)} {Num(box.Bottom + 0.1)}] /Resources << >>");
            _forms[key] = r;
        }

        return r;
    }

    private readonly Dictionary<object, PdfRef> _looks = [];

    /// <summary>
    /// A look's soft part, written once for each <paramref name="key"/> (a <see cref="Rendering.LookKey"/> and what was
    /// made of it): a frame's bevel that is the same on every card, or a card printed in several copies, is drawn and
    /// stored once.
    /// </summary>
    public PdfRef Look(object key, Func<PdfRef> make)
    {
        if (!_looks.TryGetValue(key, out var r))
        {
            r = make();
            _looks[key] = r;
        }

        return r;
    }

    /// <summary>How many different soft parts of looks were written: for tests.</summary>
    public int Looks => _looks.Count;

    /// <summary>A picture made for one place only: written as <see cref="Image"/> does, but not kept.</summary>
    public PdfRef OneOffImage(SKImage image) => Write(image);

    /// <summary>Greys, a byte a pixel from the top row down, as an image XObject: a soft mask's picture.</summary>
    public PdfRef Gray(ReadOnlySpan<byte> pixels, int width, int height) =>
        File.AddStream(pixels, string.Create(CultureInfo.InvariantCulture, $"/Type /XObject /Subtype /Image /Width {width} /Height {height} /BitsPerComponent 8 /ColorSpace /DeviceGray /Interpolate true"));

    private PdfRef Write(SKImage image, bool smooth = true)
    {
        var (width, height) = (image.Width, image.Height);
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);
        using var bitmap = new SKBitmap(info);
        if (!image.ReadPixels(bitmap.Info, bitmap.GetPixels(), bitmap.RowBytes, 0, 0))
        {
            throw new InvalidOperationException($"Can't read the pixels of a {width}×{height} picture.");
        }

        var pixels = bitmap.GetPixelSpan();
        var count = width * height;
        var rgb = new byte[count * 3];
        var alpha = new byte[count];
        var opaque = true;
        for (var i = 0; i < count; i++)
        {
            rgb[i * 3] = pixels[i * 4];
            rgb[(i * 3) + 1] = pixels[(i * 4) + 1];
            rgb[(i * 3) + 2] = pixels[(i * 4) + 2];
            alpha[i] = pixels[(i * 4) + 3];
            opaque &= alpha[i] == 255;
        }

        if (!opaque)
        {
            ColourTheEdges(rgb, alpha, width, height);
        }

        var size = string.Create(CultureInfo.InvariantCulture, $"/Width {width} /Height {height} /BitsPerComponent 8");
        var mask = opaque ? "" : $" /SMask {File.AddStream(alpha, $"/Type /XObject /Subtype /Image {size} /ColorSpace /DeviceGray")}";
        var between = smooth ? "/Interpolate true" : "/Interpolate false";
        PdfRef r;
        if (Colours.Profile is { } profile)
        {
            var cmyk = new byte[count * 4];
            profile.PicturesToCmyk(rgb, cmyk);
            r = File.AddStream(cmyk, $"/Type /XObject /Subtype /Image {size} /ColorSpace /DeviceCMYK {between}{mask}");
        }
        else
        {
            r = File.AddStream(rgb, $"/Type /XObject /Subtype /Image {size} /ColorSpace /DeviceRGB {between}{mask}");
        }

        return r;
    }

    /// <summary>
    /// Gives the see-through pixels beside a picture's edge the colour of the pixels next to them. A viewer or press that resizes the picture
    /// blends colours without their transparency, and would mix the black those pixels otherwise hold into the edge: grey specks in white ink.
    /// </summary>
    internal static void ColourTheEdges(byte[] rgb, byte[] alpha, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(rgb);
        ArgumentNullException.ThrowIfNull(alpha);
        const int Steps = 2;
        var coloured = Array.ConvertAll(alpha, a => a > 0);
        for (var step = 0; step < Steps; step++)
        {
            var before = (bool[])coloured.Clone();
            Parallel.For(0, height, y =>
            {
                for (var x = 0; x < width; x++)
                {
                    var i = (y * width) + x;
                    if (before[i])
                    {
                        continue;
                    }

                    var (r, g, b, n) = (0, 0, 0, 0);
                    for (var row = Math.Max(0, y - 1); row <= Math.Min(height - 1, y + 1); row++)
                    {
                        for (var column = Math.Max(0, x - 1); column <= Math.Min(width - 1, x + 1); column++)
                        {
                            var j = (row * width) + column;
                            if (before[j])
                            {
                                (r, g, b, n) = (r + rgb[j * 3], g + rgb[(j * 3) + 1], b + rgb[(j * 3) + 2], n + 1);
                            }
                        }
                    }

                    if (n > 0)
                    {
                        (rgb[i * 3], rgb[(i * 3) + 1], rgb[(i * 3) + 2]) = ((byte)(r / n), (byte)(g / n), (byte)(b / n));
                        coloured[i] = true;
                    }
                }
            });
        }
    }

    /// <summary>
    /// A shading blending <paramref name="colours"/> at <paramref name="stops"/>: linear along (x0, y0)–(x1, y1), or
    /// radial out from (x0, y0) to radius x1. A midpoint off halfway is drawn exactly, as an exponential blend.
    /// </summary>
    public PdfRef Shading(bool radial, double x0, double y0, double x1, double y1, IReadOnlyList<GradientStop> stops, IReadOnlyList<PdfColour> colours)
    {
        var space = colours[0].SpaceName;
        var coords = radial ? $"{Num(x0)} {Num(y0)} 0 {Num(x0)} {Num(y0)} {Num(x1)}" : $"{Num(x0)} {Num(y0)} {Num(x1)} {Num(y1)}";
        return File.Add($"<< /ShadingType {(radial ? 3 : 2)} /ColorSpace {space} /Coords [{coords}] /Extend [true true] /Function {Function(stops, colours)} >>");
    }

    /// <summary>The stops' opacities as a grey shading for a soft mask: white is opaque.</summary>
    public PdfRef OpacityShading(bool radial, double x0, double y0, double x1, double y1, IReadOnlyList<GradientStop> stops)
    {
        var greys = stops.Select(s => new PdfColour(PdfSpace.Gray, [s.Opacity])).ToList();
        var coords = radial ? $"{Num(x0)} {Num(y0)} 0 {Num(x0)} {Num(y0)} {Num(x1)}" : $"{Num(x0)} {Num(y0)} {Num(x1)} {Num(y1)}";
        return File.Add($"<< /ShadingType {(radial ? 3 : 2)} /ColorSpace /DeviceGray /Coords [{coords}] /Extend [true true] /Function {Function(stops, greys)} >>");
    }

    // One exponential function per pair of stops, stitched together, with flat ends before the first stop and after
    // the last.
    private static string Function(IReadOnlyList<GradientStop> stops, IReadOnlyList<PdfColour> colours)
    {
        static string Exponential(PdfColour from, PdfColour to, double n) =>
            $"<< /FunctionType 2 /Domain [0 1] /C0 [{from.Values}] /C1 [{to.Values}] /N {Num(n)} >>";

        if (stops.Count == 1)
        {
            return Exponential(colours[0], colours[0], 1);
        }

        var functions = new List<string>();
        var bounds = new List<double>();
        if (stops[0].Offset > 0)
        {
            functions.Add(Exponential(colours[0], colours[0], 1));
            bounds.Add(stops[0].Offset);
        }

        for (var i = 0; i < stops.Count - 1; i++)
        {
            var midpoint = stops[i].Midpoint;
            var n = midpoint == GradientStop.EvenMidpoint ? 1 : Math.Log(0.5) / Math.Log(midpoint);
            functions.Add(Exponential(colours[i], colours[i + 1], n));
            if (i < stops.Count - 2)
            {
                bounds.Add(stops[i + 1].Offset);
            }
        }

        if (stops[^1].Offset < 1)
        {
            bounds.Add(stops[^1].Offset);
            functions.Add(Exponential(colours[^1], colours[^1], 1));
        }

        if (functions.Count == 1)
        {
            return functions[0];
        }

        var encode = string.Join(' ', Enumerable.Repeat("0 1", functions.Count));
        var sb = new StringBuilder("<< /FunctionType 3 /Domain [0 1] /Functions [");
        sb.AppendJoin(' ', functions).Append("] /Bounds [").AppendJoin(' ', bounds.Select(Num)).Append("] /Encode [").Append(encode).Append("] >>");
        return sb.ToString();
    }
}
