using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Services.Graphics.Svg;

namespace Hammock.Services.Tests.Graphics;

public sealed class SvgPathDataTests
{
    [Fact]
    public void Absolute_and_relative_lines_end_where_they_say()
    {
        var figure = Assert.Single(SvgPathData.Parse("M10 10 L20 10 l0 10 H5 v-5 h2 V0z"));

        Assert.Equal(new PointD(10, 10), figure.Start);
        Assert.Equal([new(20, 10), new(20, 20), new(5, 20), new(5, 15), new(7, 15), new(7, 0)], figure.Segments.Select(s => s.To));
        Assert.True(figure.Closed);
    }

    [Fact]
    public void Numbers_after_a_move_are_lines()
    {
        var figure = Assert.Single(SvgPathData.Parse("m1,1 2,0 0,2"));

        Assert.Equal([new(3, 1), new(3, 3)], figure.Segments.Select(s => s.To));
    }

    [Fact]
    public void Compact_numbers_are_read_as_editors_write_them()
    {
        var figure = Assert.Single(SvgPathData.Parse("M0,0L10-5.5.5,1l1e1-2E-1"));

        var ends = figure.Segments.Select(s => s.To).ToList();
        Assert.Equal([new(10, -5.5), new(0.5, 1)], ends.Take(2));
        Assert.Equal(10.5, ends[2].X, 9);
        Assert.Equal(0.8, ends[2].Y, 9);
    }

    [Fact]
    public void Drawing_on_after_a_close_starts_a_new_figure_where_the_last_began()
    {
        var figures = SvgPathData.Parse("M5 5 h10 v10 z l-5 0");

        Assert.Equal(2, figures.Count);
        Assert.Equal(new PointD(5, 5), figures[1].Start);
        Assert.Equal(new PointD(0, 5), figures[1].Segments[0].To);
        Assert.False(figures[1].Closed);
    }

    [Fact]
    public void A_smooth_curve_mirrors_the_previous_handle()
    {
        var figure = Assert.Single(SvgPathData.Parse("M0 0 C0 10 10 10 10 0 S20 -10 20 0"));

        Assert.Equal(new PointD(10, -10), figure.Segments[1].Control1);
    }

    [Fact]
    public void A_quadratic_curve_becomes_the_same_cubic_curve()
    {
        var segment = Assert.Single(Assert.Single(SvgPathData.Parse("M0 0 Q15 30 30 0")).Segments);

        Assert.Equal(new PointD(10, 20), segment.Control1);
        Assert.Equal(new PointD(20, 20), segment.Control2);
        Assert.Equal(new PointD(30, 0), segment.To);
    }

    [Fact]
    public void An_arc_stays_on_its_circle()
    {
        // Half a circle of radius 10 centred on (10, 0), with its flags run together as Illustrator writes them.
        var figure = Assert.Single(SvgPathData.Parse("M0 0a10 10 0 0020 0"));

        Assert.Equal(new PointD(20, 0), figure.Segments[^1].To);
        var middle = Bezier(figure.Start, figure.Segments[0], 0.5);
        Assert.Equal(10, Math.Sqrt(Math.Pow(middle.X - 10, 2) + Math.Pow(middle.Y, 2)), 2);
        Assert.Equal(2, figure.Segments.Count);
        Assert.True(figure.Segments[0].To.Y > 0, "Sweep 0 goes the other way round: down, as y grows downwards.");
    }

    [Fact]
    public void An_arc_too_small_to_reach_is_scaled_up()
    {
        var figure = Assert.Single(SvgPathData.Parse("M0 0 A1 1 0 0 1 20 0"));

        Assert.Equal(new PointD(20, 0), figure.Segments[^1].To);
        Assert.Equal(-10, figure.Segments[0].To.Y, 6);
    }

    [Fact]
    public void A_mistake_ends_the_path_and_keeps_what_came_before()
    {
        var figure = Assert.Single(SvgPathData.Parse("M0 0 L10 0 L20 oops 30"));

        Assert.Equal([new PointD(10, 0)], figure.Segments.Select(s => s.To));
    }

    [Fact]
    public void Transforms_apply_from_the_last_in_the_list()
    {
        var m = SvgTransforms.Parse("translate(10, 20) scale(2)");

        Assert.Equal(new PointD(12, 22), m.Apply(new PointD(1, 1)));
    }

    [Fact]
    public void A_turn_about_a_point_keeps_that_point_still()
    {
        var m = SvgTransforms.Parse("rotate(90 5 5)");

        var still = m.Apply(new PointD(5, 5));
        var turned = m.Apply(new PointD(10, 5));
        Assert.Equal(5, still.X, 9);
        Assert.Equal(5, still.Y, 9);
        Assert.Equal(5, turned.X, 9);
        Assert.Equal(10, turned.Y, 9);
    }

    [Theory]
    [InlineData("red", 255, 0, 0, 1)]
    [InlineData("CornflowerBlue", 100, 149, 237, 1)]
    [InlineData("#abc", 0xAA, 0xBB, 0xCC, 1)]
    [InlineData("#FF000080", 255, 0, 0, 0.502)]
    [InlineData("rgb(100%, 50%, 0%)", 255, 128, 0, 1)]
    [InlineData("rgba(0, 0, 255, 0.25)", 0, 0, 255, 0.25)]
    [InlineData("hsl(120, 100%, 25%)", 0, 128, 0, 1)]
    public void Colours_are_read_in_every_css_form(string text, int r, int g, int b, double alpha)
    {
        var colour = SvgColours.Colour(text);

        Assert.NotNull(colour);
        Assert.Equal(new RgbColour((byte)r, (byte)g, (byte)b), colour.Colour);
        Assert.Equal(alpha, colour.Alpha, 3);
    }

    [Fact]
    public void A_gradient_reference_keeps_its_fallback()
    {
        var paint = Assert.IsType<ReferencePaint>(SvgColours.Paint("url('#shine') #0f0"));

        Assert.Equal("shine", paint.Id);
        Assert.Equal(new ColourPaint(new RgbColour(0, 255, 0)), paint.Fallback);
    }

    private static PointD Bezier(PointD from, RawSegment s, double t)
    {
        var (c1, c2, to) = (s.Control1!.Value, s.Control2!.Value, s.To);
        var u = 1 - t;
        return new PointD(
            (u * u * u * from.X) + (3 * u * u * t * c1.X) + (3 * u * t * t * c2.X) + (t * t * t * to.X),
            (u * u * u * from.Y) + (3 * u * u * t * c1.Y) + (3 * u * t * t * c2.Y) + (t * t * t * to.Y));
    }
}
