using Hammock.Evaluation;
using Hammock.Model;
using Hammock.Model.Editing;
using Hammock.Model.Templates;
using Hammock.Model.Units;
using Hammock.Services.Design;

namespace Hammock.Services.Tests;

/// <summary>Reflecting layers in place and as copies across the card.</summary>
public sealed class ReflectionTests
{
    private static readonly Colour Red = RgbColour.FromHex("#FF0000");
    private static readonly Colour Blue = RgbColour.FromHex("#0000FF");

    private static readonly LinearGradient LeftToRight = new(P(0, 0), P(30, 0), [new GradientStop(0, Red), new GradientStop(1, Blue)]);

    private static LengthPoint P(double x, double y) => new(Length.Point((decimal)x), Length.Point((decimal)y));

    private static PathLayer Triangle() => (PathLayer)PathEdits.NewPath("Wing", [Anchor.Corner(new(10, 10)), Anchor.Corner(new(40, 20)), Anchor.Corner(new(15, 50))], true, LeftToRight, null);

    private static Template With(params Layer[] layers) => Template.Create("T", new PhysicalSize(Length.Point(200), Length.Point(300))) with { Layers = [.. layers] };

    private static PointD[] OnCard(Template t, LayerId id)
    {
        var toCard = LayerGeometry.ToCard(t, id);
        return [.. PathEdits.Anchors(((PathLayer)t.FindLayer(id)!).Path)[0].Anchors.Select(a => toCard.Apply(a.At))];
    }

    private static void Near(PointD expected, PointD actual)
    {
        Assert.Equal(expected.X, actual.X, 3);
        Assert.Equal(expected.Y, actual.Y, 3);
    }

    [Fact]
    public void A_reflected_copy_lands_on_the_other_side_of_the_card_with_its_points_and_gradient_reversed()
    {
        var wing = Triangle();
        var before = With(wing);

        var (after, copies) = Reflection.Copy(before, [wing.Id], ReflectAcross.LeftRight, n => n + " copy");

        var copy = (PathLayer)after.FindLayer(copies.Single())!;
        Assert.Equal("Wing copy", copy.Name);
        Assert.Equal(wing, after.FindLayer(wing.Id));
        foreach (var (was, now) in OnCard(before, wing.Id).Zip(OnCard(after, copy.Id)))
        {
            Near(new PointD(200 - was.X, was.Y), now);
        }

        // Mirrored in its points, so its looks are still lit from the same side.
        Assert.Equal((0.0, 1.0, 1.0), (copy.Transform.Rotation, copy.Transform.ScaleX, copy.Transform.ScaleY));
        var fill = (LinearGradient)copy.Fill!;
        Assert.True(fill.Start.X > fill.End.X);
    }

    [Theory]
    [InlineData(ReflectAcross.LeftRight)]
    [InlineData(ReflectAcross.TopBottom)]
    public void Flipping_twice_gives_back_what_was_there_even_turned_in_a_group(ReflectAcross across)
    {
        var turned = Triangle() with { Transform = new Transform(Length.Point(12), Length.Point(7), 30) };
        var picture = new ImageLayer(LayerId.New(), "Picture", new Transform(Length.Point(60), Length.Point(5), 15), 1, true, false, "a.png", Length.Point(20), Length.Point(30));
        var group = GroupLayer.Create("Group", turned, picture) with { Transform = new Transform(Length.Point(5), Length.Point(9), 20) };
        var before = With(group);
        PointD Middle(Template t) => Reflection.CentreOf(t, [group.Id]);

        var once = Reflection.Reflect(before, [group.Id], across, Middle(before));
        var twice = Reflection.Reflect(once, [group.Id], across, Middle(before));

        foreach (var ((was, one), two) in OnCard(before, turned.Id).Zip(OnCard(once, turned.Id)).Zip(OnCard(twice, turned.Id)))
        {
            var c = Middle(before);
            Near(across == ReflectAcross.LeftRight ? new PointD((2 * c.X) - was.X, was.Y) : new PointD(was.X, (2 * c.Y) - was.Y), one);
            Near(was, two);
        }

        var there = LayerGeometry.ToCard(before, picture.Id).Apply(new PointD(20, 0));
        Near(there, LayerGeometry.ToCard(twice, picture.Id).Apply(new PointD(20, 0)));
        Assert.True(LayerGeometry.ToCard(once, picture.Id).Determinant < 0); // the picture itself is flipped
    }

    [Fact]
    public void Text_moves_across_and_still_reads()
    {
        var text = TextLayer.Create("Cost", Length.Point(10), Length.Point(10), Length.Point(30), Length.Point(20), [new LiteralText("3")]);
        var before = With(GroupLayer.Create("Badge", text));

        var (after, copies) = Reflection.Copy(before, [before.Layers[0].Id], ReflectAcross.LeftRight, n => n);

        var copy = ((GroupLayer)after.FindLayer(copies.Single())!).Layers.Single();
        var box = LayerGeometry.CardBounds(after, copy.Id);
        Assert.Equal((160.0, 10.0), (Math.Round(box.X, 6), Math.Round(box.Y, 6)));
        Assert.True(LayerGeometry.ToCard(after, copy.Id).Determinant > 0);
        Assert.Equal(0, copy.Transform.Rotation);
    }

    [Fact]
    public void Two_halves_drawn_to_the_middle_join_into_one_shape()
    {
        var s = new Hammock.Model.Tests.Editing.Sample();
        var c = new Hammock.Services.Editing.TemplateCommands(s.Document);
        var id = c.NewTemplate(s.Set, "T");
        var middle = s.Document.Current.Templates[id].Size.Width.Points / 2;
        var half = PathEdits.NewPath("Shield", [Anchor.Corner(new(middle, 20)), Anchor.Corner(new(20, 40)), Anchor.Corner(new(middle, 120))], false, new SolidPaint(Red), null);
        c.AddLayer(id, half);

        var copies = c.ReflectCopy(id, [half.Id], ReflectAcross.LeftRight, n => n);
        var session = new DesignSession(c, id, new LayerNames("Rectangle", "Ellipse", "Card art", "Group", "Path", "Clip", "Text"));
        session.Select([half.Id, .. copies]);
        Assert.True(session.Join());
        Assert.True(session.Join());

        var joined = PathEdits.Anchors(((PathLayer)session.Template.Layers.Single()).Path).Single();
        Assert.True(joined.Closed);
        s.Document.Undo();
        s.Document.Undo();
        Assert.Equal(2, s.Document.Current.Templates[id].Layers.Count);
        s.Document.Undo();
        Assert.Single(s.Document.Current.Templates[id].Layers);
    }
}
