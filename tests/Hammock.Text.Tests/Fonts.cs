using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Text.Tests;

/// <summary>The test fonts, and helpers to set and measure text with them.</summary>
internal static class Fonts
{
    public const string PlexMono = "IBM Plex Mono";
    public const string Petch = "Chakra Petch";

    public static string Folder => Path.Combine(AppContext.BaseDirectory, "Fonts");

    public static FontLibrary Library() => new(Directory.GetFiles(Folder, "*.ttf").Order(StringComparer.Ordinal));

    public static Length Pt(double points) => Length.From(points, LengthUnit.Point);

    public static TextOp Frame(string text, TextStyle style, double width, double height, TextFit? fit = null) =>
        TextOp.Of(Transform.Identity, RichText.Of(text), style, Pt(width), Pt(height), fit);

    /// <summary>A frame whose words are read as card data, Markdown and all.</summary>
    public static TextOp Markdown(string text, TextStyle style, double width, double height, TextFit? fit = null) =>
        TextOp.Of(Transform.Identity, new RichText([.. CardMarkdown.Read(text)]), style, Pt(width), Pt(height), fit);

    /// <summary>A frame of several paragraphs, each plain words in its own look.</summary>
    public static TextOp Paragraphs(double width, double height, TextFit? fit, params (string Text, TextStyle Style)[] paragraphs) =>
        new(Transform.Identity, 1, [.. paragraphs.Select(p => new ParagraphOp(RichText.Of(p.Text), p.Style))], fit ?? TextFit.Default, Pt(width), Pt(height));

    public static TextStyle Style(string family = PlexMono, double size = 12) => new(family, Pt(size), RgbColour.Black);

    /// <summary>The box around every point of the outlines, in points (empty outlines give zeros).</summary>
    public static (double Left, double Top, double Right, double Bottom) Bounds(PathGeometry glyphs)
    {
        var points = glyphs.Figures.SelectMany(f => f.Segments.Select(s => s.To).Prepend(f.Start)).ToList();
        return points.Count == 0
            ? (0, 0, 0, 0)
            : (points.Min(p => p.X.Points), points.Min(p => p.Y.Points), points.Max(p => p.X.Points), points.Max(p => p.Y.Points));
    }
}
