using Hammock.Evaluation;
using Hammock.Model.Templates;
using Hammock.Model.Units;

namespace Hammock.Evaluation.Tests;

public sealed class DisplayListTests
{
    private static readonly TextStyle Style = new("Body", Length.Point(10), RgbColour.Black);

    private static Transform At(decimal x, decimal y, double rotation = 0) => new(Length.Point(x), Length.Point(y), rotation);

    private static TextOp Text(string words, Transform at, double opacity = 1) =>
        TextOp.Of(at, RichText.Of(words), Style, Length.Point(50), Length.Point(20)) with { Opacity = opacity };

    private static DisplayList Card(params DrawOp[] ops) =>
        new(new PhysicalSize(Length.Point(180), Length.Point(252)), Length.Zero, [.. ops]);

    [Fact]
    public void Text_frames_are_found_in_drawing_order_with_where_they_sit_on_the_card()
    {
        var title = Text("Title", At(10, 20));
        var rules = Text("Rules", At(10, 100));
        var list = Card(title, new ShapeOp(Transform.Identity, 1, new EllipseOutline(Length.Point(5), Length.Point(5)), null, null), rules);

        var texts = list.Texts();

        Assert.Equal([title, rules], texts.Select(t => t.Text));
        Assert.Equal(new PointD(10, 100), texts[1].Placement.Apply(new PointD(0, 0)));
    }

    [Fact]
    public void A_text_frame_in_a_group_is_placed_by_the_group_too()
    {
        var cost = Text("3", At(5, 0));
        var list = Card(new GroupOp(At(100, 50, rotation: 90), 1, [cost]));

        var placed = Assert.Single(list.Texts());

        var corner = placed.Placement.Apply(new PointD(0, 0));
        Assert.Equal(100, corner.X, 6);
        Assert.Equal(55, corner.Y, 6);
    }

    [Fact]
    public void Text_that_will_not_be_drawn_is_not_found()
    {
        var list = Card(Text("Hidden", At(0, 0), opacity: 0), new GroupOp(Transform.Identity, 0, [Text("In a hidden group", At(0, 0))]));

        Assert.Empty(list.Texts());
    }

    [Fact]
    public void Pictures_are_found_with_where_they_sit_on_the_card()
    {
        var frame = new ImageOp(At(0, 0), 1, "frame.png", Length.Point(180), Length.Point(252), ImageFit.Fit);
        var icon = new ImageOp(At(5, 5), 1, "icon.png", Length.Point(10), Length.Point(10), ImageFit.Fit);
        var list = Card(frame, Text("Title", At(0, 0)), new GroupOp(At(20, 30), 1, [icon]), new GroupOp(Transform.Identity, 0, [icon]));

        var pictures = list.Pictures();

        Assert.Equal([frame, icon], pictures.Select(p => p.Picture));
        Assert.Equal(new PointD(25, 35), pictures[1].Placement.Apply(new PointD(0, 0)));
    }
}
