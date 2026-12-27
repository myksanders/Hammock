using System.Globalization;
using System.Text;
using Hammock.Model;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Graphics.Svg;

namespace Hammock.RecipeCards;

/// <summary>
/// Makes layers for the illustrations. Shapes are written as SVG, read by Hammock's own SVG import, with an element's <c>id</c> as its
/// layer's name. Everything is in millimetres from the card's top-left corner; the card is 63 × 88 and its bleed 3 more all round.
/// </summary>
internal static class Draw
{
    public const string Condensed = "Barlow Condensed";

    private static readonly LayerNames Names = new("Rectangle", "Ellipse", "Art", "Group", "Shape", "Clipped", "Text");

    /// <summary>The layers an SVG drawing becomes.</summary>
    public static Layer[] Svg(string markup)
    {
        var svg = $"""<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="63mm" height="88mm" viewBox="0 0 63 88">{markup}</svg>""";
        var read = SvgImport.Read(new MemoryStream(Encoding.UTF8.GetBytes(svg)), "Drawing", Names);
        return read.LeftOut.Count > 0 ? throw new InvalidOperationException($"Can't be drawn: {string.Join(", ", read.LeftOut.Keys)}.") : [.. read.Group.Layers];
    }

    /// <summary>
    /// The whole card and its bleed in one colour, or <paramref name="paint"/> as an SVG paint. It goes further than the bleed, so an effect on it
    /// never shows at its edge.
    /// </summary>
    public static Layer[] Ground(string paint, string name = "Background", string definitions = "") =>
        Svg($"""{definitions}<rect id="{name}" x="-5" y="-5" width="73" height="98" fill="{paint}"/>""");

    public static Layer[] Group(string name, params Layer[][] layers) => [GroupLayer.Create(name, [.. layers.SelectMany(l => l)])];

    /// <summary>One line of text in a box, turned about its top-left corner.</summary>
    public static Layer[] Words(
        string text, double x, double y, double width, double size, string colour, string font = Condensed, int weight = 800, bool italic = false,
        TextAlignment align = TextAlignment.Centre, double turn = 0, string? name = null) =>
        Words(new LiteralText(text), x, y, width, size, colour, name ?? text, font, weight, italic, align, turn);

    /// <summary>The same for any one part of a text, such as what a card's field says.</summary>
    public static Layer[] Words(
        TextPart text, double x, double y, double width, double size, string colour, string name, string font = Condensed, int weight = 800, bool italic = false,
        TextAlignment align = TextAlignment.Centre, double turn = 0)
    {
        var style = new TextStyle(font, Length.Point((decimal)size), Colour(colour), align, 1, weight, italic);
        var layer = TextLayer.Create(name, Mm(x), Mm(y), Mm(width), Length.Point((decimal)(size * 1.35)), [text], style);
        return [layer with { Transform = layer.Transform with { Rotation = turn } }];
    }

    /// <summary>A layer turned about a point on the card, in degrees.</summary>
    public static Transform About(double x, double y, double turn)
    {
        var (sin, cos) = Math.SinCos(turn * Math.PI / 180);
        return new Transform(Mm(x - (x * cos) + (y * sin)), Mm(y - (x * sin) - (y * cos)), turn, 1, 1);
    }

    /// <summary>The markup, and the same mirrored about the vertical line at <paramref name="middle"/>.</summary>
    public static string Mirrored(string markup, double middle = 31.5) =>
        markup + $"""<g transform="matrix(-1 0 0 1 {N(2 * middle)} 0)">{markup}</g>""";

    public static Length Mm(double millimetres) => Length.Millimetre((decimal)Math.Round(millimetres, 3));

    public static RgbColour Colour(string hex) => RgbColour.FromHex(hex);

    /// <summary>A number as SVG writes it.</summary>
    public static string N(double number) => Math.Round(number, 3).ToString(CultureInfo.InvariantCulture);

    /// <summary>A point as SVG writes it.</summary>
    public static string P(double x, double y) => $"{N(x)},{N(y)}";

    /// <summary>A closed outline through points given as angle (degrees, clockwise from the right) and distance from a middle.</summary>
    public static string Around(double x, double y, IEnumerable<(double Angle, double Distance)> points) =>
        "M" + string.Join(" L", points.Select(p => P(x + (p.Distance * Math.Cos(p.Angle * Math.PI / 180)), y + (p.Distance * Math.Sin(p.Angle * Math.PI / 180))))) + "Z";

    /// <summary>A circle as part of a path, for holes.</summary>
    public static string Circle(double x, double y, double radius) =>
        $"M{P(x - radius, y)} a{P(radius, radius)} 0 1 0 {P(2 * radius, 0)} a{P(radius, radius)} 0 1 0 {P(-2 * radius, 0)}Z";
}
