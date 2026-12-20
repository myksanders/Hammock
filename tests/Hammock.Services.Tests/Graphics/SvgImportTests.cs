using System.Text;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;
using Hammock.Services.Graphics.Svg;

namespace Hammock.Services.Tests.Graphics;

public sealed class SvgImportTests
{
    private static readonly LayerNames Names = new("Rectangle", "Ellipse", "Art", "Group", "Path", "Clip group", "Text");

    private const string Illustrator = "<!-- Generator: Adobe Illustrator 28.0.0, SVG Export Plug-In . SVG Version: 6.00 Build 0)  -->";

    [Fact]
    public void A_drawing_in_millimetres_keeps_its_size()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100mm" height="50mm" viewBox="0 0 100 50">
              <rect x="10" y="5" width="20" height="10" fill="red"/>
            </svg>
            """);

        Assert.Equal(100, result.Width.Millimetres, 3);
        Assert.Equal(50, result.Height.Millimetres, 3);
        var rect = Assert.IsType<RectangleLayer>(Assert.Single(result.Group.Layers));
        Assert.Equal(10, rect.Transform.X.Millimetres, 3);
        Assert.Equal(5, rect.Transform.Y.Millimetres, 3);
        Assert.Equal(20, rect.Width.Millimetres, 3);
        Assert.Equal(10, rect.Height.Millimetres, 3);
        Assert.Equal(new SolidPaint(new RgbColour(255, 0, 0)), rect.Fill);
        Assert.Null(rect.Stroke);
        Assert.Equal("logo", result.Group.Name);
    }

    [Fact]
    public void A_plain_drawing_measures_in_css_pixels()
    {
        var result = Import("""<svg xmlns="http://www.w3.org/2000/svg" width="96" height="48"><rect width="96" height="48"/></svg>""");

        Assert.Equal(1, result.Width.Inches, 6);
        var rect = Assert.IsType<RectangleLayer>(Assert.Single(result.Group.Layers));
        Assert.Equal(72, rect.Width.Points, 3);
    }

    [Fact]
    public void An_illustrator_drawing_measures_in_points()
    {
        var result = Import($"""
            <?xml version="1.0" encoding="utf-8"?>
            {Illustrator}
            <svg version="1.1" xmlns="http://www.w3.org/2000/svg" x="0px" y="0px" width="72px" height="36px" viewBox="0 0 72 36">
              <rect width="72" height="36"/>
            </svg>
            """);

        Assert.Equal(72, result.Width.Points, 6);
        Assert.Equal(72, Assert.IsType<RectangleLayer>(Assert.Single(result.Group.Layers)).Width.Points, 3);
    }

    [Fact]
    public void Illustrator_layer_names_read_as_they_were_typed()
    {
        var result = Import($"""
            {Illustrator}
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">
              <g id="Gold_Frame_1_"><rect id="Inner_x5F_edge" width="1" height="1"/></g>
              <g id="Layer_2" data-name="Layer 2 (back)"><rect width="1" height="1"/></g>
            </svg>
            """);

        var frame = Assert.IsType<GroupLayer>(result.Group.Layers[0]);
        Assert.Equal("Gold Frame", frame.Name);
        Assert.Equal("Inner_edge", frame.Layers[0].Name);
        Assert.Equal("Layer 2 (back)", result.Group.Layers[1].Name);
        Assert.Equal("Rectangle", result.Group.Layers[1].Children[0].Name);
    }

    [Fact]
    public void Inkscape_layer_names_win_over_ids()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:inkscape="http://www.inkscape.org/namespaces/inkscape" viewBox="0 0 10 10">
              <g id="layer1" inkscape:label="Border"><path id="path_12" d="M0 0h5v5z"/></g>
            </svg>
            """);

        var border = Assert.IsType<GroupLayer>(Assert.Single(result.Group.Layers));
        Assert.Equal("Border", border.Name);
        Assert.Equal("path_12", border.Layers[0].Name);
    }

    [Fact]
    public void A_turned_rectangle_stays_a_rectangle_and_a_skewed_one_becomes_a_path()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100" viewBox="0 0 100 100">
              <rect x="10" y="10" width="20" height="10" transform="rotate(30)"/>
              <rect x="10" y="10" width="20" height="10" transform="skewX(20)"/>
              <circle cx="50" cy="50" r="10" transform="scale(2 1)"/>
            </svg>
            """);

        var turned = Assert.IsType<RectangleLayer>(result.Group.Layers[0]);
        Assert.Equal(30, turned.Transform.Rotation, 6);
        Assert.Equal(20 * 0.75, turned.Width.Points, 3);
        Assert.IsType<PathLayer>(result.Group.Layers[1]);
        var ellipse = Assert.IsType<EllipseLayer>(result.Group.Layers[2]);
        Assert.Equal(40 * 0.75, ellipse.Width.Points, 3);
        Assert.Equal(20 * 0.75, ellipse.Height.Points, 3);
        Assert.Equal(80 * 0.75, ellipse.Transform.X.Points, 3);
    }

    [Fact]
    public void Paths_are_placed_in_the_drawings_own_coordinates()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" width="40" height="40" viewBox="0 0 20 20">
              <g transform="translate(5 5)"><path d="M0 0 L10 0 C10 5 5 10 0 10 Z" fill-rule="evenodd"/></g>
            </svg>
            """);

        var path = Assert.IsType<PathLayer>(Assert.Single(result.Group.Layers).Children[0]);
        var figure = Assert.Single(path.Path.Figures);
        Assert.Equal(7.5, figure.Start.X.Points, 3); // 5 user units at 2 px each, 0.75 pt a px
        Assert.Equal(22.5, figure.Segments[0].To.X.Points, 3);
        Assert.IsType<CubicSegment>(figure.Segments[1]);
        Assert.True(figure.Closed);
        Assert.Equal(FillRule.EvenOdd, path.Path.FillRule);
        Assert.Equal(Transform.Identity, path.Transform);
    }

    [Fact]
    public void Styles_cascade_from_attributes_to_classes_to_the_style_attribute()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">
              <style>.st0{fill:#00FF00;} rect.st1{fill:blue} #special{fill:yellow} /* a comment */ g rect{fill:pink}</style>
              <g fill="red">
                <rect width="1" height="1"/>
                <rect class="st0" fill="red" width="1" height="1"/>
                <rect class="st0" style="fill: white" width="1" height="1"/>
                <rect class="st0 st1" width="1" height="1"/>
                <rect id="special" class="st0 st1" width="1" height="1"/>
              </g>
            </svg>
            """);

        var fills = result.Group.Layers[0].Children.Cast<ShapeLayer>().Select(s => ((SolidPaint)s.Fill!).Colour).ToList();
        Assert.Equal(
            [new RgbColour(255, 0, 0), new RgbColour(0, 255, 0), new RgbColour(255, 255, 255), new RgbColour(0, 0, 255), new RgbColour(255, 255, 0)],
            fills);
    }

    [Fact]
    public void Outlines_are_read_and_scale_with_the_drawing()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" width="200" height="200" viewBox="0 0 100 100">
              <line x1="0" y1="0" x2="10" y2="0" stroke="black" stroke-width="2" stroke-linecap="round" stroke-dasharray="1 2 3"/>
            </svg>
            """);

        var line = Assert.IsType<PathLayer>(Assert.Single(result.Group.Layers));
        Assert.Null(line.Fill);
        Assert.NotNull(line.Stroke);
        Assert.Equal(3, line.Stroke.Width.Points, 3); // 2 units × 2 px × 0.75 pt
        Assert.Equal(LineCap.Round, line.Stroke.Cap);
        Assert.Equal([1.5, 3, 4.5, 1.5, 3, 4.5], line.Stroke.Dashes.Select(d => Math.Round(d.Points, 3)));
    }

    [Fact]
    public void Transparency_goes_on_the_layers()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">
              <g opacity="0.5"><rect width="1" height="1" fill="#000" fill-opacity="0.4"/></g>
              <rect width="1" height="1" fill="rgba(0,0,0,0.5)"/>
            </svg>
            """);

        var group = Assert.IsType<GroupLayer>(result.Group.Layers[0]);
        Assert.Equal(0.5, group.Opacity, 6);
        Assert.Equal(0.4, group.Layers[0].Opacity, 6);
        Assert.Equal(0.5, result.Group.Layers[1].Opacity, 6);
    }

    [Fact]
    public void A_gradient_is_measured_in_the_layers_own_coordinates()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100" viewBox="0 0 100 100">
              <defs>
                <linearGradient id="base"><stop offset="0" stop-color="#fff"/><stop offset="100%" style="stop-color:#000;stop-opacity:0.5"/></linearGradient>
                <linearGradient id="down" href="#base" x2="0" y2="1"/>
              </defs>
              <rect x="20" y="20" width="40" height="20" fill="url(#down)"/>
            </svg>
            """);

        var rect = Assert.IsType<RectangleLayer>(Assert.Single(result.Group.Layers));
        var gradient = Assert.IsType<LinearGradient>(rect.Fill);
        Assert.Equal(0, gradient.Start.X.Points, 3);
        Assert.Equal(0, gradient.Start.Y.Points, 3);
        Assert.Equal(0, gradient.End.X.Points, 3);
        Assert.Equal(15, gradient.End.Y.Points, 3); // the rectangle's height: 20 px is 15 pt
        Assert.Equal([0, 1], gradient.Stops.Select(s => s.Offset));
        Assert.Equal(new RgbColour(0, 0, 0), gradient.Stops[1].Colour);
        Assert.Equal(0.5, gradient.Stops[1].Opacity, 6);
    }

    [Fact]
    public void A_radial_gradient_on_a_path_is_measured_on_the_card()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" width="100" height="100">
              <radialGradient id="glow" gradientUnits="userSpaceOnUse" cx="50" cy="40" r="20">
                <stop offset="0" stop-color="gold"/><stop offset="1" stop-color="gold" stop-opacity="0"/>
              </radialGradient>
              <path d="M0 0h100v100H0z" fill="url(#glow)" fill-opacity="0.5"/>
            </svg>
            """);

        var gradient = Assert.IsType<RadialGradient>(Assert.IsType<PathLayer>(Assert.Single(result.Group.Layers)).Fill);
        Assert.Equal(37.5, gradient.Centre.X.Points, 3);
        Assert.Equal(30, gradient.Centre.Y.Points, 3);
        Assert.Equal(15, gradient.Radius.Points, 3);
        Assert.Equal([0.5, 0], gradient.Stops.Select(s => s.Opacity));
    }

    [Fact]
    public void A_clip_path_becomes_a_clipping_group()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 100 100">
              <clipPath id="window"><circle cx="50" cy="50" r="40"/></clipPath>
              <g clip-path="url(#window)"><rect width="100" height="100" fill="navy"/></g>
            </svg>
            """);

        var clip = Assert.IsType<GroupLayer>(Assert.Single(result.Group.Layers));
        Assert.True(clip.Clips);
        Assert.Equal("Clip group", clip.Name);
        var mask = Assert.IsType<PathLayer>(clip.Layers[0]);
        Assert.Null(mask.Fill);
        Assert.Null(mask.Stroke);
        Assert.Equal("window", mask.Name);
        Assert.IsType<GroupLayer>(clip.Layers[1]);
    }

    [Fact]
    public void A_use_copies_what_it_points_at()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" viewBox="0 0 100 100">
              <defs>
                <rect id="pip" width="10" height="10" fill="purple"/>
                <symbol id="star" viewBox="0 0 10 10"><path d="M0 0h10v10z"/></symbol>
              </defs>
              <use xlink:href="#pip" x="20" y="30"/>
              <use href="#star" width="20" height="20" x="50"/>
              <use href="#nowhere"/>
              <use id="loop" href="#loop"/>
            </svg>
            """);

        Assert.Equal(2, result.Group.Layers.Count);
        var pip = Assert.IsType<RectangleLayer>(result.Group.Layers[0]);
        Assert.Equal(15, pip.Transform.X.Points, 3);
        Assert.Equal(22.5, pip.Transform.Y.Points, 3);
        var star = Assert.IsType<PathLayer>(Assert.IsType<GroupLayer>(result.Group.Layers[1]).Layers[0]);
        Assert.Equal((50 + (10 * 2)) * 0.75, star.Path.Figures[0].Segments[0].To.X.Points, 3); // x, plus 10 units at the symbol's scale of 2
    }

    [Fact]
    public void Hidden_parts_come_in_as_hidden_layers()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">
              <g id="Sketch" display="none"><rect width="1" height="1"/></g>
              <rect width="1" height="1" style="visibility:hidden"/>
            </svg>
            """);

        Assert.All(result.Group.Layers, l => Assert.False(l.Visible));
    }

    [Fact]
    public void Text_and_pictures_are_counted_as_left_out()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">
              <text x="0" y="5">Hello</text><text>again</text>
              <image href="photo.png" width="5" height="5"/>
              <rect width="1" height="1" filter="url(#blur)"/>
            </svg>
            """);

        Assert.Equal(2, result.LeftOut[SvgLeftOut.Text]);
        Assert.Equal(1, result.LeftOut[SvgLeftOut.Picture]);
        Assert.Equal(1, result.LeftOut[SvgLeftOut.Effect]);
        Assert.Single(result.Group.Layers);
    }

    [Fact]
    public void Shapes_that_paint_nothing_are_left_out()
    {
        var result = Import("""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 10 10">
              <rect width="5" height="5" fill="none"/>
              <rect width="0" height="5"/>
              <g/>
            </svg>
            """);

        Assert.Empty(result.Group.Layers);
    }

    [Fact]
    public void An_older_illustrator_file_with_namespace_entities_is_read()
    {
        var result = Import("""
            <?xml version="1.0" encoding="utf-8"?>
            <!DOCTYPE svg PUBLIC "-//W3C//DTD SVG 1.1//EN" "http://www.w3.org/Graphics/SVG/1.1/DTD/svg11.dtd" [
              <!ENTITY ns_svg "http://www.w3.org/2000/svg">
            ]>
            <svg xmlns="&ns_svg;" width="10" height="10"><rect width="5" height="5"/></svg>
            """);

        Assert.Single(result.Group.Layers);
    }

    [Fact]
    public void Entities_that_grow_without_bound_are_refused()
    {
        var entities = new StringBuilder("<!ENTITY a0 \"aaaaaaaaaa\">");
        for (var i = 1; i < 10; i++)
        {
            entities.Append(System.Globalization.CultureInfo.InvariantCulture, $"<!ENTITY a{i} \"{string.Concat(Enumerable.Repeat($"&a{i - 1};", 10))}\">");
        }

        var svg = $"<!DOCTYPE svg [{entities}]><svg xmlns=\"http://www.w3.org/2000/svg\"><title>&a9;</title></svg>";

        Assert.Throws<SvgImportException>(() => Import(svg));
    }

    [Theory]
    [InlineData("not xml at all")]
    [InlineData("<html><body/></html>")]
    public void A_file_that_is_not_an_svg_drawing_says_so(string text) =>
        Assert.Throws<SvgImportException>(() => Import(text));

    private static SvgImportResult Import(string svg)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(svg.TrimStart()));
        return SvgImport.Read(stream, "logo", Names);
    }
}
